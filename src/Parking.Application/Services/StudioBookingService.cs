using System.Globalization;
using Parking.Application.Common;
using Parking.Application.Dtos;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;

namespace Parking.Application.Services;

/// <summary>
/// Agenda de verdade do estúdio de beleza: profissionais (serviços que
/// atendem + jornada semanal), bloqueios, leitura pública da agenda,
/// grade de horários livres, agendamento do visitante e remarcação
/// pelo dono. Só <see cref="PlaceType.BeautyStudio"/> muda — os demais
/// tipos seguem na reserva genérica (ReservationService), intactos.
/// Administração não gerencia agenda de terceiro: as rotas são do dono
/// (posse conferida; outro dono é 404, não-estúdio é 400).
///
/// Plano: agenda é recurso Pro/Multi (PlanFeature.StudioBooking).
/// Criar/editar/ativar profissional, jornada e bloqueio exige Pro;
/// listar, desativar e excluir é sempre permitido (grandfather: dono
/// que caiu de plano não fica preso com a agenda ligada nem perde o
/// histórico; agendamento já feito continua gerenciável). Agendamento
/// NOVO exige dono Pro — a conta conferida é a do dono do local.
///
/// Agendamento: 1..N serviços disponíveis do local (duração e preço
/// somados, snapshot de cada um) + profissional ativo que atende
/// TODOS eles (ou qualquer um livre assim), início futuro com a antecedência
/// mínima do estúdio e em até 30 dias, slot da grade dentro de
/// funcionamento ∩ jornada, sem bloqueio e sem sobrepor
/// pendente-não-expirado/confirmado do mesmo profissional. Roda em
/// transação com lock da linha do local e reconferência completa
/// depois do lock: N pedidos simultâneos pelo mesmo slot, só um
/// entra. Nasce confirmed com confirmação automática, senão pending.
/// Cancelamento existente (visitante/dono) libera o slot
/// naturalmente — ocupado é só pendente válido/confirmado.
/// </summary>
public class StudioBookingService(
    IStudioRepository studio,
    IReservationRepository reservations,
    IParkingLotRepository parkingLots,
    IMenuRepository menus,
    IParkingLotEventRepository events,
    IUserRepository users,
    NotificationService notificationService,
    IRealtimeNotifier realtime,
    PlanGate planGate,
    TimeProvider timeProvider)
{
    /// <summary>Antecedência máxima do agendamento (igual à reserva genérica).</summary>
    public const int MaxAdvanceDays = ReservationService.MaxAdvanceDays;

    private static readonly TimeZoneInfo SaoPauloTimeZone =
        TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    // ----- dono: profissionais -----

    /// <summary>Profissionais do estúdio do dono. Outro dono: 404; não-estúdio: 400.</summary>
    public async Task<StudioProfessionalListResponse> ListProfessionalsAsync(
        Guid ownerId, Guid placeId, CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedStudioAsync(ownerId, placeId, cancellationToken);
        var professionals = await studio.ListProfessionalsAsync(
            lot.Id, cancellationToken);
        return new StudioProfessionalListResponse(
            professionals.Select(ToResponse).ToList());
    }

    /// <summary>Cria profissional (teto de 20). Exige Pro.</summary>
    public async Task<StudioProfessionalResponse> CreateProfessionalAsync(
        Guid ownerId, Guid placeId, CreateStudioProfessionalRequest request,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedStudioAsync(ownerId, placeId, cancellationToken);
        await planGate.RequireAsync(ownerId, PlanFeature.StudioBooking,
            cancellationToken);
        var name = ParseProfessionalName(request.Name);
        var serviceIds = await ValidateServiceIdsAsync(
            lot.Id, request.ServiceIds, cancellationToken);
        var existing = await studio.ListProfessionalsAsync(
            lot.Id, cancellationToken);
        if (existing.Count >= StudioProfessional.MaxProfessionalsPerLot)
            throw new ValidationException(
                $"O estúdio comporta no máximo " +
                $"{StudioProfessional.MaxProfessionalsPerLot} profissionais.");

        var professional = StudioProfessional.Create(lot.Id, name,
            request.IsActive ?? true, existing.Count, NowUtc());
        // Via DbSet (filhos novos idem): Id já preenchido + navegação
        // de pai rastreado viraria UPDATE em vez de INSERT.
        studio.AddProfessional(professional);
        foreach (var serviceId in serviceIds)
        {
            var link = new StudioProfessionalService(professional.Id, serviceId);
            professional.Services.Add(link);
            studio.AddProfessionalService(link);
        }
        await studio.SaveChangesAsync(cancellationToken);
        return ToResponse(professional);
    }

    /// <summary>
    /// Edita profissional. Editar nome/serviços ou ativar exige Pro;
    /// só desativar (sem mudar o resto) é sempre permitido.
    /// </summary>
    public async Task<StudioProfessionalResponse> UpdateProfessionalAsync(
        Guid ownerId, Guid placeId, Guid professionalId,
        UpdateStudioProfessionalRequest request,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedStudioAsync(ownerId, placeId, cancellationToken);
        var professional = await GetProfessionalOfLotAsync(
            lot.Id, professionalId, cancellationToken);
        var name = ParseProfessionalName(request.Name);
        var serviceIds = request.ServiceIds is null
            ? null
            : await ValidateServiceIdsAsync(
                lot.Id, request.ServiceIds, cancellationToken);
        var isActive = request.IsActive ?? professional.IsActive;

        var currentServiceIds = professional.Services
            .Select(s => s.MenuItemId).ToHashSet();
        var editsContent = name != professional.Name
            || (serviceIds is not null
                && !currentServiceIds.SetEquals(serviceIds));
        var activates = isActive && !professional.IsActive;
        if (editsContent || activates)
            await planGate.RequireAsync(ownerId, PlanFeature.StudioBooking,
                cancellationToken);

        professional.Update(name, isActive, NowUtc());
        if (serviceIds is not null)
            ReplaceServiceLinks(professional, serviceIds);
        await studio.SaveChangesAsync(cancellationToken);
        return ToResponse(professional);
    }

    /// <summary>
    /// Exclui o profissional (sempre permitido): vínculos e jornada
    /// caem em cascata, bloqueios só dele são apagados e agendamentos
    /// dele são desvinculados (snapshot fica). Renumera os restantes.
    /// </summary>
    public async Task DeleteProfessionalAsync(Guid ownerId, Guid placeId,
        Guid professionalId, CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedStudioAsync(ownerId, placeId, cancellationToken);
        var professional = await GetProfessionalOfLotAsync(
            lot.Id, professionalId, cancellationToken);
        var remaining = (await studio.ListProfessionalsAsync(
                lot.Id, cancellationToken))
            .Where(p => p.Id != professional.Id)
            .ToList();

        await studio.DetachReservationsFromProfessionalAsync(
            professional.Id, cancellationToken);
        await studio.RemoveBlocksOfProfessionalAsync(
            professional.Id, cancellationToken);
        studio.RemoveProfessional(professional);
        for (var index = 0; index < remaining.Count; index++)
            remaining[index].SetSortOrder(index);
        await studio.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Substitui a jornada semanal: days [] limpa (segue o local) ou
    /// traz os 7 dias únicos. Filhos novos via DbSet; dia que já
    /// existe é atualizado no lugar (índice único profissional+dia).
    /// Exige Pro.
    /// </summary>
    public async Task<StudioProfessionalResponse> UpdateWorkingHoursAsync(
        Guid ownerId, Guid placeId, Guid professionalId,
        UpdateStudioWorkingHoursRequest request,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedStudioAsync(ownerId, placeId, cancellationToken);
        var professional = await GetProfessionalOfLotAsync(
            lot.Id, professionalId, cancellationToken);
        await planGate.RequireAsync(ownerId, PlanFeature.StudioBooking,
            cancellationToken);
        var days = ParseWorkingHours(request.Days);

        if (days.Count == 0)
        {
            foreach (var hour in professional.WorkingHours.ToList())
            {
                professional.WorkingHours.Remove(hour);
                studio.RemoveWorkingHour(hour);
            }
        }
        else if (professional.WorkingHours.Count == 0)
        {
            foreach (var day in days)
            {
                var hour = StudioProfessionalWorkingHour.Create(
                    professional.Id, day.DayOfWeek, day.OpensAt, day.ClosesAt,
                    day.IsClosed, day.Is24Hours);
                professional.WorkingHours.Add(hour);
                studio.AddWorkingHour(hour);
            }
        }
        else
        {
            foreach (var day in days)
            {
                var existing = professional.WorkingHours
                    .First(h => h.DayOfWeek == day.DayOfWeek);
                existing.Update(day.OpensAt, day.ClosesAt, day.IsClosed,
                    day.Is24Hours);
            }
        }
        await studio.SaveChangesAsync(cancellationToken);
        return ToResponse(professional);
    }

    // ----- dono: bloqueios -----

    /// <summary>Bloqueios do estúdio do dono, início mais perto primeiro.</summary>
    public async Task<StudioBlockListResponse> ListBlocksAsync(
        Guid ownerId, Guid placeId, CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedStudioAsync(ownerId, placeId, cancellationToken);
        var blocks = await studio.ListBlocksAsync(lot.Id, cancellationToken);
        return new StudioBlockListResponse(blocks
            .OrderBy(b => b.StartsAtUtc).ThenBy(b => b.CreatedAtUtc)
            .Select(ToResponse).ToList());
    }

    /// <summary>Cria bloqueio (do profissional ou do local todo). Exige Pro.</summary>
    public async Task<StudioBlockResponse> CreateBlockAsync(
        Guid ownerId, Guid placeId, CreateStudioBlockRequest request,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedStudioAsync(ownerId, placeId, cancellationToken);
        await planGate.RequireAsync(ownerId, PlanFeature.StudioBooking,
            cancellationToken);
        if (request.StartsAtUtc is null || request.EndsAtUtc is null)
            throw new ValidationException(
                "Informe o início e o fim do bloqueio.");
        StudioProfessional? professional = null;
        if (request.ProfessionalId is { } professionalId
            && professionalId != Guid.Empty)
        {
            professional = await GetProfessionalOfLotAsync(
                lot.Id, professionalId, cancellationToken);
        }
        var existing = await studio.ListBlocksAsync(lot.Id, cancellationToken);
        if (existing.Count >= StudioTimeBlock.MaxBlocksPerLot)
            throw new ValidationException(
                $"O estúdio comporta no máximo {StudioTimeBlock.MaxBlocksPerLot} " +
                "bloqueios de agenda. Exclua os antigos para criar novos.");

        // Validações de intervalo/motivo no Domain (400 em português).
        var block = StudioTimeBlock.Create(lot.Id, professional?.Id,
            AsUtc(request.StartsAtUtc.Value), AsUtc(request.EndsAtUtc.Value),
            request.Reason, NowUtc());
        studio.AddBlock(block);
        await studio.SaveChangesAsync(cancellationToken);
        return ToResponse(block, professional?.Name);
    }

    /// <summary>Exclui um bloqueio (sempre permitido).</summary>
    public async Task DeleteBlockAsync(Guid ownerId, Guid placeId, Guid blockId,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedStudioAsync(ownerId, placeId, cancellationToken);
        var block = await studio.GetBlockAsync(blockId, cancellationToken);
        if (block is null || block.ParkingLotId != lot.Id)
            throw new NotFoundException("Bloqueio não encontrado.");
        studio.RemoveBlock(block);
        await studio.SaveChangesAsync(cancellationToken);
    }

    // ----- público: agenda e grade -----

    /// <summary>
    /// Agenda pública do estúdio (sem login). Local inexistente,
    /// inativo, não aprovado ou que não é estúdio: 404.
    /// </summary>
    public async Task<StudioBookingResponse> GetPublicBookingAsync(
        Guid placeId, CancellationToken cancellationToken = default)
    {
        var lot = await GetPublicStudioAsync(placeId, cancellationToken);
        var (services, professionals) = await LoadPublicCatalogAsync(
            lot.Id, cancellationToken);
        var reason = await UnavailableReasonAsync(
            lot, services, professionals, cancellationToken);
        return new StudioBookingResponse(
            lot.Id,
            Enabled: reason is null,
            lot.StudioAutoConfirm,
            lot.StudioSlotStepMinutes,
            lot.StudioMinLeadMinutes,
            MaxAdvanceDays,
            services,
            professionals.Select(p => new StudioBookingProfessionalResponse(
                p.Id, p.Name, p.PhotoUrl,
                p.Services.Select(s => s.MenuItemId).ToList())).ToList(),
            reason);
    }

    /// <summary>
    /// Grade de horários livres de um dia para 1..N serviços (sem
    /// login): a duração considerada é a soma e só entra profissional
    /// que atende TODOS os serviços. Sem professionalId = qualquer
    /// profissional assim (um slot por início). Agenda indisponível,
    /// serviço/profissional inválido ou data fora da janela: 400 em
    /// português. Não-estúdio: 404.
    /// </summary>
    public async Task<StudioSlotsResponse> GetPublicSlotsAsync(
        Guid placeId, IReadOnlyList<Guid>? serviceIds, Guid? professionalId,
        string? date, CancellationToken cancellationToken = default)
    {
        var lot = await GetPublicStudioAsync(placeId, cancellationToken);
        var day = ParseSlotDate(date);
        var requestedIds = NormalizeServiceIds(serviceIds);
        var (services, professionals) = await LoadPublicCatalogAsync(
            lot.Id, cancellationToken);
        var reason = await UnavailableReasonAsync(
            lot, services, professionals, cancellationToken);
        if (reason is not null)
            throw new ValidationException(UnavailableMessage(reason));
        var chosen = ResolveServices(services, requestedIds);
        var eligible = EligibleProfessionals(professionals, requestedIds,
            professionalId);
        var totalDuration = chosen.Sum(service => service.DurationMinutes);

        var now = NowUtc();
        var busy = await LoadBusyAsync(lot.Id, day, now,
            excludeReservationId: null, cancellationToken);
        var slots = StudioSlotCalculator.FreeSlots(
            day, totalDuration, lot.StudioSlotStepMinutes,
            lot.StudioMinLeadMinutes, now, lot.WeeklyHours.ToList(),
            eligible.Select(ToSchedule).ToList(), busy);
        return new StudioSlotsResponse(
            day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            chosen[0].Id, totalDuration,
            slots.Select(slot => new StudioSlotResponse(
                slot.StartsAtUtc, slot.EndsAtUtc, slot.ProfessionalId,
                slot.ProfessionalName)).ToList(),
            requestedIds, chosen.Sum(service => service.Price));
    }

    /// <summary>
    /// Lista de serviços do pedido/grade: 1..10 ids, sem vazio nem
    /// repetido. Erro é 400 em português, sem termo técnico.
    /// </summary>
    internal static IReadOnlyList<Guid> NormalizeServiceIds(
        IReadOnlyList<Guid>? serviceIds)
    {
        if (serviceIds is null || serviceIds.Count == 0)
            throw new ValidationException(
                "Informe o serviço para ver os horários livres.");
        if (serviceIds.Count > Reservation.MaxStudioServices)
            throw new ValidationException(
                $"Um agendamento pode ter no máximo " +
                $"{Reservation.MaxStudioServices} serviços.");
        if (serviceIds.Any(id => id == Guid.Empty)
            || serviceIds.Distinct().Count() != serviceIds.Count)
            throw new ValidationException(
                "A lista de serviços não pode repetir o mesmo serviço.");
        return serviceIds;
    }

    /// <summary>Serviços escolhidos, na ordem pedida; algum fora do catálogo é 400.</summary>
    private static IReadOnlyList<StudioBookingServiceResponse> ResolveServices(
        IReadOnlyList<StudioBookingServiceResponse> catalog,
        IReadOnlyList<Guid> serviceIds) =>
        serviceIds.Select(id => catalog.FirstOrDefault(s => s.Id == id)
            ?? throw new ValidationException(
                "Serviço não encontrado ou indisponível neste estúdio."))
            .ToList();

    // ----- visitante: agendar -----

    /// <summary>
    /// Agenda 1..N serviços no estúdio (chamado pelo ReservationService
    /// quando o pedido traz serviceId/serviceIds). Ver regras no resumo da
    /// classe; sucesso é o DTO do agendamento (201 no controller).
    /// </summary>
    public async Task<ReservationResponse> CreateBookingAsync(
        Guid userId, Guid placeId, CreateReservationRequest request,
        CancellationToken cancellationToken = default)
    {
        var user = await users.GetByIdAsync(userId, cancellationToken)
            ?? throw new InvalidCredentialsException(
                "Sua sessão não é mais válida. Entre novamente.");
        var now = NowUtc();
        var startsAtUtc = ParseBookingStart(request, now);
        var phone = ReservationService.ParsePhone(request.Phone);
        var note = ReservationService.ParseNote(request.Note);
        var serviceIds = RequestedServiceIds(request);

        var lot = await parkingLots.GetActiveByIdAsync(placeId, cancellationToken)
            ?? throw new NotFoundException("Local não encontrado.");
        ValidateBookable(lot, userId);
        await planGate.RequireAsync(lot.OwnerId, PlanFeature.StudioBooking,
            cancellationToken);

        var created = await reservations.InTransactionAsync(async () =>
        {
            // Lock primeiro (mesmo padrão da reserva genérica):
            // serializa os agendamentos do local e a reconferência
            // completa abaixo enxerga o estado de quem estava na
            // frente — N pedidos pelo mesmo slot, só um entra.
            if (!await reservations.LockLotAsync(placeId, cancellationToken))
                throw new NotFoundException("Local não encontrado.");
            var freshLot = await parkingLots.GetByIdAsync(
                placeId, cancellationToken);
            if (freshLot is null || !freshLot.IsPubliclyVisible)
                throw new NotFoundException("Local não encontrado.");
            ValidateBookable(freshLot, userId);
            await planGate.RequireAsync(freshLot.OwnerId,
                PlanFeature.StudioBooking, cancellationToken);

            var (services, professionals) = await LoadPublicCatalogAsync(
                freshLot.Id, cancellationToken);
            var chosen = ResolveServices(services, serviceIds);
            var eligible = EligibleProfessionals(professionals, serviceIds,
                request.ProfessionalId);
            var totalDuration = chosen.Sum(service => service.DurationMinutes);
            var endsAtUtc = startsAtUtc.AddMinutes(totalDuration);
            var day = DateOnly.FromDateTime(UtcToLocal(startsAtUtc));
            var busy = await LoadBusyAsync(freshLot.Id, day, now,
                excludeReservationId: null, cancellationToken);
            var professional = PickProfessional(freshLot, eligible,
                startsAtUtc, endsAtUtc, totalDuration, now, busy,
                requestedProfessional: request.ProfessionalId is not null);

            var booking = Reservation.CreateStudioBooking(
                placeId, userId, startsAtUtc,
                chosen.Select(service => new StudioBookingServiceSnapshot(
                    service.Id, service.Name, service.DurationMinutes,
                    service.Price)).ToList(),
                professional.Id, professional.Name,
                freshLot.StudioAutoConfirm, phone, note, now);
            reservations.Add(booking);
            // Filhos novos via DbSet (Id preenchido + navegação de pai
            // rastreado viraria UPDATE em vez de INSERT).
            foreach (var item in booking.Services)
                reservations.AddServiceItem(item);
            await events.AddRangeAsync(
                [ParkingLotEvent.Create(placeId,
                    ParkingLotEventType.ReservationRequest, now)],
                cancellationToken);
            await reservations.SaveChangesAsync(cancellationToken);
            return (Reservation: booking, Lot: freshLot);
        }, cancellationToken);

        // Avisos depois do commit: dono recebe o agendamento novo;
        // cliente recebe a confirmação quando nasceu confirmado
        // (autoConfirm). Tipos/dedupes existentes, sem duplicar.
        await notificationService.NotifyReservationCreatedAsync(
            created.Reservation, created.Lot, user.Name, cancellationToken);
        if (created.Reservation.Status == Reservation.StatusConfirmed)
            await notificationService.NotifyReservationConfirmedAsync(
                created.Reservation, created.Lot, cancellationToken);
        await PushReservationChangedAsync(created.Reservation,
            created.Lot.OwnerId, cancellationToken);
        return ReservationResponseMapper.ToResponse(
            created.Reservation, created.Lot, user.Name, visitorEmail: null,
            user.AvatarUrl);
    }

    // ----- dono: remarcar -----

    /// <summary>
    /// Remarca um agendamento de estúdio pendente/confirmado futuro
    /// para outro slot livre (podendo trocar o profissional, que
    /// precisa atender o serviço). Lock do local + reconferência,
    /// excluindo ele mesmo da ocupação. Avisa o cliente. Outro
    /// dono/reserva de outro local: 404. Não exige plano: remarcar
    /// agendamento já feito é gestão do que existe (grandfather).
    /// </summary>
    public async Task<ReservationResponse> RescheduleAsync(
        Guid ownerId, Guid placeId, Guid reservationId,
        RescheduleReservationRequest request,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedLotAsync(ownerId, placeId, cancellationToken);
        if (lot.Type != PlaceType.BeautyStudio)
            throw new ValidationException(
                "Remarcar assim só vale para agendamento de estúdio de beleza.");
        var reservation = await reservations.GetByIdAsync(
            reservationId, cancellationToken);
        if (reservation is null || reservation.ParkingLotId != placeId)
            throw new NotFoundException("Reserva não encontrada.");
        if (!reservation.IsStudioBooking)
            throw new ValidationException(
                "Só agendamento de estúdio de beleza pode ser remarcado assim.");
        var now = NowUtc();
        if (request.StartsAtUtc is null)
            throw new ValidationException(
                "Informe o novo início do agendamento.");
        var startsAtUtc = AsUtc(request.StartsAtUtc.Value);
        if (startsAtUtc <= now)
            throw new ValidationException(
                "O novo horário do agendamento deve ser no futuro.");
        if (startsAtUtc > now.AddDays(MaxAdvanceDays))
            throw new ValidationException(
                $"Agendamentos podem ser remarcados com no máximo " +
                $"{MaxAdvanceDays} dias de antecedência.");

        // Expiração preguiçosa antes de agir, como nas decisões.
        if (reservation.ExpireIfPendingPastStart(now))
            await reservations.SaveChangesAsync(cancellationToken);

        var duration = reservation.ServiceDurationMinutes
            ?? reservation.DurationMinutes;
        var endsAtUtc = startsAtUtc.AddMinutes(duration);

        await reservations.InTransactionAsync(async () =>
        {
            await reservations.LockLotAsync(placeId, cancellationToken);
            await reservations.ReloadAsync(reservation, cancellationToken);
            var freshLot = await parkingLots.GetByIdAsync(
                placeId, cancellationToken) ?? lot;

            var professionals = await studio.ListProfessionalsAsync(
                placeId, cancellationToken);
            StudioProfessional professional;
            if (request.ProfessionalId is { } newProfessionalId
                && newProfessionalId != Guid.Empty)
            {
                professional = professionals.FirstOrDefault(
                        p => p.Id == newProfessionalId)
                    ?? throw new ValidationException(
                        "Profissional não encontrado neste estúdio.");
                if (!professional.IsActive)
                    throw new ValidationException(
                        "Este profissional está desativado e não recebe " +
                        "agendamentos.");
                var bookedServiceIds = reservation.Services
                    .Where(item => item.MenuItemId is not null)
                    .Select(item => item.MenuItemId!.Value)
                    .ToList();
                if (bookedServiceIds.Count == 0
                    && reservation.ServiceId is { } legacyServiceId)
                    bookedServiceIds = [legacyServiceId];
                if (!AttendsAll(professional, bookedServiceIds))
                    throw new ValidationException(
                        bookedServiceIds.Count > 1
                            ? "Este profissional não atende todos os " +
                              "serviços agendados."
                            : "Este profissional não atende o serviço agendado.");
            }
            else
            {
                // Mantém o profissional atual (mesmo desativado depois
                // do agendamento: remarcar não é agendamento novo).
                professional = professionals.FirstOrDefault(
                        p => p.Id == reservation.ProfessionalId)
                    ?? throw new ValidationException(
                        "O profissional deste agendamento não existe mais; " +
                        "escolha outro profissional para remarcar.");
            }

            var day = DateOnly.FromDateTime(UtcToLocal(startsAtUtc));
            var busy = await LoadBusyAsync(placeId, day, now,
                excludeReservationId: reservation.Id, cancellationToken);
            // Antecedência mínima é regra do pedido do cliente; o dono
            // remarcando pode encaixar mais perto — grade, bloqueio e
            // ocupação continuam valendo.
            ValidateSlotFree(freshLot, professional, startsAtUtc, endsAtUtc,
                duration, busy, minLeadMinutes: 0, now);

            reservation.RescheduleStudioBooking(startsAtUtc,
                professional.Id, professional.Name, now);
            await reservations.SaveChangesAsync(cancellationToken);
            return true;
        }, cancellationToken);

        await notificationService.NotifyReservationRescheduledAsync(
            reservation, lot, cancellationToken);
        await PushReservationChangedAsync(reservation, lot.OwnerId,
            cancellationToken);
        return ReservationResponseMapper.ToResponse(reservation, lot,
            reservation.User?.Name ?? string.Empty, reservation.User?.Email,
            reservation.User?.AvatarUrl);
    }

    // ----- regras compartilhadas -----

    /// <summary>
    /// O local aceita agendamento de estúdio agora (tipo, dono, ligado)?
    /// Plano é conferido à parte (403 nomeando o Pro).
    /// </summary>
    private static void ValidateBookable(ParkingLot lot, Guid userId)
    {
        if (lot.Type != PlaceType.BeautyStudio)
            throw new ValidationException(
                "Agendamento com serviço e profissional só existe em " +
                "estúdio de beleza.");
        if (lot.OwnerId == userId)
            throw new ValidationException(
                "Você não pode agendar no seu próprio local.");
        if (!lot.ReservationsEnabled || !lot.StudioBookingEnabled)
            throw new ValidationException(
                "Este estúdio não aceita agendamentos online no momento.");
    }

    /// <summary>
    /// Escolhe quem atende no horário pedido: profissional pedido
    /// precisa estar livre; "qualquer um" pega o livre de menor
    /// sortOrder. Ninguém livre (ou fora da grade/bloqueado/ocupado)
    /// é 400 com a causa mais específica que der para afirmar.
    /// </summary>
    private StudioProfessional PickProfessional(
        ParkingLot lot, IReadOnlyList<StudioProfessional> eligible,
        DateTime startsAtUtc, DateTime endsAtUtc, int durationMinutes,
        DateTime nowUtc, IReadOnlyList<StudioSlotCalculator.BusyInterval> busy,
        bool requestedProfessional)
    {
        if (startsAtUtc < nowUtc.AddMinutes(lot.StudioMinLeadMinutes))
            throw new ValidationException(
                $"Agende com pelo menos {lot.StudioMinLeadMinutes} minuto(s) " +
                "de antecedência neste estúdio.");

        string? firstFailure = null;
        foreach (var professional in eligible
                     .OrderBy(p => p.SortOrder)
                     .ThenBy(p => p.Name, StringComparer.Ordinal)
                     .ThenBy(p => p.Id))
        {
            try
            {
                ValidateSlotFree(lot, professional, startsAtUtc, endsAtUtc,
                    durationMinutes, busy, lot.StudioMinLeadMinutes, nowUtc);
                return professional;
            }
            catch (ValidationException ex)
            {
                firstFailure ??= ex.Message;
            }
        }

        throw new ValidationException(requestedProfessional
            ? firstFailure ?? "Este horário não está livre. Tente outro horário."
            : "Nenhum profissional está livre neste horário. " +
              "Tente outro horário.");
    }

    /// <summary>Grade + bloqueio + ocupação de um profissional num intervalo.</summary>
    private void ValidateSlotFree(
        ParkingLot lot, StudioProfessional professional,
        DateTime startsAtUtc, DateTime endsAtUtc, int durationMinutes,
        IReadOnlyList<StudioSlotCalculator.BusyInterval> busy,
        int minLeadMinutes, DateTime nowUtc)
    {
        if (startsAtUtc < nowUtc.AddMinutes(minLeadMinutes))
            throw new ValidationException(
                $"Agende com pelo menos {minLeadMinutes} minuto(s) de " +
                "antecedência neste estúdio.");
        if (!StudioSlotCalculator.IsGridStart(startsAtUtc, durationMinutes,
                lot.StudioSlotStepMinutes, lot.WeeklyHours.ToList(),
                ToSchedule(professional)))
            throw new ValidationException(
                "Este horário está fora da grade de atendimento do " +
                "estúdio (funcionamento, jornada do profissional ou " +
                "passo da grade). Escolha um horário da grade.");
        var overlapping = busy.Where(b =>
                (b.ProfessionalId is null
                 || b.ProfessionalId == professional.Id)
                && b.StartsAtUtc < endsAtUtc && b.EndsAtUtc > startsAtUtc)
            .ToList();
        if (overlapping.Count > 0)
            throw new ValidationException(
                overlapping.Any(b => BlockKeys.Contains(Key(b)))
                    ? "Este horário está bloqueado na agenda do estúdio. " +
                      "Tente outro horário."
                    : "Este horário já está ocupado. Tente outro horário.");
    }

    // Bloqueios e ocupações viajam juntos para a grade; para a
    // mensagem de erro distinguir os dois sem mudar o contrato do
    // calculador, LoadBusyAsync registra as chaves dos bloqueios
    // carregados nesta requisição. (Escopo: instância scoped por
    // requisição, sem estado entre chamadas.)
    private readonly HashSet<string> BlockKeys = [];

    private static string Key(StudioSlotCalculator.BusyInterval interval) =>
        $"{interval.ProfessionalId}:{interval.StartsAtUtc.Ticks}:" +
        $"{interval.EndsAtUtc.Ticks}";


    /// <summary>
    /// Bloqueios + agendamentos ocupados que podem tocar o dia pedido
    /// (janela folgada de ±2 dias cobre virada e duração longa).
    /// Ocupado = pendente não expirado ou confirmado, de qualquer
    /// profissional do local (a grade filtra por profissional).
    /// </summary>
    private async Task<IReadOnlyList<StudioSlotCalculator.BusyInterval>>
        LoadBusyAsync(Guid placeId, DateOnly day, DateTime nowUtc,
            Guid? excludeReservationId, CancellationToken cancellationToken)
    {
        var dayStartUtc = LocalToUtc(day.ToDateTime(TimeOnly.MinValue));
        var fromUtc = dayStartUtc.AddDays(-2);
        var toUtc = dayStartUtc.AddDays(3);

        var busy = new List<StudioSlotCalculator.BusyInterval>();
        foreach (var block in await studio.ListBlocksAsync(
                     placeId, cancellationToken))
        {
            if (block.EndsAtUtc <= fromUtc || block.StartsAtUtc >= toUtc)
                continue;
            var interval = new StudioSlotCalculator.BusyInterval(
                block.ProfessionalId, AsUtc(block.StartsAtUtc),
                AsUtc(block.EndsAtUtc));
            busy.Add(interval);
            BlockKeys.Add(Key(interval));
        }

        var overlapping = await reservations.ListOverlappingAsync(
            placeId, fromUtc, toUtc, nowUtc, cancellationToken);
        foreach (var reservation in overlapping)
        {
            if (reservation.Id == excludeReservationId)
                continue;
            // Só agendamento de estúdio ocupa profissional; reserva
            // genérica antiga (grandfather) não bloqueia a grade.
            if (reservation.ProfessionalId is null)
                continue;
            busy.Add(new StudioSlotCalculator.BusyInterval(
                reservation.ProfessionalId, AsUtc(reservation.StartsAtUtc),
                AsUtc(reservation.EndsAtUtc)));
        }
        return busy;
    }

    /// <summary>Serviços disponíveis + profissionais ativos do local.</summary>
    private async Task<(IReadOnlyList<StudioBookingServiceResponse> Services,
        IReadOnlyList<StudioProfessional> Professionals)>
        LoadPublicCatalogAsync(Guid placeId, CancellationToken cancellationToken)
    {
        var categories = await menus.ListCategoriesAsync(
            placeId, cancellationToken);
        var services = categories
            .OrderBy(c => c.SortOrder)
            .SelectMany(c => c.Items
                .Where(i => i.IsAvailable)
                .OrderBy(i => i.SortOrder)
                .Select(i => new StudioBookingServiceResponse(
                    i.Id, c.Id, c.Name, i.Name, i.Description, i.Price,
                    i.DurationMinutes, i.IsFeatured, i.PhotoUrl)))
            .ToList();
        var professionals = (await studio.ListProfessionalsAsync(
                placeId, cancellationToken))
            .Where(p => p.IsActive)
            .ToList();
        return (services, professionals);
    }

    /// <summary>
    /// Por que a agenda pública está indisponível (null = disponível),
    /// na ordem do contrato: disabled → plan → noServices →
    /// noProfessionals → noHours.
    /// </summary>
    private async Task<string?> UnavailableReasonAsync(
        ParkingLot lot,
        IReadOnlyList<StudioBookingServiceResponse> services,
        IReadOnlyList<StudioProfessional> activeProfessionals,
        CancellationToken cancellationToken)
    {
        if (!lot.ReservationsEnabled || !lot.StudioBookingEnabled)
            return "disabled";
        if (!await planGate.HasAsync(lot.OwnerId, PlanFeature.StudioBooking,
                cancellationToken))
            return "plan";
        if (services.Count == 0)
            return "noServices";
        if (activeProfessionals.Count == 0)
            return "noProfessionals";
        var anyResolvable = activeProfessionals.Any(p =>
            StudioSlotCalculator.HasResolvableHours(
                lot.WeeklyHours.ToList(), ToSchedule(p)));
        return anyResolvable ? null : "noHours";
    }

    private static string UnavailableMessage(string reason) => reason switch
    {
        "plan" => "A agenda online deste estúdio está indisponível no momento.",
        "noServices" => "Este estúdio ainda não tem serviços disponíveis " +
                        "para agendamento online.",
        "noProfessionals" => "Este estúdio ainda não tem profissionais " +
                             "disponíveis para agendamento online.",
        "noHours" => "Este estúdio ainda não informou os horários de " +
                     "atendimento para agendamento online.",
        _ => "Este estúdio não aceita agendamentos online no momento.",
    };

    /// <summary>
    /// Profissionais ativos que atendem TODOS os serviços escolhidos;
    /// com professionalId pedido, só ele (inválido/inativo/não atende
    /// algum é 400).
    /// </summary>
    private static IReadOnlyList<StudioProfessional> EligibleProfessionals(
        IReadOnlyList<StudioProfessional> activeProfessionals,
        IReadOnlyList<Guid> serviceIds, Guid? professionalId)
    {
        if (professionalId is { } requested && requested != Guid.Empty)
        {
            var professional = activeProfessionals.FirstOrDefault(
                    p => p.Id == requested)
                ?? throw new ValidationException(
                    "Profissional não encontrado ou indisponível neste estúdio.");
            if (!AttendsAll(professional, serviceIds))
                throw new ValidationException(
                    serviceIds.Count > 1
                        ? "Este profissional não atende todos os serviços " +
                          "escolhidos. Escolha outro profissional ou ajuste " +
                          "os serviços."
                        : "Este profissional não atende o serviço escolhido.");
            return [professional];
        }

        var eligible = activeProfessionals
            .Where(p => AttendsAll(p, serviceIds))
            .ToList();
        if (eligible.Count == 0)
            throw new ValidationException(
                serviceIds.Count > 1
                    ? "Nenhum profissional atende todos esses serviços " +
                      "juntos. Tente agendar os serviços separados."
                    : "Nenhum profissional atende este serviço no momento.");
        return eligible;
    }

    /// <summary>Atende o serviço? Sem vínculos = atende todos.</summary>
    private static bool Attends(StudioProfessional professional, Guid serviceId) =>
        professional.Services.Count == 0
        || professional.Services.Any(s => s.MenuItemId == serviceId);

    /// <summary>Atende todos os serviços da lista (vazia = sim)?</summary>
    private static bool AttendsAll(StudioProfessional professional,
        IReadOnlyList<Guid> serviceIds) =>
        serviceIds.All(serviceId => Attends(professional, serviceId));

    /// <summary>
    /// Serviços do pedido: serviceIds manda; serviceId sozinho é o
    /// cliente antigo. Os dois juntos: serviceId precisa estar na
    /// lista, senão o pedido está contraditório (400).
    /// </summary>
    internal static IReadOnlyList<Guid> RequestedServiceIds(
        CreateReservationRequest request)
    {
        if (request.ServiceIds is { Count: > 0 } serviceIds)
        {
            var normalized = NormalizeServiceIds(serviceIds);
            if (request.ServiceId is { } single
                && !normalized.Contains(single))
                throw new ValidationException(
                    "O serviço informado não está na lista de serviços " +
                    "do agendamento. Confira a escolha e tente de novo.");
            return normalized;
        }
        if (request.ServiceId is { } serviceId && serviceId != Guid.Empty)
            return [serviceId];
        throw new ValidationException(
            "Escolha um serviço e um horário da grade para agendar.");
    }

    private static StudioSlotCalculator.ProfessionalSchedule ToSchedule(
        StudioProfessional professional) => new(
        professional.Id, professional.Name, professional.SortOrder,
        professional.WorkingHours.ToList());

    // ----- validações de entrada -----

    private static string ParseProfessionalName(string? name)
    {
        if (name is not null && name.Any(char.IsControl))
            throw new ValidationException(
                "Nome do profissional contém caracteres de controle não permitidos.");
        // Faixa no Domain (400 em português).
        return StudioProfessional.ValidateName(name);
    }

    /// <summary>
    /// serviceIds precisam ser serviços (itens) do próprio local, sem
    /// repetir. Vazio = atende todos.
    /// </summary>
    private async Task<IReadOnlyList<Guid>> ValidateServiceIdsAsync(
        Guid placeId, IReadOnlyList<Guid>? serviceIds,
        CancellationToken cancellationToken)
    {
        if (serviceIds is null || serviceIds.Count == 0)
            return [];
        if (serviceIds.Distinct().Count() != serviceIds.Count
            || serviceIds.Any(id => id == Guid.Empty))
            throw new ValidationException(
                "A lista de serviços do profissional não pode " +
                "repetir serviço nem trazer id vazio.");
        var categories = await menus.ListCategoriesAsync(
            placeId, cancellationToken);
        var ownItemIds = categories
            .SelectMany(c => c.Items.Select(i => i.Id))
            .ToHashSet();
        if (serviceIds.Any(id => !ownItemIds.Contains(id)))
            throw new ValidationException(
                "Todos os serviços do profissional precisam " +
                "ser serviços deste estúdio.");
        return serviceIds;
    }

    private void ReplaceServiceLinks(StudioProfessional professional,
        IReadOnlyList<Guid> serviceIds)
    {
        var wanted = serviceIds.ToHashSet();
        foreach (var link in professional.Services.ToList())
        {
            if (wanted.Contains(link.MenuItemId))
                continue;
            professional.Services.Remove(link);
            studio.RemoveProfessionalService(link);
        }
        var current = professional.Services
            .Select(s => s.MenuItemId).ToHashSet();
        foreach (var serviceId in serviceIds.Where(id => !current.Contains(id)))
        {
            var link = new StudioProfessionalService(professional.Id, serviceId);
            professional.Services.Add(link);
            studio.AddProfessionalService(link);
        }
    }

    private record ParsedDay(DayOfWeek DayOfWeek, TimeOnly? OpensAt,
        TimeOnly? ClosesAt, bool IsClosed, bool Is24Hours);

    private static IReadOnlyList<ParsedDay> ParseWorkingHours(
        IReadOnlyList<StudioWorkingHourDto>? days)
    {
        if (days is null)
            throw new ValidationException(
                "Informe a jornada da semana (days): lista vazia para " +
                "seguir o horário do local, ou os 7 dias.");
        if (days.Count == 0)
            return [];
        if (days.Count != 7
            || days.Select(d => d.DayOfWeek).Distinct().Count() != 7
            || days.Any(d => d.DayOfWeek is < 0 or > 6))
            throw new ValidationException(
                "A jornada deve trazer os 7 dias da semana " +
                "(dayOfWeek de 0 = domingo a 6 = sábado), sem repetir dia.");
        return days.Select(day => new ParsedDay(
            (DayOfWeek)day.DayOfWeek,
            ParseTime(day.OpensAt, day.DayOfWeek, "início"),
            ParseTime(day.ClosesAt, day.DayOfWeek, "fim"),
            day.IsClosed, day.Is24Hours)).ToList();
    }

    private static TimeOnly? ParseTime(string? value, int dayOfWeek, string label)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        if (!TimeOnly.TryParseExact(value.Trim(), "HH:mm",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            throw new ValidationException(
                $"Jornada de {OpeningHour.DayName((DayOfWeek)dayOfWeek)}: " +
                $"horário de {label} inválido (use o formato HH:mm, ex.: 09:00).");
        return time;
    }

    private DateOnly ParseSlotDate(string? date)
    {
        if (string.IsNullOrWhiteSpace(date)
            || !DateOnly.TryParseExact(date.Trim(), "yyyy-MM-dd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            throw new ValidationException(
                "Data inválida (date): use o formato YYYY-MM-DD.");
        var today = DateOnly.FromDateTime(UtcToLocal(NowUtc()));
        if (day < today)
            throw new ValidationException(
                "A data dos horários (date) não pode estar no passado.");
        if (day > today.AddDays(MaxAdvanceDays))
            throw new ValidationException(
                $"Horários podem ser vistos com no máximo {MaxAdvanceDays} " +
                "dias de antecedência.");
        return day;
    }

    private static DateTime ParseBookingStart(
        CreateReservationRequest request, DateTime nowUtc)
    {
        if (request.StartsAtUtc is null)
            throw new ValidationException(
                "Informe o início do agendamento.");
        var startsAtUtc = AsUtc(request.StartsAtUtc.Value);
        if (startsAtUtc <= nowUtc)
            throw new ValidationException(
                "O início do agendamento deve ser no futuro.");
        if (startsAtUtc > nowUtc.AddDays(MaxAdvanceDays))
            throw new ValidationException(
                $"Agendamentos podem ser pedidos com no máximo " +
                $"{MaxAdvanceDays} dias de antecedência.");
        return startsAtUtc;
    }

    // ----- posse / leitura -----

    private async Task<ParkingLot> GetOwnedLotAsync(Guid ownerId, Guid placeId,
        CancellationToken cancellationToken)
    {
        var lot = await parkingLots.GetByIdAsync(placeId, cancellationToken);
        // 404 também quando é de outro dono: não confirma a existência.
        if (lot is null || !lot.IsActive || lot.OwnerId != ownerId)
            throw new NotFoundException("Local não encontrado.");
        return lot;
    }

    private async Task<ParkingLot> GetOwnedStudioAsync(Guid ownerId, Guid placeId,
        CancellationToken cancellationToken)
    {
        var lot = await GetOwnedLotAsync(ownerId, placeId, cancellationToken);
        if (lot.Type != PlaceType.BeautyStudio)
            throw new ValidationException(
                "Agenda com profissionais só existe em estúdio de beleza.");
        return lot;
    }

    private async Task<ParkingLot> GetPublicStudioAsync(Guid placeId,
        CancellationToken cancellationToken)
    {
        var lot = await parkingLots.GetActiveByIdAsync(
            placeId, cancellationToken);
        if (lot is null || lot.Type != PlaceType.BeautyStudio)
            throw new NotFoundException("Agenda não encontrada.");
        return lot;
    }

    private async Task<StudioProfessional> GetProfessionalOfLotAsync(
        Guid placeId, Guid professionalId, CancellationToken cancellationToken)
    {
        var professional = await studio.GetProfessionalAsync(
            professionalId, cancellationToken);
        if (professional is null || professional.ParkingLotId != placeId)
            throw new NotFoundException("Profissional não encontrado.");
        return professional;
    }

    private async Task PushReservationChangedAsync(Reservation reservation,
        Guid ownerId, CancellationToken cancellationToken)
    {
        var payload = new ReservationChangedPayload(
            reservation.Id, reservation.ParkingLotId, reservation.Status);
        await realtime.NotifyReservationChangedAsync(
            reservation.UserId, payload, cancellationToken);
        if (ownerId != reservation.UserId)
            await realtime.NotifyReservationChangedAsync(
                ownerId, payload, cancellationToken);
    }

    // ----- DTOs -----

    private static StudioProfessionalResponse ToResponse(
        StudioProfessional professional) => new(
        professional.Id, professional.Name, professional.PhotoUrl,
        professional.IsActive, professional.SortOrder,
        professional.Services.Select(s => s.MenuItemId).ToList(),
        professional.WorkingHours
            .OrderBy(h => (int)h.DayOfWeek)
            .Select(h => new StudioWorkingHourDto(
                (int)h.DayOfWeek,
                h.OpensAt?.ToString("HH:mm", CultureInfo.InvariantCulture),
                h.ClosesAt?.ToString("HH:mm", CultureInfo.InvariantCulture),
                h.IsClosed, h.Is24Hours))
            .ToList());

    private static StudioBlockResponse ToResponse(StudioTimeBlock block) =>
        ToResponse(block, block.Professional?.Name);

    private static StudioBlockResponse ToResponse(StudioTimeBlock block,
        string? professionalName) => new(
        block.Id, block.ProfessionalId, professionalName,
        AsUtc(block.StartsAtUtc), AsUtc(block.EndsAtUtc), block.Reason);

    private static DateTime LocalToUtc(DateTime local) =>
        TimeZoneInfo.ConvertTimeToUtc(
            DateTime.SpecifyKind(local, DateTimeKind.Unspecified),
            SaoPauloTimeZone);

    private static DateTime UtcToLocal(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.SpecifyKind(utc, DateTimeKind.Utc), SaoPauloTimeZone);

    private static DateTime AsUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };

    private DateTime NowUtc() => timeProvider.GetUtcNow().UtcDateTime;
}
