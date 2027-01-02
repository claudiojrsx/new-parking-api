using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Parking.Application.Common;
using Parking.Application.Dtos;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;

namespace Parking.Application.Services;

public class ParkingLotService(IParkingLotRepository parkingLots, IReviewRepository reviews,
    IMenuRepository menus, IPlaceCameraRepository cameras, ICouponRepository coupons,
    IPlaceEventRepository placeEvents, IReservationRepository reservations,
    IPhotoStorage photoStorage, IUserRepository users, AdminOptions adminOptions,
    NotificationService notificationService,
    TimeProvider timeProvider,
    ILogger<ParkingLotService> logger)
{
    /// <summary>Fuso do "aberto agora": horário de Brasília, não o da máquina que hospeda a API.</summary>
    private static readonly TimeZoneInfo SaoPauloTimeZone =
        TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    /// <summary>Agora no fuso de America/Sao_Paulo, a partir do relógio injetado.</summary>
    private DateTime NowInSaoPaulo() =>
        TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), SaoPauloTimeZone).DateTime;

    /// <summary>
    /// Cria um local do tipo pedido (omitido = estacionamento). Valida tudo
    /// antes de gravar: tipo/movimento/faixa/descrição/etiquetas e a
    /// compatibilidade das comodidades com o tipo retornam 400 em
    /// português. Estacionamento exige tabela de preços e usa vagas
    /// (faixa/movimento são normalizados); os demais tipos (quiosque, bar,
    /// pizzaria, café, estúdio de beleza, sorveteria, padaria, perfumaria, churrascaria) dispensam tabela e
    /// vagas — omitidas ou enviadas, os registros internos nascem zerados
    /// para as relações 1-para-1 continuarem íntegras.
    ///
    /// Trava de acesso de dono: só cria local quem tem o acesso aprovado
    /// pela administração (ou é administrador) — visitante, pending e
    /// rejected recebem 403 com a orientação do caso. Editar/gerenciar
    /// locais existentes não passa por esta trava.
    /// </summary>
    public async Task<ParkingLotResponse> CreateAsync(Guid ownerId, UpsertParkingLotRequest request,
        CancellationToken cancellationToken = default)
    {
        await RequireCanCreatePlacesAsync(ownerId, cancellationToken);

        var type = ParsePlaceType(request.Type) ?? PlaceType.Parking;
        var postalCode = ParsePostalCode(request.PostalCode);
        var description = ParseDescription(request.Description);
        var priceLevel = ParsePriceLevel(request.PriceLevel);
        var liveStatus = ParseLiveStatus(request.LiveStatus);
        var tags = request.Tags is null ? null : ParseTags(request.Tags);
        var amenities = request.Amenities is null
            ? (Amenities?)null
            : ParseAmenitiesForType(request.Amenities, type);
        var (priceTableValues, totalSpots, availableSpots) = ParseParkingValues(request, type,
            currentTotalSpots: null);

        var parkingLot = ParkingLot.Create(ownerId, type, request.Name, request.Address,
            request.Neighborhood, request.Latitude, request.Longitude, request.Phone,
            request.WhatsApp, request.OpeningHours);

        // EF Core grava os registros a partir das navegações.
        parkingLot.AttachPriceTable(PriceTable.Create(parkingLot.Id,
            priceTableValues.FirstHour, priceTableValues.AdditionalHour,
            priceTableValues.DailyRate, priceTableValues.MonthlyRate));
        parkingLot.AttachAvailability(Availability.Create(parkingLot.Id,
            totalSpots, availableSpots));
        ApplyWeeklyHours(parkingLot, request.WeeklyHours);
        parkingLot.SetPostalCode(postalCode);
        if (amenities is { } parsedAmenities)
            parkingLot.SetAmenities(parsedAmenities);
        parkingLot.SetDescription(description);
        // Faixa/movimento: o domínio normaliza estacionamento para
        // null/"unknown" mesmo se o payload trouxer valores válidos.
        parkingLot.SetPriceLevel(priceLevel);
        parkingLot.SetLiveStatus(liveStatus ?? LiveStatus.Unknown,
            timeProvider.GetUtcNow().UtcDateTime);
        if (tags is not null)
            parkingLot.SetTags(tags);

        await parkingLots.AddAsync(parkingLot, cancellationToken);
        await parkingLots.SaveChangesAsync(cancellationToken);

        // Central de alertas: local novo nasce aguardando aprovação —
        // avisa a administração na hora (depois do commit; se o dono
        // for admin, ele não se autonotifica). O seed não passa por
        // aqui (grava direto no DbContext já aprovado), então não
        // gera spam de avisos admin.
        await notificationService.NotifyAdminsPlacePendingAsync(
            parkingLot, resubmitted: false, cancellationToken);

        return ToResponse(parkingLot, aggregate: null, menuItemCount: 0, cameras: [],
            couponCount: 0, eventCount: 0, pendingReservationsCount: 0);
    }

    public async Task<IReadOnlyList<ParkingLotResponse>> ListMineAsync(Guid ownerId,
        CancellationToken cancellationToken = default)
    {
        var lots = await parkingLots.ListByOwnerAsync(ownerId, cancellationToken);
        var aggregates = await reviews.AggregatesByLotsAsync(
            lots.Select(lot => lot.Id).ToList(), cancellationToken);
        var menuCounts = await menus.ItemCountsByLotsAsync(
            lots.Select(lot => lot.Id).ToList(), cancellationToken);
        var camerasByLot = await cameras.ListByLotsAsync(
            lots.Select(lot => lot.Id).ToList(), onlyPublic: false, cancellationToken);
        var couponCounts = await coupons.AvailableCountsByLotsAsync(
            lots.Select(lot => lot.Id).ToList(), NowUtc(), cancellationToken);
        // Total da agenda (ativos + pausados) para o atalho "Eventos (N)".
        var eventsByLot = await placeEvents.ListByLotsAsync(
            lots.Select(lot => lot.Id).ToList(), onlyActive: false, cancellationToken);
        // Pedidos de reserva pendentes (não expirados) para o badge
        // "Reservas (N)", numa consulta agrupada só.
        var pendingReservations = await reservations.PendingCountsByLotsAsync(
            lots.Select(lot => lot.Id).ToList(), NowUtc(), cancellationToken);
        return lots
            .Select(lot => ToResponse(lot, aggregates.GetValueOrDefault(lot.Id),
                menuCounts.GetValueOrDefault(lot.Id),
                camerasByLot.GetValueOrDefault(lot.Id) ?? [],
                couponCounts.GetValueOrDefault(lot.Id),
                eventsByLot.GetValueOrDefault(lot.Id)?.Count ?? 0,
                pendingReservations.GetValueOrDefault(lot.Id)))
            .ToList();
    }

    public async Task<ParkingLotResponse> GetMineAsync(Guid ownerId, Guid id,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedOrThrowAsync(ownerId, id, cancellationToken);
        return await OwnerResponseAsync(lot, cancellationToken);
    }

    /// <summary>
    /// Edita um local do dono. O tipo é imutável: enviar outro tipo retorna
    /// 400 (omitido ou igual é ok). Campos novos omitidos/null preservam o
    /// salvo; description "" limpa, tags [] limpa, priceLevel 0 limpa e
    /// liveStatus "unknown" limpa o movimento e o carimbo. Exceção:
    /// postalCode é campo escalar do formulário completo — omitido/null/
    /// vazio limpa o CEP salvo. Mudar o movimento pela edição também
    /// atualiza o carimbo (quando muda).
    /// </summary>
    public async Task<ParkingLotResponse> UpdateAsync(Guid ownerId, Guid id, UpsertParkingLotRequest request,
        CancellationToken cancellationToken = default)
    {
        var parkingLot = await GetOwnedOrThrowAsync(ownerId, id, cancellationToken);
        return await UpdateLotAsync(parkingLot, request, cancellationToken);
    }

    /// <summary>
    /// Núcleo da edição, compartilhado pelo dono (PUT /parking-lots/{id},
    /// só o próprio local) e pela administração (PUT
    /// /admin-api/places/{id}, qualquer local — quem garante o admin é o
    /// AdminService antes de chamar). Mesmas validações e regras nos
    /// dois caminhos: tipo imutável, comodidades por tipo, horários,
    /// preço/vagas desconhecidos preservados como vieram. Não mexe em
    /// dono nem em status de aprovação e não gera aviso de local novo.
    /// O local precisa vir rastreado com PriceTable/Availability/
    /// WeeklyHours/Photos carregados (GetByIdAsync/GetForAdminAsync).
    /// </summary>
    internal async Task<ParkingLotResponse> UpdateLotAsync(ParkingLot parkingLot,
        UpsertParkingLotRequest request, CancellationToken cancellationToken = default)
    {
        // Tudo é validado antes de tocar no registro rastreado.
        var requestedType = ParsePlaceType(request.Type);
        if (requestedType is { } type && type != parkingLot.Type)
            throw new ValidationException(
                $"O tipo do local não pode ser alterado: este local é " +
                $"{PlaceTypeLabel(parkingLot.Type)} (type \"{PlaceTypeCode(parkingLot.Type)}\") e a " +
                $"edição enviou \"{PlaceTypeCode(type)}\". Para mudar de tipo, exclua o local " +
                "e cadastre um novo.");
        var postalCode = ParsePostalCode(request.PostalCode);
        var description = request.Description is null
            ? null
            : ParseDescription(request.Description);
        var priceLevel = ParsePriceLevel(request.PriceLevel);
        var liveStatus = ParseLiveStatus(request.LiveStatus);
        var tags = request.Tags is null ? null : ParseTags(request.Tags);
        var amenities = request.Amenities is null
            ? (Amenities?)null
            : ParseAmenitiesForType(request.Amenities, parkingLot.Type);
        var (priceTableValues, totalSpots, availableSpots) = ParseParkingValues(request,
            parkingLot.Type, parkingLot.Availability!.TotalSpots);
        // Para a central de alertas: transição de movimento/vagas na
        // edição conta igual ao PATCH dedicado (ver fim do método).
        var previousLiveStatus = parkingLot.LiveStatus;
        var previousAvailableSpots = parkingLot.Availability.AvailableSpots;

        parkingLot.Update(request.Name, request.Address, request.Neighborhood,
            request.Latitude, request.Longitude, request.Phone, request.WhatsApp,
            // Texto livre legado: omitir/null na edição preserva o atual
            // (o front novo não edita mais esse campo).
            request.OpeningHours ?? parkingLot.OpeningHours);

        ApplyWeeklyHours(parkingLot, request.WeeklyHours);

        // CEP: campo escalar do formulário completo — aplica sempre o
        // que veio; omitido/null/vazio já virou null no parse e limpa.
        parkingLot.SetPostalCode(postalCode);

        // Comodidades: omitir/null preserva o conjunto atual; lista
        // (mesmo vazia) substitui — vazia limpa todas.
        if (amenities is { } parsedAmenities)
            parkingLot.SetAmenities(parsedAmenities);

        // Descrição/etiquetas: omitir/null preserva; "" e [] limpam
        // (ParseDescription devolve null para "" e o SetDescription limpa).
        if (request.Description is not null)
            parkingLot.SetDescription(description);
        if (tags is not null)
            parkingLot.SetTags(tags);

        // Faixa de preço: omitir/null preserva; 0 já virou null no parse e
        // limpa. Estacionamento normaliza para null no domínio.
        if (request.PriceLevel is not null)
            parkingLot.SetPriceLevel(priceLevel);

        // Movimento: omitir/null preserva; valor novo carimba quando muda,
        // "unknown" limpa movimento e carimbo (domínio).
        if (liveStatus is { } parsedLiveStatus)
            parkingLot.SetLiveStatus(parsedLiveStatus, timeProvider.GetUtcNow().UtcDateTime);

        parkingLot.PriceTable!.Update(priceTableValues.FirstHour, priceTableValues.AdditionalHour,
            priceTableValues.DailyRate, priceTableValues.MonthlyRate);

        parkingLot.Availability!.UpdateTotalSpots(totalSpots);
        // Vagas livres: para estacionamento, omitir preserva (o parse já
        // devolveu o total quando a edição não informou nada na criação;
        // aqui só aplica se veio no payload). Para os demais tipos o parse
        // zerou total e livres — aplicar os dois normaliza o registro.
        if (parkingLot.Type != PlaceType.Parking || request.AvailableSpots is not null)
            parkingLot.Availability.UpdateAvailableSpots(availableSpots);

        await parkingLots.SaveChangesAsync(cancellationToken);
        // Central de alertas: ficou tranquilo agora / voltou a ter vaga
        // pela edição — avisa quem favoritou (anti-spam de 6h lá dentro).
        if (previousLiveStatus != LiveStatus.Quiet
            && parkingLot.LiveStatus == LiveStatus.Quiet)
            await notificationService.NotifyPlaceQuietAsync(
                parkingLot, cancellationToken);
        if (parkingLot.Type == PlaceType.Parking
            && previousAvailableSpots == 0
            && parkingLot.Availability.AvailableSpots > 0)
            await notificationService.NotifySpotsAvailableAsync(
                parkingLot, parkingLot.Availability.AvailableSpots,
                cancellationToken);
        return await OwnerResponseAsync(parkingLot, cancellationToken);
    }

    /// <summary>Exclusão lógica (IsActive = false).</summary>
    public async Task DeleteAsync(Guid ownerId, Guid id, CancellationToken cancellationToken = default)
    {
        var parkingLot = await GetOwnedOrThrowAsync(ownerId, id, cancellationToken);
        parkingLot.Deactivate();
        await parkingLots.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Dono reenvia o local recusado para análise da administração
    /// (POST /parking-lots/{id}/submit-review): volta a "pending" e some
    /// o motivo. Só recusado pode reenviar (senão 400); outro dono, 404.
    /// </summary>
    public async Task<ParkingLotResponse> SubmitForReviewAsync(Guid ownerId, Guid id,
        CancellationToken cancellationToken = default)
    {
        var parkingLot = await GetOwnedOrThrowAsync(ownerId, id, cancellationToken);
        parkingLot.SubmitForReview(timeProvider.GetUtcNow().UtcDateTime);
        await parkingLots.SaveChangesAsync(cancellationToken);
        // Central de alertas: reenvio volta para a fila — avisa a
        // administração de novo (carimbo novo, aviso novo), depois
        // do commit.
        await notificationService.NotifyAdminsPlacePendingAsync(
            parkingLot, resubmitted: true, cancellationToken);
        return await OwnerResponseAsync(parkingLot, cancellationToken);
    }

    /// <summary>
    /// Dono atual transfere o próprio local para outra conta dona
    /// existente, pelo e-mail (POST /parking-lots/{id}/transfer).
    /// Local de outro dono é 404, como no resto do CRUD.
    /// </summary>
    public async Task<TransferPlaceResponse> TransferMineAsync(Guid ownerId,
        Guid id, TransferPlaceRequest request,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedOrThrowAsync(ownerId, id, cancellationToken);
        var actor = await users.GetByIdAsync(ownerId, cancellationToken)
            ?? throw new NotFoundException("Local não encontrado.");
        return await TransferLotAsync(actor, lot, request,
            byAdmin: false, cancellationToken);
    }

    /// <summary>
    /// Núcleo da transferência (dono atual ou administração, que
    /// chama pelo AdminService depois de conferir o admin): valida
    /// confirmação de e-mail, conta de destino existente, não
    /// bloqueada e com acesso de dono aprovado (administração pode
    /// receber sempre); troca só o dono — status de aprovação e
    /// todos os dados do local ficam como estão. Auditoria no log
    /// e aviso ao novo dono depois do commit.
    /// </summary>
    public async Task<TransferPlaceResponse> TransferLotAsync(User actor,
        ParkingLot lot, TransferPlaceRequest request, bool byAdmin,
        CancellationToken cancellationToken = default)
    {
        var email = request.Email?.Trim();
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@'))
            throw new ValidationException(
                "Informe o e-mail da conta que vai receber o local.");
        if (!string.Equals(email, request.ConfirmEmail?.Trim(),
                StringComparison.OrdinalIgnoreCase))
            throw new ValidationException(
                "A confirmação não bate com o e-mail informado. " +
                "Confira e digite o mesmo e-mail nos dois campos.");
        var previousOwner = await users.GetByIdAsync(lot.OwnerId,
            cancellationToken);
        var newOwner = await users.GetByEmailAsync(email, cancellationToken)
            ?? throw new ValidationException(
                "Não encontramos uma conta com esse e-mail na Maré. " +
                "A pessoa precisa ter conta antes de receber o local.");
        if (newOwner.Id == lot.OwnerId)
            throw new ValidationException(
                "Este local já pertence a essa conta.");
        if (newOwner.IsBlocked)
            throw new ValidationException(
                "Essa conta está bloqueada e não pode receber locais.");
        if (newOwner.OwnerAccessStatus != OwnerAccessStatus.Approved
            && !adminOptions.IsAdmin(newOwner.Email))
            throw new ValidationException(
                "Essa conta ainda não tem acesso de dono aprovado na " +
                "Maré. Peça para ela solicitar o acesso e aguardar a " +
                "aprovação antes da transferência.");
        var approvalStatus = lot.ApprovalStatus;
        lot.TransferTo(newOwner.Id, timeProvider.GetUtcNow().UtcDateTime);
        await parkingLots.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "Local transferido: {ActorKind} {ActorId} ({ActorEmail}) " +
            "transferiu o local {PlaceId} ({PlaceName}) do dono " +
            "{PreviousOwnerId} ({PreviousOwnerEmail}) para {NewOwnerId} " +
            "({NewOwnerEmail}) em {ChangedAtUtc:O}; status de " +
            "aprovação ({ApprovalStatus}) inalterado.",
            byAdmin ? "admin" : "dono", actor.Id, actor.Email,
            lot.Id, lot.Name, previousOwner?.Id, previousOwner?.Email,
            newOwner.Id, newOwner.Email,
            timeProvider.GetUtcNow().UtcDateTime, approvalStatus);
        await notificationService.NotifyPlaceTransferredAsync(
            lot, newOwner, previousOwner?.Name ?? actor.Name,
            cancellationToken);
        return new TransferPlaceResponse(
            lot.Id, lot.Name, PlaceTypeCode(lot.Type),
            ApprovalStatusCode(lot.ApprovalStatus),
            previousOwner?.Id ?? Guid.Empty,
            previousOwner?.Name ?? string.Empty,
            previousOwner?.Email ?? string.Empty,
            newOwner.Id, newOwner.Name, newOwner.Email,
            $"“{lot.Name}” foi transferido para {newOwner.Name} " +
            $"({newOwner.Email}).");
    }

    /// <summary>Código da API do status de aprovação.</summary>
    internal static string ApprovalStatusCode(PlaceApprovalStatus status) => status switch
    {
        PlaceApprovalStatus.Approved => "approved",
        PlaceApprovalStatus.Rejected => "rejected",
        PlaceApprovalStatus.Suspended => "suspended",
        _ => "pending",
    };

    /// <summary>
    /// Atualiza as vagas livres (só estacionamento). Os demais tipos não têm
    /// vagas: retorna 400 apontando o movimento ao vivo. Outro dono: 404.
    /// </summary>
    public async Task<AvailabilityResponse> UpdateAvailabilityAsync(Guid ownerId, Guid id,
        UpdateAvailabilityRequest request, CancellationToken cancellationToken = default)
    {
        var parkingLot = await GetOwnedOrThrowAsync(ownerId, id, cancellationToken);
        if (parkingLot.Type != PlaceType.Parking)
            throw new ValidationException(
                $"Vagas só se aplicam a estacionamentos. Este local é " +
                $"{PlaceTypeLabel(parkingLot.Type)}: informe o movimento ao vivo em " +
                "PATCH /parking-lots/{id}/live-status (liveStatus).");
        var previousAvailableSpots = parkingLot.Availability!.AvailableSpots;
        parkingLot.Availability.UpdateAvailableSpots(request.AvailableSpots);
        await parkingLots.SaveChangesAsync(cancellationToken);
        // Central de alertas: estava lotado e voltou a ter vaga.
        if (previousAvailableSpots == 0 && request.AvailableSpots > 0)
            await notificationService.NotifySpotsAvailableAsync(
                parkingLot, request.AvailableSpots, cancellationToken);

        var availability = parkingLot.Availability;
        return new AvailabilityResponse(availability.TotalSpots, availability.AvailableSpots, availability.UpdatedAt);
    }

    /// <summary>
    /// Informa o movimento ao vivo de um local que não é estacionamento (o botão rápido do
    /// dono): carimba liveStatusUpdatedAt em UTC quando o valor muda;
    /// "unknown" limpa movimento e carimbo. Estacionamento retorna 400
    /// (ele usa vagas); outro dono, 404. Devolve o local atualizado no
    /// mesmo DTO da área do dono.
    /// </summary>
    public async Task<ParkingLotResponse> UpdateLiveStatusAsync(Guid ownerId, Guid id,
        UpdateLiveStatusRequest request, CancellationToken cancellationToken = default)
    {
        var parkingLot = await GetOwnedOrThrowAsync(ownerId, id, cancellationToken);
        if (parkingLot.Type == PlaceType.Parking)
            throw new ValidationException(
                "Movimento ao vivo (liveStatus) só se aplica a quiosques de praia, bares, " +
                "pizzarias, cafés, estúdios de beleza, sorveterias, padarias, perfumarias e churrascarias. " +
                "Estacionamento informa as vagas livres em PATCH /parking-lots/{id}/availability.");
        var liveStatus = ParseLiveStatus(request.LiveStatus)
            ?? throw new ValidationException(
                "Informe o movimento (liveStatus): \"quiet\", \"moderate\", \"busy\" ou " +
                "\"unknown\" para limpar.");
        var previousLiveStatus = parkingLot.LiveStatus;
        parkingLot.SetLiveStatus(liveStatus, timeProvider.GetUtcNow().UtcDateTime);
        await parkingLots.SaveChangesAsync(cancellationToken);
        // Central de alertas: só a transição PARA tranquilo avisa (ficar
        // tranquilo de novo sem sair do quiet não é novidade).
        if (previousLiveStatus != LiveStatus.Quiet
            && parkingLot.LiveStatus == LiveStatus.Quiet)
            await notificationService.NotifyPlaceQuietAsync(
                parkingLot, cancellationToken);
        return await OwnerResponseAsync(parkingLot, cancellationToken);
    }


    // ----- Galeria de fotos (upload do dono) -----

    /// <summary>Tamanho máximo de cada foto: 5 MB.</summary>
    public const long MaxPhotoBytes = PhotoValidation.MaxPhotoBytes;

    /// <summary>Máximo de fotos por estacionamento (a primeira é a capa).</summary>
    public const int MaxPhotosPerLot = 8;

    /// <summary>Um arquivo de foto recebido no upload (multipart).</summary>
    public record PhotoUpload(Stream Content, string? FileName, string? ContentType, long Length);

    /// <summary>
    /// Adiciona fotos ao fim da galeria (uma ou várias de uma vez). Cada
    /// arquivo precisa ser JPEG, PNG ou WebP de até 5 MB — conferidos por
    /// extensão, content-type e assinatura (magic bytes), para um .txt
    /// renomeado não passar. Tudo é validado antes de gravar qualquer
    /// arquivo: ou entram todas, ou nenhuma. A galeria comporta no máximo
    /// <see cref="MaxPhotosPerLot"/> fotos; a primeira é a capa
    /// (PhotoUrl sincronizado).
    /// </summary>
    public async Task<ParkingLotResponse> UploadPhotosAsync(Guid ownerId, Guid id,
        IReadOnlyList<PhotoUpload> files, CancellationToken cancellationToken = default)
    {
        var parkingLot = await GetOwnedOrThrowAsync(ownerId, id, cancellationToken);
        return await UploadPhotosForLotAsync(parkingLot, files, cancellationToken);
    }

    /// <summary>Núcleo do upload de fotos (dono e administração — ver <see cref="UpdateLotAsync"/>).</summary>
    internal async Task<ParkingLotResponse> UploadPhotosForLotAsync(ParkingLot parkingLot,
        IReadOnlyList<PhotoUpload> files, CancellationToken cancellationToken = default)
    {

        if (files.Count == 0)
            throw new ValidationException("Selecione ao menos uma foto para enviar (campo \"files\").");

        var currentCount = EffectivePhotoCount(parkingLot);
        if (currentCount + files.Count > MaxPhotosPerLot)
            throw new ValidationException(
                $"A galeria comporta no máximo {MaxPhotosPerLot} fotos. " +
                $"Este local já tem {currentCount} e você tentou adicionar {files.Count}.");

        // Valida e bufferiza tudo antes de tocar no disco/banco.
        var validated = new List<(MemoryStream Content, string Extension)>();
        try
        {
            foreach (var file in files)
                validated.Add(await ValidatePhotoAsync(file, cancellationToken));

            IncorporateLegacyCover(parkingLot);

            var savedUrls = new List<string>();
            try
            {
                var nextOrder = parkingLot.Photos.Count;
                var newPhotos = new List<ParkingLotPhoto>();
                foreach (var (content, extension) in validated)
                {
                    var url = await photoStorage.SaveAsync(parkingLot.Id, content,
                        extension, cancellationToken);
                    savedUrls.Add(url);
                    newPhotos.Add(ParkingLotPhoto.Create(parkingLot.Id, url,
                        nextOrder++, timeProvider.GetUtcNow().UtcDateTime));
                }

                foreach (var photo in newPhotos)
                    parkingLot.Photos.Add(photo);
                parkingLots.AddPhotos(newPhotos);
                parkingLot.SyncCoverFromGallery();
                await parkingLots.SaveChangesAsync(cancellationToken);
            }
            catch
            {
                // Banco não gravou: não deixa arquivo órfão no storage.
                foreach (var url in savedUrls)
                    await photoStorage.DeleteAsync(url, cancellationToken);
                throw;
            }
        }
        finally
        {
            foreach (var (content, _) in validated)
                await content.DisposeAsync();
        }

        return await OwnerResponseAsync(parkingLot, cancellationToken);
    }

    /// <summary>
    /// Remove uma foto da galeria: apaga o registro e o arquivo, renumera a
    /// ordem e sincroniza a capa (se era a capa, a próxima assume). Foto que
    /// não existe ou é de outro estacionamento: 404.
    /// </summary>
    public async Task<ParkingLotResponse> DeletePhotoAsync(Guid ownerId, Guid id, Guid photoId,
        CancellationToken cancellationToken = default)
    {
        var parkingLot = await GetOwnedOrThrowAsync(ownerId, id, cancellationToken);
        return await DeletePhotoForLotAsync(parkingLot, photoId, cancellationToken);
    }

    /// <summary>Núcleo da remoção de foto (dono e administração).</summary>
    internal async Task<ParkingLotResponse> DeletePhotoForLotAsync(ParkingLot parkingLot,
        Guid photoId, CancellationToken cancellationToken = default)
    {

        var photo = parkingLot.Photos.FirstOrDefault(p => p.Id == photoId)
            ?? throw new NotFoundException("Foto não encontrada.");

        parkingLot.Photos.Remove(photo);
        parkingLots.RemovePhoto(photo);
        RenumberPhotos(parkingLot);
        parkingLot.SyncCoverFromGallery();
        await parkingLots.SaveChangesAsync(cancellationToken);
        await photoStorage.DeleteAsync(photo.Url, cancellationToken);

        return await OwnerResponseAsync(parkingLot, cancellationToken);
    }

    /// <summary>
    /// Reordena a galeria: a lista precisa trazer os ids de TODAS as fotos
    /// do estacionamento, sem repetir — a primeira vira a capa. É assim que
    /// o front "define a capa" (move a foto para a frente) e arrasta/seta
    /// as demais.
    /// </summary>
    public async Task<ParkingLotResponse> ReorderPhotosAsync(Guid ownerId, Guid id,
        IReadOnlyList<Guid> photoIds, CancellationToken cancellationToken = default)
    {
        var parkingLot = await GetOwnedOrThrowAsync(ownerId, id, cancellationToken);
        return await ReorderPhotosForLotAsync(parkingLot, photoIds, cancellationToken);
    }

    /// <summary>Núcleo da reordenação da galeria (dono e administração).</summary>
    internal async Task<ParkingLotResponse> ReorderPhotosForLotAsync(ParkingLot parkingLot,
        IReadOnlyList<Guid> photoIds, CancellationToken cancellationToken = default)
    {
        IncorporateLegacyCover(parkingLot);

        var byId = parkingLot.Photos.ToDictionary(p => p.Id);
        if (photoIds.Count != byId.Count
            || photoIds.Distinct().Count() != photoIds.Count
            || photoIds.Any(photoId => !byId.ContainsKey(photoId)))
        {
            throw new ValidationException(
                "A nova ordem deve trazer os ids de todas as fotos do local, " +
                "sem repetir e sem foto de outro local.");
        }

        for (var index = 0; index < photoIds.Count; index++)
            byId[photoIds[index]].SetSortOrder(index);
        parkingLot.SyncCoverFromGallery();
        await parkingLots.SaveChangesAsync(cancellationToken);

        return await OwnerResponseAsync(parkingLot, cancellationToken);
    }

    /// <summary>
    /// Atalho legado (POST /parking-lots/{id}/photo): envia ou substitui a
    /// foto de capa, mantendo o restante da galeria. Sem galeria, a foto
    /// enviada vira a primeira (e única) foto.
    /// </summary>
    public async Task<ParkingLotResponse> UploadPhotoAsync(Guid ownerId, Guid id,
        Stream content, string? fileName, string? contentType, long length,
        CancellationToken cancellationToken = default)
    {
        var parkingLot = await GetOwnedOrThrowAsync(ownerId, id, cancellationToken);
        return await UploadPhotoForLotAsync(parkingLot, content, fileName,
            contentType, length, cancellationToken);
    }

    /// <summary>Núcleo do atalho legado de capa (dono e administração).</summary>
    internal async Task<ParkingLotResponse> UploadPhotoForLotAsync(ParkingLot parkingLot,
        Stream content, string? fileName, string? contentType, long length,
        CancellationToken cancellationToken = default)
    {

        var (buffered, extension) = await ValidatePhotoAsync(
            new PhotoUpload(content, fileName, contentType, length), cancellationToken);
        await using var _ = buffered;

        IncorporateLegacyCover(parkingLot);
        var cover = parkingLot.Photos.OrderBy(p => p.SortOrder).FirstOrDefault();
        var previousCoverUrl = cover?.Url;

        var photoUrl = await photoStorage.SaveAsync(parkingLot.Id, buffered,
            extension, cancellationToken);
        try
        {
            if (cover is null)
            {
                var photo = ParkingLotPhoto.Create(parkingLot.Id, photoUrl, 0,
                    timeProvider.GetUtcNow().UtcDateTime);
                parkingLot.Photos.Add(photo);
                parkingLots.AddPhotos([photo]);
            }
            else
            {
                cover.ReplaceUrl(photoUrl);
            }
            parkingLot.SyncCoverFromGallery();
            await parkingLots.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await photoStorage.DeleteAsync(photoUrl, cancellationToken);
            throw;
        }

        if (!string.Equals(previousCoverUrl, photoUrl, StringComparison.Ordinal))
            await photoStorage.DeleteAsync(previousCoverUrl, cancellationToken);

        return await OwnerResponseAsync(parkingLot, cancellationToken);
    }

    /// <summary>
    /// Atalho legado (DELETE /parking-lots/{id}/photo): remove a foto de
    /// capa; a próxima da galeria assume como capa. Sem fotos, é no-op.
    /// </summary>
    public async Task<ParkingLotResponse> RemovePhotoAsync(Guid ownerId, Guid id,
        CancellationToken cancellationToken = default)
    {
        var parkingLot = await GetOwnedOrThrowAsync(ownerId, id, cancellationToken);
        return await RemovePhotoForLotAsync(parkingLot, cancellationToken);
    }

    /// <summary>Núcleo da remoção da capa legada (dono e administração).</summary>
    internal async Task<ParkingLotResponse> RemovePhotoForLotAsync(ParkingLot parkingLot,
        CancellationToken cancellationToken = default)
    {
        IncorporateLegacyCover(parkingLot);

        var cover = parkingLot.Photos.OrderBy(p => p.SortOrder).FirstOrDefault();
        if (cover is null)
        {
            parkingLot.ClearPhoto();
            await parkingLots.SaveChangesAsync(cancellationToken);
            return await OwnerResponseAsync(parkingLot, cancellationToken);
        }

        parkingLot.Photos.Remove(cover);
        parkingLots.RemovePhoto(cover);
        RenumberPhotos(parkingLot);
        parkingLot.SyncCoverFromGallery();
        await parkingLots.SaveChangesAsync(cancellationToken);
        await photoStorage.DeleteAsync(cover.Url, cancellationToken);

        return await OwnerResponseAsync(parkingLot, cancellationToken);
    }

    /// <summary>
    /// Quantas fotos o lote tem para efeito do teto: a galeria, ou 1 se só
    /// existir a capa legada (PhotoUrl sem registro na galeria).
    /// </summary>
    private static int EffectivePhotoCount(ParkingLot parkingLot) =>
        parkingLot.Photos.Count > 0
            ? parkingLot.Photos.Count
            : parkingLot.PhotoUrl is not null ? 1 : 0;

    /// <summary>
    /// Capa legada (PhotoUrl preenchido antes da galeria existir, sem
    /// registro em ParkingLotPhotos) entra como primeira foto, sem tocar
    /// no arquivo. A migration já faz isso para os dados existentes; aqui
    /// é a rede de segurança para qualquer caminho que ainda grave só o
    /// PhotoUrl. Não salva sozinho: quem chama salva em seguida.
    /// </summary>
    private void IncorporateLegacyCover(ParkingLot parkingLot)
    {
        if (parkingLot.Photos.Count > 0 || parkingLot.PhotoUrl is null)
            return;
        var photo = ParkingLotPhoto.Create(parkingLot.Id, parkingLot.PhotoUrl, 0,
            timeProvider.GetUtcNow().UtcDateTime);
        parkingLot.Photos.Add(photo);
        parkingLots.AddPhotos([photo]);
    }

    /// <summary>Fecha os buracos da ordem depois de uma remoção (0, 1, 2...).</summary>
    private static void RenumberPhotos(ParkingLot parkingLot)
    {
        var ordered = parkingLot.Photos.OrderBy(p => p.SortOrder).ToList();
        for (var index = 0; index < ordered.Count; index++)
            ordered[index].SetSortOrder(index);
    }

    /// <summary>
    /// Valida um arquivo de foto (tamanho, extensão, content-type e magic
    /// bytes) e devolve o conteúdo bufferizado + extensão canônica. A
    /// regra é única para galeria e foto de item do cardápio
    /// (<see cref="PhotoValidation"/>).
    /// </summary>
    private static Task<(MemoryStream Content, string Extension)> ValidatePhotoAsync(
        PhotoUpload file, CancellationToken cancellationToken) =>
        PhotoValidation.ValidateAsync(
            new PhotoValidation.PhotoUpload(file.Content, file.FileName,
                file.ContentType, file.Length),
            cancellationToken);

    // ----- Busca pública (motorista, sem login) -----

    /// <summary>
    /// Busca pública de locais ativos (todos os tipos).
    /// Texto e bairro casam sem diferenciar maiúsculas nem acentos; o texto
    /// casa nome, endereço, bairro, descrição e etiquetas. Com
    /// latitude+longitude, calcula a distância (haversine), ordena da menor
    /// para a maior e aplica o raio; sem coordenadas, ordena por nome e
    /// distanceKm vem null. <paramref name="type"/> filtra o tipo
    /// ("parking"/"beachKiosk"/"bar"/"pizzeria"/"cafe"/"beautyStudio"/
    /// "iceCreamShop"/"bakery"/"perfumery"/"steakhouse"; omitido, vazio ou "all" = todos) — ou uma lista de
    /// tipos separados por vírgula com lógica OU entre eles (ex.:
    /// "bar,pizzeria,cafe,iceCreamShop,bakery,steakhouse" é a aba "Comer e beber" do front);
    /// item inválido ou vazio na lista é 400, duplicados são deduplicados.
    /// onlyAvailable só devolve estacionamento com vagas (os demais ficam
    /// fora: não tem vagas).
    /// </summary>
    public async Task<IReadOnlyList<PublicParkingLotResponse>> SearchPublicAsync(
        string? search, string? neighborhood, double? latitude, double? longitude,
        double? radiusKm, bool onlyAvailable, bool onlyOpenNow = false,
        string? amenities = null, string? sort = null, double? minRating = null,
        string? type = null, bool onlyWithCoupon = false,
        bool onlyHappeningToday = false, string? city = null,
        int? limit = null,
        CancellationToken cancellationToken = default)
    {
        var typeFilter = ParseTypeFilter(type);
        var requiredAmenities = ParseAmenitiesFilter(amenities);
        var sortMode = ParseSort(sort);
        if (minRating is { } min && (!double.IsFinite(min) || min < 1 || min > 5))
            throw new ValidationException("minRating deve ser de 1 a 5 (ex.: 4 ou 4.5).");
        if (limit is { } lim && (lim < 1 || lim > 100))
            throw new ValidationException("limit deve ser de 1 a 100.");
        ValidateReferencePoint(latitude, longitude);
        if (radiusKm is { } radius)
        {
            if (latitude is null || longitude is null)
                throw new ValidationException("Informe latitude e longitude para filtrar por raio (radiusKm).");
            if (!double.IsFinite(radius) || radius <= 0 || radius > 100)
                throw new ValidationException("radiusKm deve ser maior que 0 e no máximo 100.");
        }

        var lots = await parkingLots.ListActiveAsync(onlyAvailable, cancellationToken);

        if (typeFilter is not null)
            // Um tipo ou lista (OU entre tipos): o local entra se o tipo
            // dele estiver entre os pedidos.
            lots = lots.Where(lot => typeFilter.Contains(lot.Type)).ToList();

        if (onlyAvailable)
            // Vaga é coisa de estacionamento: mesmo que outro tipo
            // tivesse registro de vagas diferente de zero, fica fora.
            lots = lots.Where(lot => lot.Type == PlaceType.Parking
                && lot.Availability is { AvailableSpots: > 0 }).ToList();

        if (requiredAmenities != Amenities.None)
            lots = lots.Where(lot =>
                (lot.Amenities & requiredAmenities) == requiredAmenities).ToList();

        if (onlyOpenNow)
        {
            // Sem horário cadastrado não entra: não dá para afirmar que está aberto.
            var now = NowInSaoPaulo();
            lots = lots.Where(lot =>
                OpeningHoursCalculator.Evaluate(lot.WeeklyHours.ToList(), now).IsOpenNow == true)
                .ToList();
        }

        var term = Normalize(search);
        if (term.Length > 0)
            lots = lots.Where(lot =>
                Normalize(lot.Name).Contains(term) ||
                Normalize(lot.Address).Contains(term) ||
                Normalize(lot.Neighborhood).Contains(term) ||
                Normalize(lot.Description).Contains(term) ||
                lot.Tags.Any(tag => Normalize(tag).Contains(term))).ToList();

        var neighborhoodTerm = Normalize(neighborhood);
        if (neighborhoodTerm.Length > 0)
            lots = lots.Where(lot => Normalize(lot.Neighborhood).Contains(neighborhoodTerm)).ToList();

        // Cidade derivada do endereço (não há coluna própria): casa pelo
        // slug de ?cidade= ou pelo nome, sem acentos.
        var cityTerm = CitySlug(city);
        if (cityTerm.Length > 0)
            lots = lots.Where(lot =>
                ParseCity(lot.Address) is { } parsed && CitySlug(parsed.Name) == cityTerm).ToList();

        // Média/contagem das avaliações visíveis de todos os lotes numa
        // consulta só (sem N+1), para os cards, o filtro e a ordenação.
        var aggregates = await reviews.AggregatesByLotsAsync(
            lots.Select(lot => lot.Id).ToList(), cancellationToken);
        var menuCounts = await menus.ItemCountsByLotsAsync(
            lots.Select(lot => lot.Id).ToList(), cancellationToken);
        // Só câmeras públicas (filtro no banco): a privada nem é carregada.
        var publicCamerasByLot = await cameras.ListByLotsAsync(
            lots.Select(lot => lot.Id).ToList(), onlyPublic: true, cancellationToken);
        // Cupons pegáveis agora (hasCoupon/couponCount e o filtro
        // onlyWithCoupon), numa consulta agrupada só.
        var couponCounts = await coupons.AvailableCountsByLotsAsync(
            lots.Select(lot => lot.Id).ToList(), NowUtc(), cancellationToken);
        if (onlyWithCoupon)
            lots = lots.Where(lot => couponCounts.GetValueOrDefault(lot.Id) > 0).ToList();

        // Agenda de eventos ativos (hasEvents/eventCount/todayEvent e o
        // filtro onlyHappeningToday), numa consulta só; o resumo por
        // local é calculado em memória (no máximo 30 eventos por local).
        var activeEventsByLot = await placeEvents.ListByLotsAsync(
            lots.Select(lot => lot.Id).ToList(), onlyActive: true, cancellationToken);
        var nowSp = NowInSaoPaulo();
        var eventSummaries = lots.ToDictionary(lot => lot.Id,
            lot => PlaceEventService.Summarize(
                activeEventsByLot.GetValueOrDefault(lot.Id) ?? [], nowSp));
        if (onlyHappeningToday)
            lots = lots.Where(lot =>
                eventSummaries[lot.Id].TodayEvent is not null).ToList();

        var results = lots.Select(lot => new
        {
            Lot = lot,
            Aggregate = aggregates.GetValueOrDefault(lot.Id),
            DistanceKm = latitude is { } lat && longitude is { } lng
                ? HaversineKm(lat, lng, lot.Latitude, lot.Longitude)
                : (double?)null
        });

        if (minRating is { } minimum)
            results = results.Where(r =>
                r.Aggregate?.AverageRating is { } average && average >= minimum);

        if (radiusKm is { } maxRadius)
            results = results.Where(r => r.DistanceKm is { } d && d <= maxRadius);

        // Sem sort: padrão de sempre (distância com coordenadas, nome sem).
        // Com sort de preço: estacionamento ordena pela primeira hora e
        // os demais tipos pela faixa (priceLevel, sem faixa por último nos
        // dois sentidos). Preço de estacionamento (R$/hora) e faixa dos
        // demais ($–$$$$) não são comparáveis entre si, então na
        // busca "todos" a ordenação agrupa por tipo — estacionamentos,
        // quiosques, bares, pizzarias, cafés, estúdios de beleza,
        // sorveterias, padarias, perfumarias e churrascarias — e ordena pelo preço
        // dentro de cada grupo;
        // empates caem para distância/nome. Busca só de
        // estacionamentos (type=parking ou só eles no resultado) fica
        // exatamente como antes desta etapa.
        var ordered = sortMode switch
        {
            SortMode.PriceAsc => results
                .OrderBy(r => PriceSortTypeRank(r.Lot.Type))
                .ThenBy(r => PriceSortKeyAsc(r.Lot))
                .ThenBy(r => r.DistanceKm ?? double.MaxValue)
                .ThenBy(r => r.Lot.Name, StringComparer.CurrentCultureIgnoreCase),
            SortMode.PriceDesc => results
                .OrderBy(r => PriceSortTypeRank(r.Lot.Type))
                .ThenByDescending(r => PriceSortKeyDesc(r.Lot))
                .ThenBy(r => r.DistanceKm ?? double.MaxValue)
                .ThenBy(r => r.Lot.Name, StringComparer.CurrentCultureIgnoreCase),
            SortMode.Name => results
                .OrderBy(r => r.Lot.Name, StringComparer.CurrentCultureIgnoreCase),
            // Melhor avaliados: média maior primeiro, sem avaliação por
            // último; empate cai para mais avaliações, distância e nome.
            SortMode.Rating => results
                .OrderByDescending(r => r.Aggregate?.AverageRating ?? -1)
                .ThenByDescending(r => r.Aggregate?.ReviewCount ?? 0)
                .ThenBy(r => r.DistanceKm ?? double.MaxValue)
                .ThenBy(r => r.Lot.Name, StringComparer.CurrentCultureIgnoreCase),
            SortMode.Distance => results
                .OrderBy(r => r.DistanceKm ?? double.MaxValue)
                .ThenBy(r => r.Lot.Name, StringComparer.CurrentCultureIgnoreCase),
            _ => latitude is not null
                ? results.OrderBy(r => r.DistanceKm)
                    .ThenBy(r => r.Lot.Name, StringComparer.CurrentCultureIgnoreCase)
                : results.OrderBy(r => r.Lot.Name, StringComparer.CurrentCultureIgnoreCase),
        };

        // limit (vitrine inicial da home): corta DEPOIS de ordenar —
        // com coordenadas, são os mais próximos da referência.
        var limited = limit is { } take ? ordered.Take(take) : ordered;
        return limited.Select(r => ToPublicResponse(r.Lot, r.DistanceKm, r.Aggregate,
            menuCounts.GetValueOrDefault(r.Lot.Id),
            publicCamerasByLot.GetValueOrDefault(r.Lot.Id) ?? [],
            couponCounts.GetValueOrDefault(r.Lot.Id),
            eventSummaries[r.Lot.Id])).ToList();
    }


    /// <summary>
    /// Cidades com locais ativos e aprovados, para o seletor principal
    /// da busca: nome/UF derivados do endereço, contagem e centro pela
    /// mediana das coordenadas (robusto a pino fora do lugar). Ordenado
    /// por contagem (maior primeiro) e nome.
    /// </summary>
    public async Task<IReadOnlyList<PublicCityResponse>> ListPublicCitiesAsync(
        CancellationToken cancellationToken = default)
    {
        var lots = await parkingLots.ListActiveAsync(false, cancellationToken);
        return lots
            .Select(lot => (Lot: lot, City: ParseCity(lot.Address)))
            .Where(x => x.City is not null)
            .GroupBy(x => (x.City!.Value.Name, x.City!.Value.State))
            .Select(group => new PublicCityResponse(
                group.Key.Name,
                group.Key.State,
                CitySlug(group.Key.Name),
                group.Count(),
                Median(group.Select(x => x.Lot.Latitude)),
                Median(group.Select(x => x.Lot.Longitude))))
            .OrderByDescending(city => city.PlaceCount)
            .ThenBy(city => city.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Faixa "Ao vivo na cidade": contagens agregadas reais do recorte
    /// (cidade pelo slug, ou raio de 10 km das coordenadas; sem recorte,
    /// todos os locais). Reusa as mesmas regras da busca pública:
    /// aberto agora pelo horário cadastrado, evento de hoje pelo resumo
    /// da agenda, cupom pegável pela contagem agrupada. Movimento só
    /// conta relato moderado/movimentado das últimas 6 horas.
    /// </summary>
    public async Task<PublicLiveSummaryResponse> GetPublicLiveSummaryAsync(
        string? city, double? latitude, double? longitude,
        CancellationToken cancellationToken = default)
    {
        ValidateReferencePoint(latitude, longitude);
        var lots = await parkingLots.ListActiveAsync(false, cancellationToken);

        string? cityName = null;
        var cityTerm = CitySlug(city);
        if (cityTerm.Length > 0)
        {
            lots = lots.Where(lot =>
                ParseCity(lot.Address) is { } parsed
                && CitySlug(parsed.Name) == cityTerm).ToList();
            cityName = lots.Select(lot => ParseCity(lot.Address)?.Name)
                .FirstOrDefault(name => name is not null);
        }
        else if (latitude is { } lat && longitude is { } lng)
        {
            lots = lots.Where(lot => HaversineKm(lat, lng, lot.Latitude, lot.Longitude) <= 10)
                .ToList();
        }

        var nowSp = NowInSaoPaulo();
        var openIds = lots
            .Where(lot => OpeningHoursCalculator.Evaluate(
                lot.WeeklyHours.ToList(), nowSp).IsOpenNow == true)
            .Select(lot => lot.Id).ToHashSet();

        var ids = lots.Select(lot => lot.Id).ToList();
        var activeEventsByLot = await placeEvents.ListByLotsAsync(
            ids, onlyActive: true, cancellationToken);
        var eventsToday = lots.Count(lot =>
            PlaceEventService.Summarize(
                activeEventsByLot.GetValueOrDefault(lot.Id) ?? [], nowSp)
                .TodayEvent is not null);
        var couponCounts = await coupons.AvailableCountsByLotsAsync(
            ids, NowUtc(), cancellationToken);
        var busyCutoff = NowUtc().AddHours(-6);

        return new PublicLiveSummaryResponse(
            NowUtc(),
            cityName,
            lots.Count,
            openIds.Count,
            eventsToday,
            lots.Count(lot => openIds.Contains(lot.Id)
                && (lot.Amenities & Amenities.LiveMusic) == Amenities.LiveMusic),
            lots.Count(lot => couponCounts.GetValueOrDefault(lot.Id) > 0),
            lots.Count(lot => lot.LiveStatus is LiveStatus.Moderate or LiveStatus.Busy
                && lot.LiveStatusUpdatedAt is { } updated
                && AsUtc(updated)!.Value >= busyCutoff));
    }

    /// <summary>Janela padrão de frescor do mapa de calor, em horas.</summary>
    public const int DefaultHeatmapMaxAgeHours = 24;

    /// <summary>Teto de pontos devolvidos no mapa de calor (maior intensidade primeiro).</summary>
    public const int MaxHeatmapPoints = 2000;

    /// <summary>
    /// Mapa de calor de movimento (GET /public/parking-lots/heatmap):
    /// pontos leves (coordenada pública + intensidade 0–1) dos locais
    /// ativos e aprovados com movimento informado recentemente ou, no
    /// estacionamento, ocupação de vagas conhecida. Regras:
    /// - Intensidade: quiet 0,35, moderate 0,65, busy 1,0; no
    ///   estacionamento, ocupação = 1 − livres/total (total conhecido
    ///   e maior que zero; ocupação 0 fica fora, sem calor).
    /// - Frescor: só entra sinal informado nas últimas
    ///   <paramref name="maxAgeHours"/> horas (omitido = 24; aceito de
    ///   1 a 168, fora = 400) — movimento velho não pinta como agora.
    ///   Sinal sem carimbo de horário fica fora (não dá para afirmar
    ///   que é recente).
    /// - Recorte opcional do mapa: minLat/maxLat/minLng/maxLng, os
    ///   quatro juntos ou nenhum (parcial ou invertido = 400).
    /// - Teto de <see cref="MaxHeatmapPoints"/> pontos, maior
    ///   intensidade primeiro (empate: mais recente primeiro);
    ///   totalPoints diz quantos casaram antes do teto.
    /// Lista vazia é normal (sem movimento recente informado).
    /// </summary>
    public async Task<PublicHeatmapResponse> GetPublicHeatmapAsync(
        int? maxAgeHours,
        double? minLatitude, double? maxLatitude,
        double? minLongitude, double? maxLongitude,
        CancellationToken cancellationToken = default)
    {
        var windowHours = maxAgeHours ?? DefaultHeatmapMaxAgeHours;
        if (windowHours is < 1 or > 168)
            throw new ValidationException(
                "maxAgeHours deve ser de 1 a 168 (horas).");

        var boundsGiven = new[] { minLatitude, maxLatitude, minLongitude, maxLongitude }
            .Count(value => value is not null);
        if (boundsGiven is not (0 or 4))
            throw new ValidationException(
                "Recorte do mapa incompleto: informe minLat, maxLat, minLng e maxLng juntos, ou nenhum.");
        if (boundsGiven == 4)
        {
            ValidateHeatmapCoordinate(minLatitude!.Value, -90, 90, "minLat");
            ValidateHeatmapCoordinate(maxLatitude!.Value, -90, 90, "maxLat");
            ValidateHeatmapCoordinate(minLongitude!.Value, -180, 180, "minLng");
            ValidateHeatmapCoordinate(maxLongitude!.Value, -180, 180, "maxLng");
            if (minLatitude.Value > maxLatitude.Value
                || minLongitude.Value > maxLongitude.Value)
                throw new ValidationException(
                    "Recorte do mapa invertido: minLat/minLng devem ser menores ou iguais a maxLat/maxLng.");
        }

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var cutoffUtc = nowUtc.AddHours(-windowHours);
        var projections = await parkingLots.ListPublicLiveMovementAsync(cancellationToken);

        var points = new List<PublicHeatmapPointResponse>();
        foreach (var lot in projections)
        {
            if (boundsGiven == 4
                && (lot.Latitude < minLatitude!.Value || lot.Latitude > maxLatitude!.Value
                    || lot.Longitude < minLongitude!.Value || lot.Longitude > maxLongitude!.Value))
                continue;

            if (lot.Type == PlaceType.Parking)
            {
                // Estacionamento: calor é ocupação de vagas conhecida.
                // Total 0/ausente = vagas desconhecidas (nunca lotado
                // nem vazio); ocupação 0 = vazio, sem movimento.
                if (lot.TotalSpots is not > 0 || lot.AvailableSpots is null
                    || lot.AvailabilityUpdatedAt is null)
                    continue;
                var updatedAt = AsUtc(lot.AvailabilityUpdatedAt)!.Value;
                if (updatedAt < cutoffUtc)
                    continue;
                var occupancy = 1.0 - (double)lot.AvailableSpots.Value / lot.TotalSpots.Value;
                if (occupancy <= 0)
                    continue;
                points.Add(new PublicHeatmapPointResponse(
                    lot.Id, PlaceTypeCode(lot.Type), lot.Latitude, lot.Longitude,
                    Math.Round(Math.Clamp(occupancy, 0, 1), 2, MidpointRounding.AwayFromZero),
                    "parkingOccupancy", null, updatedAt));
            }
            else
            {
                if (lot.LiveStatus == LiveStatus.Unknown
                    || lot.LiveStatusUpdatedAt is null)
                    continue;
                var updatedAt = AsUtc(lot.LiveStatusUpdatedAt)!.Value;
                if (updatedAt < cutoffUtc)
                    continue;
                var intensity = lot.LiveStatus switch
                {
                    LiveStatus.Quiet => 0.35,
                    LiveStatus.Moderate => 0.65,
                    LiveStatus.Busy => 1.0,
                    _ => 0,
                };
                if (intensity <= 0)
                    continue;
                points.Add(new PublicHeatmapPointResponse(
                    lot.Id, PlaceTypeCode(lot.Type), lot.Latitude, lot.Longitude,
                    intensity, "liveStatus", LiveStatusCode(lot.LiveStatus), updatedAt));
            }
        }

        var ordered = points
            .OrderByDescending(point => point.Intensity)
            .ThenByDescending(point => point.UpdatedAt)
            .ToList();
        return new PublicHeatmapResponse(
            nowUtc, windowHours, ordered.Count,
            ordered.Take(MaxHeatmapPoints).ToList());
    }

    private static void ValidateHeatmapCoordinate(double value, double min, double max,
        string parameter)
    {
        if (!double.IsFinite(value) || value < min || value > max)
            throw new ValidationException(
                $"Coordenada inválida em {parameter}. " +
                $"Use um número entre {min:0} e {max:0}.");
    }

    private static double Median(IEnumerable<double> values)
    {
        var ordered = values.OrderBy(v => v).ToList();
        var middle = ordered.Count / 2;
        return ordered.Count % 2 == 1
            ? ordered[middle]
            : (ordered[middle - 1] + ordered[middle]) / 2;
    }

    // Endereço cadastrado termina em "Cidade - UF" ou "Cidade/UF"
    // (às vezes com número/complemento antes: "6635 (anexo) - Praia
    // Grande - SP"). A cidade é o trecho de letras/espaços colado no UF.
    private static readonly Regex CityFromAddress = new(
        @"([A-Za-zÀ-ÖØ-öø-ÿ' ]+?)\s*(?:-|/)\s*([A-Z]{2})\s*$",
        RegexOptions.Compiled);

    private static (string Name, string State)? ParseCity(string? address)
    {
        if (string.IsNullOrWhiteSpace(address)) return null;
        var match = CityFromAddress.Match(address.Trim());
        if (!match.Success) return null;
        var name = match.Groups[1].Value.Trim(' ', '-', ',');
        // Complemento antes da cidade ("Lj 06 - Enseada, Guarujá"):
        // fica só o trecho depois da última vírgula/hífen.
        var cut = Math.Max(name.LastIndexOf(','), name.LastIndexOf('-'));
        if (cut >= 0) name = name[(cut + 1)..].Trim();
        if (name.Length < 2) return null;
        return (name, match.Groups[2].Value);
    }

    /// <summary>Slug de ?cidade=: minúsculas sem acentos, espaços viram hífen.</summary>
    private static string CitySlug(string? name) =>
        Normalize(name).Replace(' ', '-');

    /// <summary>Detalhe público de um local ativo; 404 se não existir ou estiver inativo.</summary>
    public async Task<PublicParkingLotResponse> GetPublicAsync(Guid id,
        double? latitude, double? longitude, CancellationToken cancellationToken = default)
    {
        ValidateReferencePoint(latitude, longitude);

        var lot = await parkingLots.GetActiveByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException("Local não encontrado.");

        var distanceKm = latitude is { } lat && longitude is { } lng
            ? HaversineKm(lat, lng, lot.Latitude, lot.Longitude)
            : (double?)null;

        return ToPublicResponse(lot, distanceKm, await AggregateAsync(lot.Id, cancellationToken),
            await MenuItemCountAsync(lot.Id, cancellationToken),
            await PublicCamerasAsync(lot.Id, cancellationToken),
            await CouponCountAsync(lot.Id, cancellationToken),
            await EventsSummaryAsync(lot.Id, cancellationToken));
    }

    /// <summary>Máximo de ids por chamada da lista de favoritos.</summary>
    public const int MaxFavoriteIds = 100;

    /// <summary>
    /// Locais ativos de uma lista de ids (favoritos guardados no
    /// aparelho do visitante), no DTO público completo da busca e na ordem
    /// pedida. Ids repetidos contam uma vez; inexistentes ou inativos são
    /// omitidos em silêncio — o front limpa os favoritos mortos comparando
    /// o que pediu com o que voltou. Id malformado ou lista acima do teto
    /// é 400.
    /// </summary>
    public async Task<IReadOnlyList<PublicParkingLotResponse>> GetPublicByIdsAsync(
        string? ids, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(ids))
            throw new ValidationException(
                "Informe os ids dos locais (ids=id1,id2,...).");

        var parts = ids.Split(',',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
            throw new ValidationException(
                "Informe os ids dos locais (ids=id1,id2,...).");
        if (parts.Length > MaxFavoriteIds)
            throw new ValidationException(
                $"No máximo {MaxFavoriteIds} locais por chamada.");

        var requestedIds = new List<Guid>();
        foreach (var part in parts)
        {
            if (!Guid.TryParse(part, out var id))
                throw new ValidationException(
                    $"Id de local inválido: \"{part}\".");
            if (!requestedIds.Contains(id))
                requestedIds.Add(id);
        }

        var lots = await parkingLots.ListActiveByIdsAsync(requestedIds, cancellationToken);
        var byId = lots.ToDictionary(lot => lot.Id);
        var aggregates = await reviews.AggregatesByLotsAsync(
            lots.Select(lot => lot.Id).ToList(), cancellationToken);
        var menuCounts = await menus.ItemCountsByLotsAsync(
            lots.Select(lot => lot.Id).ToList(), cancellationToken);
        var publicCamerasByLot = await cameras.ListByLotsAsync(
            lots.Select(lot => lot.Id).ToList(), onlyPublic: true, cancellationToken);
        var couponCounts = await coupons.AvailableCountsByLotsAsync(
            lots.Select(lot => lot.Id).ToList(), NowUtc(), cancellationToken);
        var activeEventsByLot = await placeEvents.ListByLotsAsync(
            lots.Select(lot => lot.Id).ToList(), onlyActive: true, cancellationToken);
        var nowSp = NowInSaoPaulo();

        return requestedIds
            .Where(byId.ContainsKey)
            .Select(id => ToPublicResponse(
                byId[id], distanceKm: null, aggregates.GetValueOrDefault(id),
                menuCounts.GetValueOrDefault(id),
                publicCamerasByLot.GetValueOrDefault(id) ?? [],
                couponCounts.GetValueOrDefault(id),
                PlaceEventService.Summarize(
                    activeEventsByLot.GetValueOrDefault(id) ?? [], nowSp)))
            .ToList();
    }

    private static void ValidateReferencePoint(double? latitude, double? longitude)
    {
        if (latitude.HasValue != longitude.HasValue)
            throw new ValidationException("Informe latitude e longitude juntas, ou nenhuma das duas.");
        if (latitude is { } lat && (!double.IsFinite(lat) || lat is < -90 or > 90))
            throw new ValidationException("latitude deve estar entre -90 e 90.");
        if (longitude is { } lng && (!double.IsFinite(lng) || lng is < -180 or > 180))
            throw new ValidationException("longitude deve estar entre -180 e 180.");
    }

    /// <summary>Distância em km entre dois pontos (fórmula de haversine).</summary>
    private static double HaversineKm(double lat1, double lng1, double lat2, double lng2)
    {
        const double earthRadiusKm = 6371.0;
        var dLat = DegreesToRadians(lat2 - lat1);
        var dLng = DegreesToRadians(lng2 - lng1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(DegreesToRadians(lat1)) * Math.Cos(DegreesToRadians(lat2)) *
                Math.Sin(dLng / 2) * Math.Sin(dLng / 2);
        return earthRadiusKm * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }

    private static double DegreesToRadians(double degrees) => degrees * Math.PI / 180.0;

    /// <summary>Minúsculas sem acentos, para a busca casar "sao" com "São", "gonzaga" com "Gonzaga" etc.</summary>
    private static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;

        var decomposed = value.Trim().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                builder.Append(c);
        }
        return builder.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();
    }

    private PublicParkingLotResponse ToPublicResponse(ParkingLot lot, double? distanceKm,
        ReviewAggregate? aggregate, int menuItemCount,
        IReadOnlyList<PlaceCamera> publicCameras, int couponCount,
        PlaceEventService.EventsSummary eventsSummary)
    {
        var status = OpeningHoursCalculator.Evaluate(lot.WeeklyHours.ToList(), NowInSaoPaulo());
        return new PublicParkingLotResponse(
            lot.Id, PlaceTypeCode(lot.Type), lot.Name, lot.Address, lot.Neighborhood,
            lot.PostalCode,
            lot.Latitude, lot.Longitude, lot.Phone, lot.WhatsApp, lot.OpeningHours, lot.PhotoUrl,
            ToPhotosResponse(lot), EffectivePhotoCount(lot),
            AmenityCodes(lot.Amenities),
            lot.Description, lot.PriceLevel, LiveStatusCode(lot.LiveStatus),
            AsUtc(lot.LiveStatusUpdatedAt), lot.Tags.ToList(),
            new PriceTableResponse(lot.PriceTable!.FirstHour, lot.PriceTable.AdditionalHour,
                lot.PriceTable.DailyRate, lot.PriceTable.MonthlyRate),
            new AvailabilityResponse(lot.Availability!.TotalSpots, lot.Availability.AvailableSpots,
                lot.Availability.UpdatedAt),
            ToWeeklyHoursResponse(lot),
            status.IsOpenNow, status.Label, status.TodayLabel,
            distanceKm is { } d ? Math.Round(d, 3) : null,
            aggregate?.AverageRating, aggregate?.ReviewCount ?? 0,
            menuItemCount > 0, menuItemCount,
            publicCameras.Count > 0, publicCameras.Count,
            publicCameras.Select(CameraService.ToPublicResponse).ToList(),
            couponCount > 0, couponCount,
            lot.ApprovalStatus == PlaceApprovalStatus.Approved,
            eventsSummary.HasEvents, eventsSummary.EventCount,
            eventsSummary.TodayEvent,
            lot.ReservationsEnabled, lot.ReservationCapacity);
    }

    /// <summary>Galeria ordenada para o DTO (a primeira é a capa).</summary>
    private static IReadOnlyList<ParkingLotPhotoResponse> ToPhotosResponse(ParkingLot lot) =>
        lot.Photos
            .OrderBy(photo => photo.SortOrder)
            .Select(photo => new ParkingLotPhotoResponse(photo.Id, photo.Url, photo.SortOrder))
            .ToList();

    /// <summary>Média/contagem das avaliações visíveis de um lote; null sem nenhuma.</summary>
    /// <summary>Itens do cardápio de um lote (hasMenu/menuItemCount); 0 sem cardápio.</summary>
    private async Task<int> MenuItemCountAsync(Guid parkingLotId,
        CancellationToken cancellationToken)
    {
        var counts = await menus.ItemCountsByLotsAsync([parkingLotId], cancellationToken);
        return counts.GetValueOrDefault(parkingLotId);
    }

    /// <summary>
    /// Câmeras públicas de um lote (hasLiveCamera/liveCameraCount e a
    /// lista do DTO público); vazia sem nenhuma pública. O filtro é no
    /// banco (onlyPublic): câmera privada nem é carregada neste caminho.
    /// </summary>
    private async Task<IReadOnlyList<PlaceCamera>> PublicCamerasAsync(Guid parkingLotId,
        CancellationToken cancellationToken)
    {
        var byLot = await cameras.ListByLotsAsync(
            [parkingLotId], onlyPublic: true, cancellationToken);
        return byLot.GetValueOrDefault(parkingLotId) ?? [];
    }

    /// <summary>DTO do dono completo: avaliações, cardápio e câmeras (todas).</summary>
    internal async Task<ParkingLotResponse> OwnerResponseAsync(ParkingLot lot,
        CancellationToken cancellationToken)
    {
        var camerasByLot = await cameras.ListByLotsAsync(
            [lot.Id], onlyPublic: false, cancellationToken);
        var eventsByLot = await placeEvents.ListByLotsAsync(
            [lot.Id], onlyActive: false, cancellationToken);
        var pendingReservations = await reservations.PendingCountsByLotsAsync(
            [lot.Id], NowUtc(), cancellationToken);
        return ToResponse(lot, await AggregateAsync(lot.Id, cancellationToken),
            await MenuItemCountAsync(lot.Id, cancellationToken),
            camerasByLot.GetValueOrDefault(lot.Id) ?? [],
            await CouponCountAsync(lot.Id, cancellationToken),
            eventsByLot.GetValueOrDefault(lot.Id)?.Count ?? 0,
            pendingReservations.GetValueOrDefault(lot.Id));
    }

    /// <summary>Campanhas de cupom pegáveis agora de um lote (hasCoupon/couponCount).</summary>
    private async Task<int> CouponCountAsync(Guid parkingLotId,
        CancellationToken cancellationToken)
    {
        var counts = await coupons.AvailableCountsByLotsAsync(
            [parkingLotId], NowUtc(), cancellationToken);
        return counts.GetValueOrDefault(parkingLotId);
    }

    /// <summary>Resumo da agenda de um lote (hasEvents/eventCount/todayEvent).</summary>
    private async Task<PlaceEventService.EventsSummary> EventsSummaryAsync(
        Guid parkingLotId, CancellationToken cancellationToken)
    {
        var byLot = await placeEvents.ListByLotsAsync(
            [parkingLotId], onlyActive: true, cancellationToken);
        return PlaceEventService.Summarize(
            byLot.GetValueOrDefault(parkingLotId) ?? [], NowInSaoPaulo());
    }

    private DateTime NowUtc() => timeProvider.GetUtcNow().UtcDateTime;

    private async Task<ReviewAggregate?> AggregateAsync(Guid parkingLotId,
        CancellationToken cancellationToken)
    {
        var aggregates = await reviews.AggregatesByLotsAsync([parkingLotId], cancellationToken);
        return aggregates.GetValueOrDefault(parkingLotId);
    }

    /// <summary>
    /// Trava da criação de local: exige acesso de dono aprovado (ou conta
    /// administradora). Sem permissão é 403 com a orientação do caso —
    /// pending aguarda análise, rejected pode reenviar e visitante pede
    /// na área da conta. Conta bloqueada continua barrada (o middleware
    /// já barra o token; aqui é a mesma regra na camada de serviço).
    /// </summary>
    private async Task RequireCanCreatePlacesAsync(Guid ownerId,
        CancellationToken cancellationToken)
    {
        var user = await users.GetByIdAsync(ownerId, cancellationToken)
            ?? throw new InvalidCredentialsException(
                "Sua sessão não é mais válida. Entre novamente.");
        if (user.IsBlocked)
            throw new ForbiddenException(
                "Sua conta foi bloqueada pela administração da Maré.");
        if (OwnerAccess.CanCreatePlaces(user, adminOptions))
            return;
        throw new ForbiddenException(user.OwnerAccessStatus switch
        {
            OwnerAccessStatus.Pending =>
                "Sua solicitação de dono ainda está em análise. Assim que " +
                "ela for aprovada pela administração da Maré, você poderá " +
                "cadastrar locais.",
            OwnerAccessStatus.Rejected =>
                "Sua solicitação de dono foi recusada" +
                (string.IsNullOrWhiteSpace(user.OwnerRejectionReason)
                    ? ". "
                    : $": {user.OwnerRejectionReason} ") +
                "Você pode enviar uma nova solicitação na área da conta.",
            _ =>
                "Para cadastrar locais, solicite o acesso de dono na área " +
                "da conta e aguarde a aprovação da administração da Maré.",
        });
    }

    private async Task<ParkingLot> GetOwnedOrThrowAsync(Guid ownerId, Guid id, CancellationToken cancellationToken)
    {
        var parkingLot = await parkingLots.GetByIdAsync(id, cancellationToken);

        // 404 também quando é de outro dono: não confirma a existência do registro.
        if (parkingLot is null || !parkingLot.IsActive || parkingLot.OwnerId != ownerId)
            throw new NotFoundException("Local não encontrado.");

        return parkingLot;
    }

    private ParkingLotResponse ToResponse(ParkingLot lot, ReviewAggregate? aggregate,
        int menuItemCount, IReadOnlyList<PlaceCamera> cameras, int couponCount,
        int eventCount, int pendingReservationsCount)
    {
        var status = OpeningHoursCalculator.Evaluate(lot.WeeklyHours.ToList(), NowInSaoPaulo());
        return new ParkingLotResponse(
            lot.Id, lot.OwnerId, PlaceTypeCode(lot.Type), lot.Name, lot.Address, lot.Neighborhood,
            lot.PostalCode,
            lot.Latitude, lot.Longitude, lot.Phone, lot.WhatsApp, lot.OpeningHours, lot.PhotoUrl,
            ToPhotosResponse(lot), EffectivePhotoCount(lot),
            AmenityCodes(lot.Amenities),
            lot.Description, lot.PriceLevel, LiveStatusCode(lot.LiveStatus),
            AsUtc(lot.LiveStatusUpdatedAt), lot.Tags.ToList(),
            lot.IsActive,
            new PriceTableResponse(lot.PriceTable!.FirstHour, lot.PriceTable.AdditionalHour,
                lot.PriceTable.DailyRate, lot.PriceTable.MonthlyRate),
            new AvailabilityResponse(lot.Availability!.TotalSpots, lot.Availability.AvailableSpots,
                lot.Availability.UpdatedAt),
            ToWeeklyHoursResponse(lot),
            status.IsOpenNow, status.Label, status.TodayLabel,
            aggregate?.AverageRating, aggregate?.ReviewCount ?? 0,
            menuItemCount > 0, menuItemCount,
            cameras.Any(c => c.IsPublic), cameras.Count(c => c.IsPublic),
            cameras.Select(CameraService.ToResponse).ToList(),
            couponCount > 0, couponCount,
            ApprovalStatusCode(lot.ApprovalStatus), lot.RejectionReason,
            AsUtc(lot.SubmittedAtUtc), AsUtc(lot.ReviewedAtUtc),
            lot.ApprovalStatus == PlaceApprovalStatus.Approved,
            eventCount,
            lot.ReservationsEnabled, lot.ReservationCapacity,
            pendingReservationsCount,
            lot.CreatedAt, lot.UpdatedAt);
    }

    /// <summary>Horários ordenados de segunda a domingo, como a tela mostra.</summary>
    private static IReadOnlyList<OpeningHourResponse> ToWeeklyHoursResponse(ParkingLot lot) =>
        lot.WeeklyHours
            .OrderBy(h => ((int)h.DayOfWeek + 6) % 7)
            .Select(h => new OpeningHourResponse(
                (int)h.DayOfWeek,
                h.OpensAt is { } opens ? OpeningHoursCalculator.Format(opens) : null,
                h.ClosesAt is { } closes ? OpeningHoursCalculator.Format(closes) : null,
                h.IsClosed, h.Is24Hours))
            .ToList();

    /// <summary>
    /// Aplica o horário estruturado do payload: null não mexe, lista vazia
    /// remove, lista com os 7 dias substitui a semana. Horários inválidos
    /// viram 400 { "error": "..." } em português (DomainException).
    /// </summary>
    private void ApplyWeeklyHours(ParkingLot parkingLot,
        List<OpeningHourRequest>? weeklyHours)
    {
        if (weeklyHours is null)
            return;

        var entries = weeklyHours.Select(request => OpeningHour.Create(
            parkingLot.Id,
            (DayOfWeek)request.DayOfWeek,
            ParseTime(request.OpensAt, request.DayOfWeek, "abertura"),
            ParseTime(request.ClosesAt, request.DayOfWeek, "fechamento"),
            request.IsClosed,
            request.Is24Hours)).ToList();

        // Coleção vazia = os registros são novos: sem o AddRange explícito,
        // o EF Core os descobre pela navegação com a chave já preenchida,
        // marca como Modified e gera UPDATE em vez de INSERT
        // (DbUpdateConcurrencyException na primeira gravação de horários).
        var wasEmpty = parkingLot.WeeklyHours.Count == 0;
        parkingLot.SetWeeklyHours(entries);
        if (wasEmpty && entries.Count > 0)
            parkingLots.AddOpeningHours(entries);
    }

    private static TimeOnly? ParseTime(string? value, int dayOfWeek, string label)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        if (!TimeOnly.TryParseExact(value.Trim(), "HH:mm", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var time))
            throw new ValidationException(
                $"Horário de {OpeningHour.DayName((DayOfWeek)dayOfWeek)}: " +
                $"horário de {label} inválido (use o formato HH:mm, ex.: 08:00).");

        return time;
    }

    // ----- Tipo, faixa, movimento, descrição e etiquetas -----

    /// <summary>Código da API do tipo do local ("parking", "beachKiosk", "bar", "pizzeria", "cafe", "beautyStudio", "iceCreamShop", "bakery", "perfumery", "steakhouse").</summary>
    private static string PlaceTypeCode(PlaceType type) => type switch
    {
        PlaceType.BeachKiosk => "beachKiosk",
        PlaceType.Bar => "bar",
        PlaceType.Pizzeria => "pizzeria",
        PlaceType.Cafe => "cafe",
        PlaceType.BeautyStudio => "beautyStudio",
        PlaceType.IceCreamShop => "iceCreamShop",
        PlaceType.Bakery => "bakery",
        PlaceType.Perfumery => "perfumery",
        PlaceType.Steakhouse => "steakhouse",
        _ => "parking",
    };

    /// <summary>Nome do tipo em português, para mensagens ao usuário.</summary>
    private static string PlaceTypeLabel(PlaceType type) => type switch
    {
        PlaceType.BeachKiosk => "um quiosque de praia",
        PlaceType.Bar => "um bar",
        PlaceType.Pizzeria => "uma pizzaria",
        PlaceType.Cafe => "um café",
        PlaceType.BeautyStudio => "um estúdio de beleza",
        PlaceType.IceCreamShop => "uma sorveteria",
        PlaceType.Bakery => "uma padaria",
        PlaceType.Perfumery => "uma perfumaria",
        PlaceType.Steakhouse => "uma churrascaria",
        _ => "um estacionamento",
    };

    /// <summary>
    /// Tipo do payload de criação/edição: omitido/null devolve null (quem
    /// chama decide o padrão/preservação); valor fora da lista é 400.
    /// Caixa e espaços nas pontas são tolerados.
    /// </summary>
    private static PlaceType? ParsePlaceType(string? type)
    {
        if (type is null)
            return null;
        return type.Trim().ToLowerInvariant() switch
        {
            "parking" => PlaceType.Parking,
            "beachkiosk" => PlaceType.BeachKiosk,
            "bar" => PlaceType.Bar,
            "pizzeria" => PlaceType.Pizzeria,
            "cafe" => PlaceType.Cafe,
            "beautystudio" => PlaceType.BeautyStudio,
            "icecreamshop" => PlaceType.IceCreamShop,
            "bakery" => PlaceType.Bakery,
            "perfumery" => PlaceType.Perfumery,
            "steakhouse" => PlaceType.Steakhouse,
            _ => throw new ValidationException(
                $"Tipo de local inválido: \"{type.Trim()}\". " +
                "Valores válidos: \"parking\" (estacionamento), \"beachKiosk\" " +
                "(quiosque de praia), \"bar\", \"pizzeria\" (pizzaria), " +
                "\"cafe\" (café), \"beautyStudio\" (estúdio de beleza) " +
                "\"iceCreamShop\" (sorveteria), \"bakery\" (padaria), \"perfumery\" (perfumaria) ou \"steakhouse\" (churrascaria)."),
        };
    }

    /// <summary>
    /// Filtro de tipo da busca pública: omitido, vazio ou "all" (sozinho)
    /// = todos os tipos (null). Um tipo só ("bar") ou lista separada por
    /// vírgula ("bar,pizzeria,cafe,iceCreamShop,bakery,steakhouse", lógica OU entre tipos —
    /// a aba "Comer e beber" do front); espaços nas pontas de cada item
    /// são tolerados e duplicados são deduplicados. Qualquer item
    /// inválido ou vazio na lista (ex.: "bar,,cafe", "bar,") é 400 em
    /// português — "all" dentro de lista também é inválido, porque não é
    /// um tipo. Caixa não importa, como no tipo único de sempre.
    /// </summary>
    private static IReadOnlyList<PlaceType>? ParseTypeFilter(string? type)
    {
        if (string.IsNullOrWhiteSpace(type)
            || string.Equals(type.Trim(), "all", StringComparison.OrdinalIgnoreCase))
            return null;

        var types = new List<PlaceType>();
        foreach (var item in type.Split(','))
        {
            if (string.IsNullOrWhiteSpace(item))
                throw new ValidationException(
                    $"Tipo de local inválido: item vazio na lista \"{type.Trim()}\". " +
                    "Informe um tipo ou vários separados por vírgula, sem item " +
                    "vazio (ex.: \"bar,pizzeria,cafe,iceCreamShop\"). Valores " +
                    "válidos: \"parking\" (estacionamento), \"beachKiosk\" " +
                    "(quiosque de praia), \"bar\", \"pizzeria\" (pizzaria), " +
                    "\"cafe\" (café), \"beautyStudio\" (estúdio de beleza) " +
                    "\"iceCreamShop\" (sorveteria), \"bakery\" (padaria), \"perfumery\" (perfumaria) ou \"steakhouse\" (churrascaria).");
            var parsed = ParsePlaceType(item)!.Value;
            if (!types.Contains(parsed))
                types.Add(parsed);
        }
        return types;
    }

    /// <summary>Código da API do movimento ao vivo.</summary>
    private static string LiveStatusCode(LiveStatus liveStatus) => liveStatus switch
    {
        LiveStatus.Quiet => "quiet",
        LiveStatus.Moderate => "moderate",
        LiveStatus.Busy => "busy",
        _ => "unknown",
    };

    /// <summary>
    /// Movimento do payload: omitido/null devolve null (preserva o salvo);
    /// valor fora da lista é 400.
    /// </summary>
    private static LiveStatus? ParseLiveStatus(string? liveStatus)
    {
        if (liveStatus is null)
            return null;
        return liveStatus.Trim().ToLowerInvariant() switch
        {
            "unknown" => LiveStatus.Unknown,
            "quiet" => LiveStatus.Quiet,
            "moderate" => LiveStatus.Moderate,
            "busy" => LiveStatus.Busy,
            _ => throw new ValidationException(
                $"Movimento inválido (liveStatus): \"{liveStatus.Trim()}\". " +
                "Valores válidos: \"unknown\", \"quiet\", \"moderate\" ou \"busy\"."),
        };
    }

    /// <summary>
    /// Faixa de preço do payload: omitido/null devolve null (preserva na
    /// edição, nasce sem faixa na criação); 0 também devolve null (é a
    /// forma de limpar na edição); fora de 0–4 é 400.
    /// </summary>
    private static int? ParsePriceLevel(int? priceLevel)
    {
        if (priceLevel is null or 0)
            return null;
        if (priceLevel is < 1 or > 4)
            throw new ValidationException(
                "Faixa de preço (priceLevel) deve ser de 1 a 4 " +
                "(0 limpa a faixa na edição).");
        return priceLevel;
    }

    /// <summary>
    /// CEP do payload: omitido/null/vazio (ou só espaços) devolve null —
    /// na criação nasce sem CEP, na edição limpa o salvo. Informado,
    /// remove os não-dígitos (aceita "11010-010", "11010010" e espaços
    /// nas pontas) e exige exatamente 8 dígitos; devolve normalizado
    /// "00000-000". Qualquer outro número de dígitos é 400 em português
    /// (inclusive texto sem dígito nenhum, ex.: "abcdefgh" — informado,
    /// não é o mesmo que vazio).
    /// </summary>
    private static string? ParsePostalCode(string? postalCode)
    {
        if (string.IsNullOrWhiteSpace(postalCode))
            return null;
        var digits = new string(postalCode.Where(char.IsAsciiDigit).ToArray());
        if (digits.Length != 8)
            throw new ValidationException(
                "CEP inválido (postalCode): informe exatamente 8 dígitos, " +
                "com ou sem hífen (ex.: \"11010-010\" ou \"11010010\"), ou deixe vazio.");
        return $"{digits[..5]}-{digits[5..]}";
    }

    /// <summary>
    /// Descrição do payload: apara as pontas; vazia vira null (limpa na
    /// edição); acima de 600 caracteres ou com caracteres de controle
    /// (exceto quebra de linha e tabulação) é 400.
    /// </summary>
    private static string? ParseDescription(string? description)
    {
        if (description is null)
            return null;
        if (description.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t')))
            throw new ValidationException(
                "Descrição contém caracteres de controle não permitidos.");
        var trimmed = description.Trim();
        if (trimmed.Length == 0)
            return null;
        if (trimmed.Length > ParkingLot.MaxDescriptionLength)
            throw new ValidationException(
                $"Descrição deve ter no máximo {ParkingLot.MaxDescriptionLength} caracteres.");
        return trimmed;
    }

    /// <summary>
    /// Etiquetas do payload: apara cada uma, exige 2–30 caracteres e nada
    /// de caracteres de controle, remove duplicatas sem diferenciar caixa
    /// nem acentos (mantendo a primeira grafia) e limita a 8 etiquetas.
    /// Lista vazia devolve vazia (limpa na edição).
    /// </summary>
    private static List<string> ParseTags(IEnumerable<string> tags)
    {
        var result = new List<string>();
        var seen = new HashSet<string>();
        foreach (var raw in tags)
        {
            var tag = raw?.Trim() ?? string.Empty;
            if (tag.Any(char.IsControl))
                throw new ValidationException(
                    $"Etiqueta inválida: \"{tag}\". Etiquetas não podem conter " +
                    "caracteres de controle.");
            if (tag.Length is < 2 or > 30)
                throw new ValidationException(
                    $"Etiqueta inválida: \"{tag}\". Cada etiqueta (tags) deve ter " +
                    "de 2 a 30 caracteres.");
            if (seen.Add(Normalize(tag)))
                result.Add(tag);
        }
        if (result.Count > ParkingLot.MaxTags)
            throw new ValidationException(
                $"No máximo {ParkingLot.MaxTags} etiquetas (tags) por local.");
        return result;
    }

    /// <summary>
    /// Preços e vagas conforme o tipo. Estacionamento: tabela obrigatória
    /// e valores validados (preços de 0 a 100000; vagas de 0 a 100000;
    /// total omitido assume <paramref name="currentTotalSpots"/> na edição
    /// ou 0 na criação; livres omitidas assumem o total). Demais tipos:
    /// tabela e vagas são ignoradas venham como vierem — devolve zeros
    /// para os registros internos 1-para-1 existirem sem significado.
    /// </summary>
    private static (PriceTableRequest PriceTable, int TotalSpots, int AvailableSpots)
        ParseParkingValues(UpsertParkingLotRequest request, PlaceType type,
            int? currentTotalSpots)
    {
        if (type != PlaceType.Parking)
            return (new PriceTableRequest(0m, 0m, null, null), 0, 0);

        var priceTable = request.PriceTable
            ?? throw new ValidationException(
                "Informe a tabela de preços (priceTable) do estacionamento.");
        foreach (var (value, label) in new (decimal?, string)[]
        {
            (priceTable.FirstHour, "primeira hora (firstHour)"),
            (priceTable.AdditionalHour, "hora adicional (additionalHour)"),
            (priceTable.DailyRate, "diária (dailyRate)"),
            (priceTable.MonthlyRate, "mensalidade (monthlyRate)"),
        })
        {
            if (value is { } price && price is < 0 or > 100000)
                throw new ValidationException(
                    $"Preço da {label} deve estar entre 0 e 100000.");
        }

        var totalSpots = request.TotalSpots ?? currentTotalSpots ?? 0;
        if (totalSpots is < 0 or > 100000)
            throw new ValidationException(
                "Total de vagas (totalSpots) deve estar entre 0 e 100000.");
        var availableSpots = request.AvailableSpots ?? totalSpots;
        if (availableSpots is < 0 or > 100000)
            throw new ValidationException(
                "Vagas livres (availableSpots) devem estar entre 0 e 100000.");

        return (priceTable, totalSpots, availableSpots);
    }

    /// <summary>
    /// Carimbo do movimento como UTC explícito: no SQL Server a coluna
    /// volta sem fuso (Unspecified) e o JSON sairia sem o "Z"; o valor
    /// gravado é sempre UTC, então o DTO o declara como tal (ISO 8601).
    /// </summary>
    private static DateTime? AsUtc(DateTime? value) =>
        value is { } dateTime
            ? DateTime.SpecifyKind(dateTime, DateTimeKind.Utc)
            : null;

    // ----- Comodidades (códigos da API <-> flags do domínio) -----

    /// <summary>
    /// Códigos aceitos, na ordem em que as respostas os devolvem: as 8
    /// históricas do estacionamento primeiro (resposta dele não muda de
    /// ordem), depois as de quiosque/bar, as de pizzaria/café/estúdio de
    /// beleza, as de sorveteria, as de padaria, as de perfumaria e por
    /// fim as de churrascaria.
    /// </summary>
    private static readonly (string Code, Amenities Flag)[] AmenityCatalog =
    [
        ("covered", Amenities.Covered),
        ("cameras", Amenities.Cameras),
        ("valet", Amenities.Valet),
        ("motorcycles", Amenities.Motorcycles),
        ("evCharging", Amenities.EvCharging),
        ("accessible", Amenities.Accessible),
        ("pix", Amenities.Pix),
        ("creditCard", Amenities.CreditCard),
        ("beachService", Amenities.BeachService),
        ("showers", Amenities.Showers),
        ("wifi", Amenities.Wifi),
        ("liveMusic", Amenities.LiveMusic),
        ("outdoorArea", Amenities.OutdoorArea),
        ("petFriendly", Amenities.PetFriendly),
        ("kidsArea", Amenities.KidsArea),
        ("tvSports", Amenities.TvSports),
        ("delivery", Amenities.Delivery),
        ("allYouCanEat", Amenities.AllYouCanEat),
        ("woodFiredOven", Amenities.WoodFiredOven),
        ("remoteWork", Amenities.RemoteWork),
        ("onlineBooking", Amenities.OnlineBooking),
        ("onSiteParking", Amenities.OnSiteParking),
        ("selfService", Amenities.SelfService),
        ("acai", Amenities.Acai),
        ("breakfast", Amenities.Breakfast),
        ("customOrders", Amenities.CustomOrders),
        ("samples", Amenities.Samples),
        ("giftWrap", Amenities.GiftWrap),
        ("saladBar", Amenities.SaladBar),
        ("airConditioning", Amenities.AirConditioning),
    ];

    /// <summary>Comodidades que cada tipo pode oferecer (regra do servidor).</summary>
    private static readonly IReadOnlyDictionary<PlaceType, Amenities> AmenitiesByType =
        new Dictionary<PlaceType, Amenities>
        {
            [PlaceType.Parking] = Amenities.Covered | Amenities.Cameras | Amenities.Valet
                | Amenities.Motorcycles | Amenities.EvCharging | Amenities.Accessible
                | Amenities.Pix | Amenities.CreditCard,
            [PlaceType.BeachKiosk] = Amenities.BeachService | Amenities.Showers
                | Amenities.Wifi | Amenities.LiveMusic | Amenities.OutdoorArea
                | Amenities.PetFriendly | Amenities.KidsArea | Amenities.Accessible
                | Amenities.Pix | Amenities.CreditCard,
            [PlaceType.Bar] = Amenities.Wifi | Amenities.LiveMusic
                | Amenities.OutdoorArea | Amenities.PetFriendly | Amenities.KidsArea
                | Amenities.TvSports | Amenities.Accessible | Amenities.Pix
                | Amenities.CreditCard,
            // Pizzaria: as próprias (delivery/rodízio/forno a lenha) mais
            // o conjunto comum de salão/pagamento dos demais tipos.
            [PlaceType.Pizzeria] = Amenities.Delivery | Amenities.AllYouCanEat
                | Amenities.WoodFiredOven | Amenities.Wifi | Amenities.OutdoorArea
                | Amenities.PetFriendly | Amenities.KidsArea | Amenities.Accessible
                | Amenities.Pix | Amenities.CreditCard,
            // Café: wifi/trabalho remoto/pet friendly + salão/pagamento.
            [PlaceType.Cafe] = Amenities.Wifi | Amenities.RemoteWork
                | Amenities.PetFriendly | Amenities.OutdoorArea | Amenities.KidsArea
                | Amenities.Accessible | Amenities.Pix | Amenities.CreditCard,
            // Estúdio de beleza: agendamento online/estacionamento no
            // local/acessibilidade + wifi e pagamento.
            [PlaceType.BeautyStudio] = Amenities.OnlineBooking
                | Amenities.OnSiteParking | Amenities.Accessible | Amenities.Wifi
                | Amenities.Pix | Amenities.CreditCard,
            // Sorveteria: as próprias (self-service/açaí) mais delivery e
            // o conjunto comum de salão/pagamento dos demais tipos.
            [PlaceType.IceCreamShop] = Amenities.SelfService | Amenities.Acai
                | Amenities.Delivery | Amenities.OutdoorArea
                | Amenities.PetFriendly | Amenities.KidsArea | Amenities.Accessible
                | Amenities.Wifi | Amenities.Pix | Amenities.CreditCard,
            // Padaria: as próprias (café da manhã/encomendas) mais
            // delivery e o conjunto comum de salão/pagamento.
            [PlaceType.Bakery] = Amenities.Breakfast | Amenities.CustomOrders
                | Amenities.Delivery | Amenities.Wifi | Amenities.OutdoorArea
                | Amenities.PetFriendly | Amenities.KidsArea | Amenities.Accessible
                | Amenities.Pix | Amenities.CreditCard,
            // Perfumaria: as próprias (amostras/tester, embalagem para
            // presente, encomendas) mais acessibilidade, wifi e
            // pagamento. Sem delivery: não promete entrega.
            [PlaceType.Perfumery] = Amenities.Samples | Amenities.GiftWrap
                | Amenities.CustomOrders | Amenities.Accessible
                | Amenities.Wifi | Amenities.Pix | Amenities.CreditCard,
            // Churrascaria: as próprias (rodízio/buffet de saladas/
            // ar-condicionado) mais estacionamento no local e o
            // conjunto comum de salão/pagamento (com música ao vivo,
            // como no bar).
            [PlaceType.Steakhouse] = Amenities.AllYouCanEat
                | Amenities.SaladBar | Amenities.AirConditioning
                | Amenities.OutdoorArea | Amenities.OnSiteParking
                | Amenities.Accessible | Amenities.Wifi
                | Amenities.LiveMusic | Amenities.PetFriendly
                | Amenities.KidsArea | Amenities.Pix
                | Amenities.CreditCard,
        };

    private static string ValidAmenityCodes() =>
        string.Join(", ", AmenityCatalog.Select(a => a.Code));

    private static string ValidAmenityCodesFor(PlaceType type) =>
        string.Join(", ", AmenityCatalog
            .Where(a => AmenitiesByType[type].HasFlag(a.Flag))
            .Select(a => a.Code));

    /// <summary>Converte os códigos do payload em flags; desconhecido é 400 em português.</summary>
    private static Amenities ParseAmenities(IEnumerable<string> codes)
    {
        var result = Amenities.None;
        foreach (var raw in codes)
        {
            var code = raw?.Trim() ?? string.Empty;
            var match = AmenityCatalog.FirstOrDefault(a =>
                string.Equals(a.Code, code, StringComparison.OrdinalIgnoreCase));
            if (match.Code is null)
                throw new ValidationException(
                    $"Comodidade desconhecida: \"{code}\". Códigos válidos: {ValidAmenityCodes()}.");
            result |= match.Flag;
        }
        return result;
    }

    /// <summary>
    /// Comodidades do payload validadas contra o tipo do local: código
    /// conhecido mas de outro tipo (ex.: "covered" num bar, "wifi" num
    /// estacionamento) é 400 nomeando o código e listando os do tipo.
    /// </summary>
    private static Amenities ParseAmenitiesForType(IEnumerable<string> codes, PlaceType type)
    {
        var amenities = ParseAmenities(codes);
        var incompatible = AmenityCatalog
            .Where(a => amenities.HasFlag(a.Flag) && !AmenitiesByType[type].HasFlag(a.Flag))
            .Select(a => a.Code)
            .ToList();
        if (incompatible.Count > 0)
            throw new ValidationException(
                $"Comodidade incompatível com {PlaceTypeLabel(type)}: " +
                $"\"{string.Join("\", \"", incompatible)}\". " +
                $"Códigos válidos para este tipo: {ValidAmenityCodesFor(type)}.");
        return amenities;
    }

    /// <summary>Filtro da busca: "covered,pix" exige as duas (lógica E).</summary>
    private static Amenities ParseAmenitiesFilter(string? amenities)
    {
        if (string.IsNullOrWhiteSpace(amenities))
            return Amenities.None;
        return ParseAmenities(amenities.Split(',',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    /// <summary>Flags de volta para códigos, na ordem do catálogo.</summary>
    private static IReadOnlyList<string> AmenityCodes(Amenities amenities) =>
        AmenityCatalog.Where(a => amenities.HasFlag(a.Flag)).Select(a => a.Code).ToList();

    // ----- Ordenação da busca pública -----

    private enum SortMode { Default, Distance, PriceAsc, PriceDesc, Name, Rating }

    /// <summary>Grupo do tipo na ordenação por preço da busca "todos".</summary>
    private static int PriceSortTypeRank(PlaceType type) => type switch
    {
        PlaceType.BeachKiosk => 1,
        PlaceType.Bar => 2,
        PlaceType.Pizzeria => 3,
        PlaceType.Cafe => 4,
        PlaceType.BeautyStudio => 5,
        PlaceType.IceCreamShop => 6,
        PlaceType.Bakery => 7,
        PlaceType.Perfumery => 8,
        PlaceType.Steakhouse => 9,
        _ => 0,
    };

    /// <summary>
    /// Chave de preço crescente dentro do grupo do tipo: primeira hora no
    /// estacionamento, faixa nos demais tipos (sem faixa vai por último).
    /// Primeira hora zerada é preço DESCONHECIDO (cadastro sem fonte do
    /// dado), não grátis: vai por último nos dois sentidos, igual à
    /// faixa ausente.
    /// </summary>
    private static double PriceSortKeyAsc(ParkingLot lot) =>
        lot.Type == PlaceType.Parking
            ? lot.PriceTable!.FirstHour > 0 ? (double)lot.PriceTable.FirstHour : double.MaxValue
            : lot.PriceLevel ?? double.MaxValue;

    /// <summary>Chave de preço decrescente; desconhecido continua por último.</summary>
    private static double PriceSortKeyDesc(ParkingLot lot) =>
        lot.Type == PlaceType.Parking
            ? lot.PriceTable!.FirstHour > 0 ? (double)lot.PriceTable.FirstHour : double.MinValue
            : lot.PriceLevel ?? double.MinValue;

    private static SortMode ParseSort(string? sort)
    {
        if (string.IsNullOrWhiteSpace(sort))
            return SortMode.Default;
        return sort.Trim() switch
        {
            "distance" => SortMode.Distance,
            "priceAsc" => SortMode.PriceAsc,
            "priceDesc" => SortMode.PriceDesc,
            "name" => SortMode.Name,
            "rating" => SortMode.Rating,
            _ => throw new ValidationException(
                $"Ordenação desconhecida: \"{sort.Trim()}\". " +
                "Valores válidos: distance, priceAsc, priceDesc, name, rating."),
        };
    }
}
