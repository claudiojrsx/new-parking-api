using System.Globalization;
using System.Text;
using Parking.Application.Common;
using Parking.Application.Dtos;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;

namespace Parking.Application.Services;

/// <summary>
/// Reserva de mesa e vaga: o visitante logado pede um horário num local
/// com reservas ligadas, o dono confirma ou recusa, e os dois
/// (perfumaria não tem reserva: settings ligando e pedido são 400).
/// acompanham/cancelam pelas suas áreas. Sem pagamento, sinal ou multa
/// nesta versão — é um pedido organizado com confirmação do dono.
///
/// Regras:
/// - Pedir exige conta (anônimo é 401 no controller); o dono não
///   reserva no próprio local (400). Local inexistente, inativo ou não
///   aprovado é 404, como no resto do público.
/// - Início no futuro e em até 30 dias; duração de 60/120/180/240
///   minutos; grupo de 1 a 20 pessoas; telefone opcional com formato
///   simples; observação opcional até 300 caracteres.
/// - Se o local tem horário de funcionamento cadastrado
///   (weeklyHours), o intervalo inteiro precisa caber nele — inclusive
///   a virada de madrugada do dia anterior e o dia 24 horas; dia
///   fechado recusa. Sem horário cadastrado, qualquer horário vale.
/// - Capacidade por intervalo sobreposto: pendentes não expiradas +
///   confirmadas consomem a capacidade do local — estacionamento
///   consome o tamanho do grupo em vagas, quiosque/bar consome 1 mesa
///   por reserva. Estourar é 400 "horário lotado". O pedido roda em
///   transação com lock da linha do local (FOR UPDATE no Postgres,
///   UPDLOCK, ROWLOCK no SQL Server, mesmo padrão dos cupons) e relê a
///   contagem depois do lock: N pedidos simultâneos pela última
///   vaga/mesa, só os que cabem entram.
/// - Transições: confirmar/recusar só de pendente (recusa exige
///   motivo); cancelar (visitante ou dono) de pendente/confirmada
///   antes do início; concluir/marcar falta só de confirmada depois
///   do início. Inválida é 400 em português (regras no Domain).
/// - Expiração preguiçosa: pendente com início já passado vira
///   "expired" ao listar e ao tentar agir (persistido nesses dois
///   caminhos, sem job em segundo plano); na contagem de capacidade as
///   expiradas são ignoradas mesmo antes de persistir.
/// - Avisos da central (categoria reservations): pedido novo e
///   cancelamento do visitante avisam o dono; confirmação, recusa e
///   cancelamento do dono avisam o visitante — sempre depois do
///   commit, sem avisar o autor nem conta bloqueada.
/// - Tempo real (SignalR): toda criação e toda mudança de status
///   (confirmada, recusada, cancelada por qualquer lado, concluída,
///   falta e expirada quando a expiração preguiçosa persiste) empurra
///   reservationChanged para os DOIS lados — visitante e dono — depois
///   do commit, sem duplicar se forem a mesma conta. Independe da
///   preferência de avisos: é sincronização de tela, não aviso.
/// - Métrica: pedido criado registra reservationRequest pelo servidor,
///   na mesma transação; o endpoint público de eventos recusa o tipo.
/// </summary>
public class ReservationService(
    IReservationRepository reservations,
    IParkingLotRepository parkingLots,
    IParkingLotEventRepository events,
    IUserRepository users,
    NotificationService notificationService,
    IRealtimeNotifier realtime,
    PlanGate planGate,
    StudioBookingService studioBooking,
    TimeProvider timeProvider)
{
    /// <summary>Antecedência máxima do pedido.</summary>
    public const int MaxAdvanceDays = 30;

    /// <summary>Teto de itens da central do dono (GET /me/owner-reservations).</summary>
    public const int OwnerCentralMaxItems = 300;

    private static readonly TimeZoneInfo SaoPauloTimeZone =
        TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    // ----- visitante: pedir -----

    /// <summary>
    /// Pede uma reserva no local (POST /public/parking-lots/{id}/
    /// reservations, logado). Nasce "pending". Ver regras no resumo da
    /// classe; sucesso é o DTO da reserva criada (201 no controller).
    /// </summary>
    public async Task<ReservationResponse> CreateAsync(Guid userId, Guid placeId,
        CreateReservationRequest request,
        CancellationToken cancellationToken = default)
    {
        var user = await GetUserOrThrowAsync(userId, cancellationToken);
        var now = NowUtc();

        // Leitura pública (ativo + aprovado, com horários): inexistente,
        // inativo ou não aprovado é 404 sem revelar o que existe.
        var lot = await parkingLots.GetActiveByIdAsync(placeId, cancellationToken)
            ?? throw new NotFoundException("Local não encontrado.");

        // Agenda de verdade do estúdio: com serviceId/serviceIds, o
        // pedido é agendamento (duração somada dos serviços,
        // profissional que atende todos, grade) e quem resolve é o
        // StudioBookingService. Estúdio com a agenda ligada e SEM
        // serviço não cai na reserva genérica: 400 pedindo o serviço.
        // Sem agenda (ou outro tipo), genérico intacto.
        if (request.ServiceId is not null
            || request.ServiceIds is { Count: > 0 })
            return await studioBooking.CreateBookingAsync(
                userId, placeId, request, cancellationToken);
        if (request.ProfessionalId is not null)
            throw new ValidationException(
                "O profissional só pode ser escolhido junto " +
                "com um serviço da agenda do estúdio.");
        if (lot.Type == PlaceType.BeautyStudio
            && lot.ReservationsEnabled && lot.StudioBookingEnabled)
            throw new ValidationException(
                "Este estúdio trabalha com agenda por serviço: escolha " +
                "um ou mais serviços e um horário da grade para agendar.");

        // Perfumaria não tem reserva (nem mesa, nem horário): recusa
        // explícita antes de plano/capacidade, mesmo se um dia as
        // reservas tiverem sido ligadas nela por engano.
        if (lot.Type == PlaceType.Perfumery)
            throw new ValidationException(
                "Perfumaria não aceita reservas pela Maré. " +
                "Veja o catálogo e fale com a loja pelo telefone ou WhatsApp.");
        var fields = ParseCreateRequest(request, now);
        // Trava de plano do pedido NOVO: exige dono Plus ou acima,
        // mesmo que o local já tivesse reservas ligadas antes do
        // gating (grandfather é só para reserva já feita, que o dono
        // continua gerenciando). A conta conferida é a do dono do
        // local, não a do visitante que pede.
        await planGate.RequireAsync(lot.OwnerId, PlanFeature.Reservations,
            cancellationToken);
        ValidateReservable(lot, userId, fields);

        var reservation = await reservations.InTransactionAsync(async () =>
        {
            // Lock primeiro: serializa os pedidos do mesmo local para a
            // capacidade valer sob concorrência. Depois relê o local
            // (rastreado, primeira leitura rastreada dele no contexto)
            // e confere tudo de novo com o estado já atualizado por
            // quem estava na frente na fila — dono pode ter desligado
            // as reservas ou mudado a capacidade no meio do caminho.
            if (!await reservations.LockLotAsync(placeId, cancellationToken))
                throw new NotFoundException("Local não encontrado.");
            var freshLot = await parkingLots.GetByIdAsync(
                placeId, cancellationToken);
            if (freshLot is null || !freshLot.IsPubliclyVisible)
                throw new NotFoundException("Local não encontrado.");
            // Plano do dono reconferido dentro da transação, com o
            // estado atual (pode ter vencido/sido trocado no caminho).
            await planGate.RequireAsync(freshLot.OwnerId,
                PlanFeature.Reservations, cancellationToken);
            ValidateReservable(freshLot, userId, fields);

            var overlapping = await reservations.ListOverlappingAsync(
                placeId, fields.StartsAtUtc, fields.EndsAtUtc, now,
                cancellationToken);
            var consumed = freshLot.Type == PlaceType.Parking
                ? overlapping.Sum(r => r.PartySize)
                : overlapping.Count;
            var needed = freshLot.Type == PlaceType.Parking
                ? fields.PartySize
                : 1;
            if (consumed + needed > freshLot.ReservationCapacity)
                throw new ValidationException(freshLot.Type == PlaceType.Parking
                    ? "Horário lotado: as vagas reserváveis deste " +
                      "estacionamento já estão ocupadas nesse horário. " +
                      "Tente outro horário."
                    : freshLot.Type == PlaceType.BeautyStudio
                        ? "Horário lotado: os horários reserváveis já estão " +
                          "ocupados nesse período. Tente outro horário."
                        : "Horário lotado: as mesas reserváveis já estão " +
                          "ocupadas nesse horário. Tente outro horário.");

            var created = Reservation.Create(placeId, userId,
                fields.StartsAtUtc, fields.DurationMinutes, fields.PartySize,
                fields.Phone, fields.Note, now);
            // Via DbSet, não só pela navegação (lição dos horários).
            reservations.Add(created);
            await events.AddRangeAsync(
                [ParkingLotEvent.Create(placeId,
                    ParkingLotEventType.ReservationRequest, now)],
                cancellationToken);
            await reservations.SaveChangesAsync(cancellationToken);
            return (Reservation: created, Lot: freshLot);
        }, cancellationToken);

        // Central de alertas depois do commit: aviso nunca desfaz o pedido.
        await notificationService.NotifyReservationCreatedAsync(
            reservation.Reservation, reservation.Lot, user.Name,
            cancellationToken);
        // Tempo real depois do commit: os dois lados recarregam a fila.
        await PushReservationChangedAsync(reservation.Reservation,
            reservation.Lot.OwnerId, cancellationToken);
        return ToResponse(reservation.Reservation, reservation.Lot,
            user.Name, visitorEmail: null, user.AvatarUrl);
    }

    // ----- visitante: minhas reservas -----

    /// <summary>
    /// Reservas da conta (GET /me/reservations): próximas primeiro
    /// (pendentes/confirmadas que ainda não terminaram, início mais
    /// perto primeiro), depois o histórico (início mais recente
    /// primeiro). Listar expira preguiçosamente as pendentes vencidas.
    /// </summary>
    public async Task<ReservationListResponse> ListMineAsync(Guid userId,
        CancellationToken cancellationToken = default)
    {
        var user = await GetUserOrThrowAsync(userId, cancellationToken);
        var rows = await reservations.ListByUserAsync(userId, cancellationToken);
        await ExpireLazilyAsync(rows, NowUtc(), cancellationToken);
        var items = OrderUpcomingFirst(rows, NowUtc())
            .Select(r => ToResponse(r, r.ParkingLot!, user.Name,
                visitorEmail: null, user.AvatarUrl))
            .ToList();
        return new ReservationListResponse(items);
    }

    /// <summary>
    /// Visitante cancela a própria reserva pendente/confirmada, antes
    /// do início (POST /me/reservations/{id}/cancel). Reserva de outra
    /// conta ou inexistente é 404; depois do início ou status final é
    /// 400. Avisa o dono depois do commit.
    /// </summary>
    public async Task<ReservationResponse> CancelMineAsync(Guid userId,
        Guid reservationId, CancellationToken cancellationToken = default)
    {
        var user = await GetUserOrThrowAsync(userId, cancellationToken);
        var reservation = await reservations.GetByIdAsync(
            reservationId, cancellationToken);
        if (reservation is null || reservation.UserId != userId)
            throw new NotFoundException("Reserva não encontrada.");

        var lot = reservation.ParkingLot!;
        await ExpireLazilyAsync([reservation], NowUtc(), cancellationToken);
        await reservations.InTransactionAsync(async () =>
        {
            await reservations.LockLotAsync(reservation.ParkingLotId,
                cancellationToken);
            await reservations.ReloadAsync(reservation, cancellationToken);
            reservation.CancelByVisitor(NowUtc());
            await reservations.SaveChangesAsync(cancellationToken);
            return true;
        }, cancellationToken);

        await notificationService.NotifyReservationCancelledByVisitorAsync(
            reservation, lot, user.Name, cancellationToken);
        await PushReservationChangedAsync(
            reservation, lot.OwnerId, cancellationToken);
        return ToResponse(reservation, lot, user.Name, visitorEmail: null,
            user.AvatarUrl);
    }

    // ----- dono: lista e configuração -----

    /// <summary>
    /// Reservas do local do dono (GET /parking-lots/{id}/reservations),
    /// com visitorName/visitorEmail. Filtros opcionais: status (um dos
    /// sete códigos; inválido é 400) e date=YYYY-MM-DD (dia local
    /// America/Sao_Paulo do início; formato inválido é 400). Mesma
    /// ordenação de /me/reservations. Outro dono: 404.
    /// </summary>
    public async Task<ReservationListResponse> ListForOwnerAsync(Guid ownerId,
        Guid placeId, string? status, string? date,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedLotAsync(ownerId, placeId, cancellationToken);
        var statusFilter = ParseStatusFilter(status);
        var dateRange = ParseDateFilter(date);

        var rows = await reservations.ListByLotAsync(placeId, cancellationToken);
        await ExpireLazilyAsync(rows, NowUtc(), cancellationToken);
        var filtered = rows
            .Where(r => statusFilter is null || r.Status == statusFilter)
            .Where(r => dateRange is null
                        || (r.StartsAtUtc >= dateRange.Value.FromUtc
                            && r.StartsAtUtc < dateRange.Value.ToUtc))
            .ToList();
        var items = OrderUpcomingFirst(filtered, NowUtc())
            .Select(r => ToResponse(r, lot, r.User?.Name ?? string.Empty,
                r.User?.Email, r.User?.AvatarUrl))
            .ToList();
        return new ReservationListResponse(items);
    }

    /// <summary>
    /// Central de reservas do dono (GET /me/owner-reservations): as
    /// reservas de todos os locais ATIVOS do dono numa lista só, com
    /// placeId/placeName/placeType e visitorName/visitorEmail em cada
    /// item, o total de pendentes (pendingCount, badge) e os locais
    /// ativos com pendentes por local (places, para o filtro da tela).
    /// Sem locais/reservas: listas vazias e pendingCount 0. Leitura
    /// SEM trava de plano: gerenciar reserva já feita nunca trava —
    /// a trava é só do pedido novo e de ligar/configurar (ver
    /// CreateAsync/UpdateSettingsAsync). As ações continuam nas rotas
    /// por local (/parking-lots/{id}/reservations/{reservationId}/...).
    ///
    /// Filtros (todos opcionais, combináveis):
    /// - placeId: só aquele local. Id malformado é 400; id de outro
    ///   dono, inexistente ou de local desativado devolve items vazio
    ///   (é filtro, não recurso: não vaza existência nem vira 404;
    ///   pendingCount/places seguem sendo os do dono).
    /// - status: um dos sete códigos (pending/confirmed/rejected/
    ///   cancelled/completed/noShow/expired); inválido é 400.
    /// - period (padrão upcoming; inválido é 400):
    ///   today = início no dia de hoje em America/Sao_Paulo, qualquer
    ///   status (a agenda do dia, inclusive já concluída/cancelada);
    ///   upcoming = ainda não terminou, início de hoje em diante
    ///   (inclui hoje futuro e a que está rolando) e status vivo
    ///   (pending/confirmed — recusada/cancelada futura não é
    ///   "próxima", igual à ordenação das outras listas);
    ///   past = já terminou ou status final (rejected/cancelled/
    ///   completed/noShow/expired, mesmo com início futuro, ex.:
    ///   cancelada de amanhã); all = tudo.
    /// - search: trecho do nome, e-mail ou telefone do visitante, sem
    ///   acento nem caixa; telefone também casa só pelos dígitos
    ///   (buscar 999990000 acha (13) 99999-0000).
    ///
    /// Listar expira preguiçosamente as pendentes vencidas de todos os
    /// locais do dono antes de filtrar/contar (mesmo mecanismo das
    /// outras listas, com reservationChanged do que expirou).
    /// pendingCount e places[].pendingCount contam pendentes não
    /// expiradas SEM os filtros da consulta. Ordenação: today e
    /// upcoming por início crescente (cronologia manda; pendente não
    /// fura a fila — o badge e o filtro de status sinalizam), past
    /// por início decrescente, all próximas primeiro e depois
    /// histórico (mesma ordem das outras listas). Teto de
    /// <see cref="OwnerCentralMaxItems"/> itens depois de filtrar e
    /// ordenar (contadores não são afetados pelo teto).
    /// </summary>
    public async Task<OwnerReservationsResponse> ListOwnerCentralAsync(
        Guid ownerId, string? placeId, string? status, string? period,
        string? search, CancellationToken cancellationToken = default)
    {
        await GetUserOrThrowAsync(ownerId, cancellationToken);
        var placeFilter = ParsePlaceIdFilter(placeId);
        var statusFilter = ParseStatusFilter(status);
        var periodFilter = ParsePeriodFilter(period);
        var now = NowUtc();

        var places = (await parkingLots.ListAllByOwnerAsync(
                ownerId, cancellationToken))
            .Where(lot => lot.IsActive)
            .ToList();
        var rows = await reservations.ListByOwnerAsync(
            ownerId, cancellationToken);
        await ExpireLazilyAsync(rows, now, cancellationToken);

        // Contadores sem filtro: pendente depois da expiração
        // preguiçosa é pendente de verdade (início no futuro).
        var pendingByPlace = rows
            .Where(r => r.Status == Reservation.StatusPending)
            .GroupBy(r => r.ParkingLotId)
            .ToDictionary(g => g.Key, g => g.Count());
        var placeItems = places
            .Select(lot => new OwnerReservationPlaceResponse(
                lot.Id, lot.Name, OwnerAccess.PlaceTypeCode(lot.Type),
                pendingByPlace.GetValueOrDefault(lot.Id)))
            .ToList();

        var todayStartUtc = SaoPauloDayStartUtc(now, addDays: 0);
        var tomorrowStartUtc = SaoPauloDayStartUtc(now, addDays: 1);
        bool InPeriod(Reservation r) => periodFilter switch
        {
            OwnerPeriod.Today =>
                r.StartsAtUtc >= todayStartUtc
                && r.StartsAtUtc < tomorrowStartUtc,
            OwnerPeriod.Upcoming =>
                r.Status is Reservation.StatusPending
                    or Reservation.StatusConfirmed
                && r.EndsAtUtc > now
                && r.StartsAtUtc >= todayStartUtc,
            OwnerPeriod.Past =>
                r.EndsAtUtc <= now || IsFinalStatus(r.Status),
            _ => true,
        };

        var filtered = rows
            .Where(r => placeFilter is null
                        || r.ParkingLotId == placeFilter.Value)
            .Where(r => statusFilter is null || r.Status == statusFilter)
            .Where(InPeriod)
            .Where(r => MatchesSearch(r, search))
            .ToList();
        var ordered = periodFilter switch
        {
            OwnerPeriod.Past => filtered
                .OrderByDescending(r => r.StartsAtUtc)
                .ThenByDescending(r => r.CreatedAtUtc)
                .ToList(),
            OwnerPeriod.All => OrderUpcomingFirst(filtered, now),
            _ => filtered
                .OrderBy(r => r.StartsAtUtc)
                .ThenBy(r => r.CreatedAtUtc)
                .ToList(),
        };
        var items = ordered
            .Take(OwnerCentralMaxItems)
            .Select(r => ToResponse(r, r.ParkingLot!,
                r.User?.Name ?? string.Empty, r.User?.Email,
                r.User?.AvatarUrl))
            .ToList();
        return new OwnerReservationsResponse(
            items, pendingByPlace.Values.Sum(), placeItems);
    }

    private enum OwnerPeriod { Today, Upcoming, Past, All }

    private static bool IsFinalStatus(string status) =>
        status is Reservation.StatusRejected
            or Reservation.StatusCancelled
            or Reservation.StatusCompleted
            or Reservation.StatusNoShow
            or Reservation.StatusExpired;

    private static Guid? ParsePlaceIdFilter(string? placeId)
    {
        if (string.IsNullOrWhiteSpace(placeId))
            return null;
        return Guid.TryParse(placeId.Trim(), out var parsed)
            ? parsed
            : throw new ValidationException(
                "Local inválido (placeId): informe o id do local ou " +
                "deixe vazio para ver todos os seus locais.");
    }

    private static OwnerPeriod ParsePeriodFilter(string? period)
    {
        if (string.IsNullOrWhiteSpace(period))
            return OwnerPeriod.Upcoming;
        return period.Trim().ToLowerInvariant() switch
        {
            "today" => OwnerPeriod.Today,
            "upcoming" => OwnerPeriod.Upcoming,
            "past" => OwnerPeriod.Past,
            "all" => OwnerPeriod.All,
            _ => throw new ValidationException(
                "Período inválido (period). Use today, upcoming, past " +
                "ou all."),
        };
    }

    /// <summary>
    /// Meia-noite de São Paulo do dia de <paramref name="nowUtc"/>
    /// (mais <paramref name="addDays"/> dias locais), em UTC.
    /// </summary>
    private static DateTime SaoPauloDayStartUtc(DateTime nowUtc, int addDays)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc),
            SaoPauloTimeZone);
        return TimeZoneInfo.ConvertTimeToUtc(
            local.Date.AddDays(addDays), SaoPauloTimeZone);
    }

    /// <summary>
    /// Busca da central: trecho sem acento/caixa no nome, e-mail ou
    /// telefone do visitante; telefone também pelos dígitos puros.
    /// </summary>
    private static bool MatchesSearch(Reservation reservation, string? search)
    {
        if (string.IsNullOrWhiteSpace(search))
            return true;
        var term = NormalizeSearch(search);
        if (NormalizeSearch(reservation.User?.Name).Contains(term)
            || NormalizeSearch(reservation.User?.Email).Contains(term)
            || NormalizeSearch(reservation.Phone).Contains(term))
            return true;
        var digits = DigitsOnly(search);
        return digits.Length > 0
               && DigitsOnly(reservation.Phone).Contains(digits);
    }

    private static string DigitsOnly(string? value) =>
        value is null
            ? string.Empty
            : new string(value.Where(char.IsAsciiDigit).ToArray());

    /// <summary>Sem acento e sem caixa, igual à busca pública de locais.</summary>
    private static string NormalizeSearch(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;
        var decomposed = value.Trim().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
            if (CharUnicodeInfo.GetUnicodeCategory(c)
                != UnicodeCategory.NonSpacingMark)
                builder.Append(c);
        return builder.ToString()
            .Normalize(NormalizationForm.FormC)
            .ToLowerInvariant();
    }

    /// <summary>
    /// Liga/desliga as reservas do local e define a capacidade
    /// (PUT /parking-lots/{id}/reservations/settings). Desligar não
    /// apaga nem cancela pedidos existentes — o dono continua podendo
    /// decidir sobre eles; só pedidos novos param. Outro dono: 404.
    /// </summary>
    public async Task<ReservationSettingsResponse> UpdateSettingsAsync(
        Guid ownerId, Guid placeId, UpdateReservationSettingsRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.Enabled is null)
            throw new ValidationException(
                "Informe se as reservas estão ligadas (enabled: true ou false).");
        if (request.Capacity is null)
            throw new ValidationException(
                $"Informe a capacidade de reservas (capacity), de " +
                $"{ParkingLot.MinReservationCapacity} a " +
                $"{ParkingLot.MaxReservationCapacity}.");
        var lot = await GetOwnedLotAsync(ownerId, placeId, cancellationToken);

        // Perfumaria não tem reserva: ligar/configurar é 400 (desligar
        // o que já está desligado continua tolerado, para cliente que
        // sempre manda o campo — e para desligar um legado ligado).
        if (lot.Type == PlaceType.Perfumery && request.Enabled.Value)
            throw new ValidationException(
                "Perfumaria não aceita reservas pela Maré: não há mesa " +
                "nem horário para reservar numa perfumaria.");
        // Agenda do estúdio: campo omitido preserva. Não-estúdio com
        // campo de agenda é 400 (desligar o que já está desligado é
        // no-op tolerado, para cliente que sempre manda o campo).
        var hasStudioFields = request.StudioBookingEnabled is not null
            || request.StudioAutoConfirm is not null
            || request.SlotStepMinutes is not null
            || request.MinLeadMinutes is not null;
        if (lot.Type != PlaceType.BeautyStudio && hasStudioFields
            && request.StudioBookingEnabled != false)
            throw new ValidationException(
                "Agenda com profissionais só existe em estúdio de beleza.");
        if (lot.Type != PlaceType.BeautyStudio
            && (request.StudioAutoConfirm is not null
                || request.SlotStepMinutes is not null
                || request.MinLeadMinutes is not null))
            throw new ValidationException(
                "Agenda com profissionais só existe em estúdio de beleza.");

        var studioEnabled = request.StudioBookingEnabled
            ?? lot.StudioBookingEnabled;
        var studioAutoConfirm = request.StudioAutoConfirm
            ?? lot.StudioAutoConfirm;
        var slotStep = request.SlotStepMinutes ?? lot.StudioSlotStepMinutes;
        var minLead = request.MinLeadMinutes ?? lot.StudioMinLeadMinutes;

        // Trava de plano genérica (Plus): LIGAR ou reconfigurar
        // reservas exige Plus; desligar é sempre permitido, e manter
        // ligado sem mudar nada também (grandfather — dono que caiu
        // de plano consegue desligar a agenda do estúdio sem a trava
        // genérica barrar o mesmo PUT).
        var genericChanges = request.Enabled.Value != lot.ReservationsEnabled
            || request.Capacity.Value != lot.ReservationCapacity;
        if (request.Enabled.Value && genericChanges)
            await planGate.RequireAsync(ownerId, PlanFeature.Reservations,
                cancellationToken);

        // Trava da agenda (Pro): LIGAR exige estúdio + Pro; desligar é
        // sempre permitido. Configurar passo/antecedência/confirmação
        // automática com a agenda ligada (agora ou no resultado) exige
        // Pro; com ela desligada, pré-configurar é livre.
        var studioConfigChanges = studioAutoConfirm != lot.StudioAutoConfirm
            || slotStep != lot.StudioSlotStepMinutes
            || minLead != lot.StudioMinLeadMinutes;
        var turningStudioOn = studioEnabled && !lot.StudioBookingEnabled;
        if (turningStudioOn
            || (studioConfigChanges
                && (lot.StudioBookingEnabled || studioEnabled)))
            await planGate.RequireAsync(ownerId, PlanFeature.StudioBooking,
                cancellationToken);

        // Faixas conferidas no Domain (400 em português).
        lot.SetReservationSettings(request.Enabled.Value, request.Capacity.Value);
        lot.SetStudioBookingSettings(studioEnabled, studioAutoConfirm,
            slotStep, minLead);
        await parkingLots.SaveChangesAsync(cancellationToken);
        return new ReservationSettingsResponse(
            lot.ReservationsEnabled, lot.ReservationCapacity,
            lot.StudioBookingEnabled, lot.StudioAutoConfirm,
            lot.StudioSlotStepMinutes, lot.StudioMinLeadMinutes);
    }

    // ----- dono: decisões -----

    /// <summary>Dono confirma um pedido pendente. Outro dono/reserva de outro local: 404.</summary>
    public Task<ReservationResponse> ConfirmAsync(Guid ownerId, Guid placeId,
        Guid reservationId, CancellationToken cancellationToken = default) =>
        DecideAsync(ownerId, placeId, reservationId, Decision.Confirm,
            reason: null, cancellationToken);

    /// <summary>Dono recusa um pedido pendente, com motivo obrigatório.</summary>
    public Task<ReservationResponse> RejectAsync(Guid ownerId, Guid placeId,
        Guid reservationId, ReservationReasonRequest request,
        CancellationToken cancellationToken = default) =>
        DecideAsync(ownerId, placeId, reservationId, Decision.Reject,
            request.Reason, cancellationToken);

    /// <summary>Dono cancela reserva pendente/confirmada antes do início; motivo opcional.</summary>
    public Task<ReservationResponse> CancelByOwnerAsync(Guid ownerId,
        Guid placeId, Guid reservationId, ReservationReasonRequest request,
        CancellationToken cancellationToken = default) =>
        DecideAsync(ownerId, placeId, reservationId, Decision.Cancel,
            request.Reason, cancellationToken);

    /// <summary>Dono marca que a pessoa veio (confirmada, depois do início).</summary>
    public Task<ReservationResponse> CompleteAsync(Guid ownerId, Guid placeId,
        Guid reservationId, CancellationToken cancellationToken = default) =>
        DecideAsync(ownerId, placeId, reservationId, Decision.Complete,
            reason: null, cancellationToken);

    /// <summary>Dono marca que a pessoa não apareceu (confirmada, depois do início).</summary>
    public Task<ReservationResponse> MarkNoShowAsync(Guid ownerId, Guid placeId,
        Guid reservationId, CancellationToken cancellationToken = default) =>
        DecideAsync(ownerId, placeId, reservationId, Decision.NoShow,
            reason: null, cancellationToken);

    private enum Decision { Confirm, Reject, Cancel, Complete, NoShow }

    private async Task<ReservationResponse> DecideAsync(Guid ownerId,
        Guid placeId, Guid reservationId, Decision decision, string? reason,
        CancellationToken cancellationToken)
    {
        var lot = await GetOwnedLotAsync(ownerId, placeId, cancellationToken);
        var reservation = await reservations.GetByIdAsync(
            reservationId, cancellationToken);
        if (reservation is null || reservation.ParkingLotId != placeId)
            throw new NotFoundException("Reserva não encontrada.");

        // Expirar antes de agir (persistido mesmo se a ação falhar):
        // pendente vencida vira expired e a transição abaixo recusa.
        await ExpireLazilyAsync([reservation], NowUtc(), cancellationToken);
        await reservations.InTransactionAsync(async () =>
        {
            // Mesmo lock dos pedidos: decisões simultâneas sobre as
            // reservas do local serializam e a segunda relê o estado
            // já decidido (transição inválida vira 400, sem sobrescrever).
            await reservations.LockLotAsync(placeId, cancellationToken);
            await reservations.ReloadAsync(reservation, cancellationToken);
            var now = NowUtc();
            switch (decision)
            {
                case Decision.Confirm: reservation.Confirm(now); break;
                case Decision.Reject: reservation.Reject(reason, now); break;
                case Decision.Cancel: reservation.CancelByOwner(reason, now); break;
                case Decision.Complete: reservation.Complete(now); break;
                case Decision.NoShow: reservation.MarkNoShow(now); break;
            }
            await reservations.SaveChangesAsync(cancellationToken);
            return true;
        }, cancellationToken);

        // Avisos ao visitante depois do commit (concluir/falta não avisam).
        switch (decision)
        {
            case Decision.Confirm:
                await notificationService.NotifyReservationConfirmedAsync(
                    reservation, lot, cancellationToken);
                break;
            case Decision.Reject:
                await notificationService.NotifyReservationRejectedAsync(
                    reservation, lot, reservation.StatusReason,
                    cancellationToken);
                break;
            case Decision.Cancel:
                await notificationService.NotifyReservationCancelledByOwnerAsync(
                    reservation, lot, reservation.StatusReason,
                    cancellationToken);
                break;
        }
        // Tempo real para os dois lados, inclusive concluir/falta (que
        // não geram aviso): a tela do visitante e a fila do dono
        // acompanham o status novo sem recarregar na mão.
        await PushReservationChangedAsync(
            reservation, lot.OwnerId, cancellationToken);
        return ToResponse(reservation, lot, reservation.User?.Name ?? string.Empty,
            reservation.User?.Email, reservation.User?.AvatarUrl);
    }

    // ----- validação do pedido -----

    private record CreateFields(DateTime StartsAtUtc, DateTime EndsAtUtc,
        int DurationMinutes, int PartySize, string? Phone, string? Note);

    private static CreateFields ParseCreateRequest(
        CreateReservationRequest request, DateTime nowUtc)
    {
        if (request.StartsAtUtc is null)
            throw new ValidationException(
                "Informe o início da reserva (startsAtUtc), em ISO 8601 UTC.");
        var startsAtUtc = AsUtc(request.StartsAtUtc.Value);
        if (startsAtUtc <= nowUtc)
            throw new ValidationException(
                "O início da reserva deve ser no futuro.");
        if (startsAtUtc > nowUtc.AddDays(MaxAdvanceDays))
            throw new ValidationException(
                $"Reservas podem ser pedidas com no máximo {MaxAdvanceDays} " +
                "dias de antecedência.");
        if (request.DurationMinutes is not { } duration
            || !Reservation.AllowedDurationMinutes.Contains(duration))
            throw new ValidationException(
                "A duração da reserva (durationMinutes) deve ser 60, 120, " +
                "180 ou 240 minutos.");
        if (request.PartySize is not { } partySize
            || partySize is < Reservation.MinPartySize
                or > Reservation.MaxPartySize)
            throw new ValidationException(
                $"A quantidade de pessoas (partySize) deve ser de " +
                $"{Reservation.MinPartySize} a {Reservation.MaxPartySize}.");
        var phone = ParsePhone(request.Phone);
        var note = ParseNote(request.Note);
        return new CreateFields(startsAtUtc, startsAtUtc.AddMinutes(duration),
            duration, partySize, phone, note);
    }

    internal static string? ParseNote(string? note)
    {
        var trimmed = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (trimmed is { Length: > Reservation.MaxNoteLength })
            throw new ValidationException(
                $"A observação deve ter no máximo " +
                $"{Reservation.MaxNoteLength} caracteres.");
        return trimmed;
    }

    internal static string? ParsePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
            return null;
        var trimmed = phone.Trim();
        var valid = trimmed.Length is >= 8 and <= Reservation.MaxPhoneLength
            && trimmed.All(c => char.IsAsciiDigit(c)
                                || c is ' ' or '+' or '(' or ')' or '-');
        if (!valid)
            throw new ValidationException(
                "Telefone inválido: informe de 8 a 20 caracteres, só " +
                "dígitos, espaços e +()- (ex.: (13) 99999-0000), ou deixe vazio.");
        return trimmed;
    }

    /// <summary>Regras que dependem do local: dono, ligado e horário de funcionamento.</summary>
    private static void ValidateReservable(ParkingLot lot, Guid userId,
        CreateFields fields)
    {
        if (lot.OwnerId == userId)
            throw new ValidationException(
                "Você não pode reservar no seu próprio local.");
        if (!lot.ReservationsEnabled)
            throw new ValidationException(
                "Este local não aceita reservas no momento.");
        if (!FitsOpeningHours(lot.WeeklyHours.ToList(), fields.StartsAtUtc,
                fields.EndsAtUtc, out var message))
            throw new ValidationException(message);
    }

    /// <summary>
    /// O intervalo [início, fim] cabe no horário de funcionamento? Sem
    /// horário cadastrado, cabe sempre. Com horário, monta os
    /// intervalos abertos dos dias envolvidos (dia anterior incluso,
    /// para a virada de madrugada; 24 horas cobre o dia inteiro; dia
    /// fechado não abre intervalo), funde os encostados/sobrepostos
    /// (ex.: 24 horas de dois dias seguidos) e exige um intervalo
    /// aberto cobrindo o pedido inteiro — começar antes de abrir ou
    /// terminar depois de fechar recusa, terminar exatamente no
    /// fechamento aceita. A comparação é no fuso America/Sao_Paulo,
    /// que é onde o horário da semana vive.
    /// </summary>
    internal static bool FitsOpeningHours(
        IReadOnlyCollection<OpeningHour> weeklyHours, DateTime startsAtUtc,
        DateTime endsAtUtc, out string message)
    {
        message = string.Empty;
        if (weeklyHours.Count == 0)
            return true;

        var byDay = weeklyHours.ToDictionary(h => h.DayOfWeek);
        var startLocal = TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.SpecifyKind(startsAtUtc, DateTimeKind.Utc),
            SaoPauloTimeZone);
        var endLocal = TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.SpecifyKind(endsAtUtc, DateTimeKind.Utc),
            SaoPauloTimeZone);

        var intervals = new List<(DateTime From, DateTime To)>();
        for (var date = startLocal.Date.AddDays(-1);
             date <= endLocal.Date;
             date = date.AddDays(1))
        {
            if (!byDay.TryGetValue(date.DayOfWeek, out var entry)
                || entry.IsClosed)
                continue;
            if (entry.Is24Hours)
            {
                intervals.Add((date, date.AddDays(1)));
                continue;
            }
            var opens = date.Add(entry.OpensAt!.Value.ToTimeSpan());
            // Fechar antes de abrir = virada de madrugada (fecha amanhã).
            var closes = entry.ClosesAt!.Value > entry.OpensAt.Value
                ? date.Add(entry.ClosesAt.Value.ToTimeSpan())
                : date.AddDays(1).Add(entry.ClosesAt.Value.ToTimeSpan());
            intervals.Add((opens, closes));
        }

        // Funde intervalos sobrepostos/encostados: o pedido pode
        // atravessar a meia-noite entre dois dias abertos encostados
        // (ex.: sexta 18:00–02:00 + sábado 24 horas).
        var merged = new List<(DateTime From, DateTime To)>();
        foreach (var interval in intervals.OrderBy(i => i.From))
        {
            if (merged.Count > 0 && interval.From <= merged[^1].To)
                merged[^1] = (merged[^1].From,
                    interval.To > merged[^1].To ? interval.To : merged[^1].To);
            else
                merged.Add(interval);
        }

        if (merged.Any(i => startLocal >= i.From && endLocal <= i.To))
            return true;

        var startDay = byDay.GetValueOrDefault(startLocal.DayOfWeek);
        var dayLabel = startDay is null
            ? "fechado"
            : OpeningHoursCalculator.DayLabel(startDay);
        message =
            $"O horário pedido ({startLocal:dd/MM 'às' HH:mm}–{endLocal:HH:mm}) " +
            "está fora do horário de funcionamento do local " +
            $"({OpeningHour.DayName(startLocal.DayOfWeek)}: {dayLabel}). " +
            "Escolha um horário dentro do funcionamento.";
        return false;
    }

    // ----- filtros da lista do dono -----

    private static string? ParseStatusFilter(string? status)
    {
        if (string.IsNullOrWhiteSpace(status))
            return null;
        var trimmed = status.Trim();
        var match = Reservation.AllStatuses.FirstOrDefault(
            s => string.Equals(s, trimmed, StringComparison.OrdinalIgnoreCase));
        return match ?? throw new ValidationException(
            "Status inválido. Use pending, confirmed, rejected, cancelled, " +
            "completed, noShow ou expired.");
    }

    private static (DateTime FromUtc, DateTime ToUtc)? ParseDateFilter(
        string? date)
    {
        if (string.IsNullOrWhiteSpace(date))
            return null;
        if (!DateOnly.TryParseExact(date.Trim(), "yyyy-MM-dd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            throw new ValidationException(
                "Data inválida (date): use o formato YYYY-MM-DD.");
        // Dia local de São Paulo do início, convertido para o intervalo UTC.
        var fromUtc = TimeZoneInfo.ConvertTimeToUtc(
            day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified),
            SaoPauloTimeZone);
        var toUtc = TimeZoneInfo.ConvertTimeToUtc(
            day.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified),
            SaoPauloTimeZone);
        return (fromUtc, toUtc);
    }

    // ----- internos -----

    /// <summary>
    /// Expiração preguiçosa persistida: pendentes com início já passado
    /// viram expired e gravam na hora (listar/agir). Sem mudança, não
    /// grava nada. O que expirou de verdade empurra reservationChanged
    /// (expired) para visitante e dono depois da gravação — inclusive
    /// quando a expiração acontece ao tentar agir e a ação em seguida
    /// é recusada (o status mudou e persistiu, então o evento vale).
    /// </summary>
    private async Task ExpireLazilyAsync(
        IReadOnlyCollection<Reservation> rows, DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        var expired = rows
            .Where(row => row.ExpireIfPendingPastStart(nowUtc))
            .ToList();
        if (expired.Count == 0)
            return;
        await reservations.SaveChangesAsync(cancellationToken);
        foreach (var row in expired)
            await PushReservationChangedAsync(
                row, row.ParkingLot?.OwnerId, cancellationToken);
    }

    /// <summary>
    /// reservationChanged para os dois lados da reserva (visitante e
    /// dono do local), sem duplicar se forem a mesma conta (não deve
    /// acontecer: dono não reserva o próprio local). Só depois do
    /// commit; falha de push nunca volta para cá (IRealtimeNotifier é
    /// best-effort).
    /// </summary>
    private async Task PushReservationChangedAsync(Reservation reservation,
        Guid? ownerId, CancellationToken cancellationToken)
    {
        var payload = new ReservationChangedPayload(
            reservation.Id, reservation.ParkingLotId, reservation.Status);
        await realtime.NotifyReservationChangedAsync(
            reservation.UserId, payload, cancellationToken);
        if (ownerId is { } owner && owner != reservation.UserId)
            await realtime.NotifyReservationChangedAsync(
                owner, payload, cancellationToken);
    }

    /// <summary>
    /// Próximas primeiro (pendentes/confirmadas que ainda não
    /// terminaram — inclui a que está acontecendo agora —, início mais
    /// perto primeiro), depois o histórico (todo o resto, início mais
    /// recente primeiro).
    /// </summary>
    private static IReadOnlyList<Reservation> OrderUpcomingFirst(
        IReadOnlyCollection<Reservation> rows, DateTime nowUtc)
    {
        bool IsUpcoming(Reservation r) =>
            r.Status is Reservation.StatusPending or Reservation.StatusConfirmed
            && r.EndsAtUtc > nowUtc;
        var upcoming = rows.Where(IsUpcoming)
            .OrderBy(r => r.StartsAtUtc).ThenBy(r => r.CreatedAtUtc);
        var history = rows.Where(r => !IsUpcoming(r))
            .OrderByDescending(r => r.StartsAtUtc)
            .ThenByDescending(r => r.CreatedAtUtc);
        return upcoming.Concat(history).ToList();
    }

    private async Task<ParkingLot> GetOwnedLotAsync(Guid ownerId, Guid placeId,
        CancellationToken cancellationToken)
    {
        var lot = await parkingLots.GetByIdAsync(placeId, cancellationToken);
        // 404 também quando é de outro dono: não confirma a existência.
        if (lot is null || !lot.IsActive || lot.OwnerId != ownerId)
            throw new NotFoundException("Local não encontrado.");
        return lot;
    }

    private static ReservationResponse ToResponse(Reservation reservation,
        ParkingLot lot, string visitorName, string? visitorEmail,
        string? customerAvatarUrl = null) =>
        ReservationResponseMapper.ToResponse(
            reservation, lot, visitorName, visitorEmail, customerAvatarUrl);

    private async Task<User> GetUserOrThrowAsync(Guid userId,
        CancellationToken cancellationToken) =>
        await users.GetByIdAsync(userId, cancellationToken)
        ?? throw new InvalidCredentialsException(
            "Sua sessão não é mais válida. Entre novamente.");

    private static DateTime AsUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };

    private DateTime NowUtc() => timeProvider.GetUtcNow().UtcDateTime;
}
