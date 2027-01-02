using Microsoft.Extensions.Logging;
using Parking.Application.Common;
using Parking.Application.Dtos;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;

namespace Parking.Application.Services;

/// <summary>
/// Administração da Maré (/admin-api): fila de aprovação de locais,
/// edição de qualquer local (dados + galeria, com auditoria),
/// suspensão/reativação, fila de solicitações de acesso de dono,
/// usuários e bloqueio. Quem é admin vem só da configuração do servidor
/// (<see cref="AdminOptions"/>, seção Admin do appsettings / variáveis
/// Admin__Emails__0...): o servidor é a autoridade e responde 403 para
/// qualquer outra conta — inclusive o dono tentando aprovar o próprio
/// local ou a própria solicitação de dono.
///
/// Decisão sobre local (aprovar/recusar/suspender) e sobre solicitação
/// de dono (aprovar/recusar) avisa a conta por e-mail via
/// <see cref="IEmailSender"/>; sem SMTP nada quebra (em Development o
/// aviso sai no console da API) e falha de envio não desfaz a decisão.
///
/// O botão "Aprovar todos" (places/approve-all e
/// owner-requests/approve-all) aprova a fila pending em massa com o
/// mesmo aviso individual por item — ver
/// <see cref="ApproveAllPlacesAsync"/>.
/// </summary>
public class AdminService(
    IUserRepository users,
    IParkingLotRepository parkingLots,
    ICouponRepository coupons,
    IReviewRepository reviews,
    IPointsRepository points,
    IReservationRepository reservations,
    ParkingLotService parkingLotService,
    AccountService accountService,
    NotificationService notificationService,
    IEmailSender emailSender,
    IPasswordResetTokenRepository resetTokens,
    IClientPaymentRepository clientPayments,
    AppOptions appOptions,
    AdminOptions adminOptions,
    TimeProvider timeProvider,
    ILogger<AdminService> logger)
{
    /// <summary>
    /// Teto de aprovações por chamada do "Aprovar todos": fila maior que
    /// isso aprova os mais antigos e o restante fica para a próxima
    /// chamada (remainingCount diz quantos). O teto segura o tempo da
    /// requisição — cada aprovação grava e avisa (central/SignalR/push
    /// + e-mail) individualmente, igual à aprovação um a um.
    /// </summary>
    private const int ApproveAllLimit = 200;

    /// <summary>True se o e-mail está na lista de administradores do servidor.</summary>
    public bool IsAdmin(string? email) => adminOptions.IsAdmin(email);

    /// <summary>
    /// Garante que a conta do JWT é administradora; senão 403. A conta é
    /// relida do banco (token de conta excluída/bloqueada não administra).
    /// </summary>
    public async Task<User> RequireAdminAsync(Guid userId,
        CancellationToken cancellationToken = default)
    {
        var user = await users.GetByIdAsync(userId, cancellationToken);
        if (user is null || user.IsBlocked || !adminOptions.IsAdmin(user.Email))
            throw new ForbiddenException(
                "Esta área é só para a administração da Maré.");
        return user;
    }

    public async Task<AdminSummaryResponse> SummaryAsync(Guid adminId,
        CancellationToken cancellationToken = default)
    {
        await RequireAdminAsync(adminId, cancellationToken);
        var byStatus = await parkingLots.CountByApprovalStatusAsync(cancellationToken);
        var (claimed, redeemed) = await coupons.TotalsAsync(cancellationToken);
        return new AdminSummaryResponse(
            await users.CountAllAsync(cancellationToken),
            new AdminPlacesByStatusResponse(
                byStatus.GetValueOrDefault(PlaceApprovalStatus.Pending),
                byStatus.GetValueOrDefault(PlaceApprovalStatus.Approved),
                byStatus.GetValueOrDefault(PlaceApprovalStatus.Rejected),
                byStatus.GetValueOrDefault(PlaceApprovalStatus.Suspended)),
            claimed, redeemed,
            await users.CountPendingOwnerRequestsAsync(cancellationToken),
            await points.TotalInCirculationAsync(cancellationToken),
            await reservations.CountPendingAsync(
                timeProvider.GetUtcNow().UtcDateTime, cancellationToken));
    }

    public async Task<IReadOnlyList<AdminPlaceResponse>> ListPlacesAsync(Guid adminId,
        string? status, string? search, CancellationToken cancellationToken = default)
    {
        await RequireAdminAsync(adminId, cancellationToken);
        var lots = await parkingLots.ListForAdminAsync(
            ParseStatus(status), search, cancellationToken);
        var result = new List<AdminPlaceResponse>(lots.Count);
        foreach (var lot in lots)
            result.Add(await ToAdminPlaceAsync(lot, cancellationToken));
        return result;
    }

    public async Task<AdminPlaceResponse> GetPlaceAsync(Guid adminId, Guid id,
        CancellationToken cancellationToken = default)
    {
        await RequireAdminAsync(adminId, cancellationToken);
        return await ToAdminPlaceAsync(
            await GetPlaceOrThrowAsync(id, cancellationToken), cancellationToken);
    }

    /// <summary>Aprova o local: entra no ar com selo "Local verificado".</summary>
    public async Task<AdminPlaceResponse> ApproveAsync(Guid adminId, Guid id,
        CancellationToken cancellationToken = default)
    {
        await RequireAdminAsync(adminId, cancellationToken);
        var lot = await GetPlaceOrThrowAsync(id, cancellationToken);
        lot.Approve(NowUtc());
        await parkingLots.SaveChangesAsync(cancellationToken);
        await NotifyOwnerAsync(lot, "approved",
            NotificationService.TypePlaceApproved, reason: null, cancellationToken);
        return await ToAdminPlaceAsync(lot, cancellationToken);
    }

    /// <summary>Recusa com motivo obrigatório; dono corrige e reenvia.</summary>
    public async Task<AdminPlaceResponse> RejectAsync(Guid adminId, Guid id,
        AdminReasonRequest request, CancellationToken cancellationToken = default)
    {
        await RequireAdminAsync(adminId, cancellationToken);
        var reason = request.Reason?.Trim();
        if (string.IsNullOrWhiteSpace(reason))
            throw new ValidationException(
                "Informe o motivo da recusa para o dono saber o que corrigir.");
        if (reason.Length > 500)
            throw new ValidationException("O motivo deve ter no máximo 500 caracteres.");
        var lot = await GetPlaceOrThrowAsync(id, cancellationToken);
        lot.Reject(reason, NowUtc());
        await parkingLots.SaveChangesAsync(cancellationToken);
        await NotifyOwnerAsync(lot, "rejected",
            NotificationService.TypePlaceRejected, reason, cancellationToken);
        return await ToAdminPlaceAsync(lot, cancellationToken);
    }

    /// <summary>Suspende um local aprovado (some do público; motivo opcional).</summary>
    public async Task<AdminPlaceResponse> SuspendAsync(Guid adminId, Guid id,
        AdminReasonRequest request, CancellationToken cancellationToken = default)
    {
        await RequireAdminAsync(adminId, cancellationToken);
        var reason = string.IsNullOrWhiteSpace(request.Reason)
            ? null : request.Reason.Trim();
        if (reason is { Length: > 500 })
            throw new ValidationException("O motivo deve ter no máximo 500 caracteres.");
        var lot = await GetPlaceOrThrowAsync(id, cancellationToken);
        lot.Suspend(reason, NowUtc());
        await parkingLots.SaveChangesAsync(cancellationToken);
        await NotifyOwnerAsync(lot, "suspended",
            NotificationService.TypePlaceSuspended, reason, cancellationToken);
        return await ToAdminPlaceAsync(lot, cancellationToken);
    }

    /// <summary>Reativa um local suspenso (volta ao ar).</summary>
    public async Task<AdminPlaceResponse> ReactivateAsync(Guid adminId, Guid id,
        CancellationToken cancellationToken = default)
    {
        await RequireAdminAsync(adminId, cancellationToken);
        var lot = await GetPlaceOrThrowAsync(id, cancellationToken);
        lot.Reactivate(NowUtc());
        await parkingLots.SaveChangesAsync(cancellationToken);
        await NotifyOwnerAsync(lot, "approved",
            NotificationService.TypePlaceApproved, reason: null, cancellationToken,
            reactivated: true);
        return await ToAdminPlaceAsync(lot, cancellationToken);
    }

    /// <summary>
    /// Edita qualquer local como administração (PUT
    /// /admin-api/places/{id}): mesmo payload e mesmas validações da
    /// edição do dono (tipo imutável, comodidades por tipo, horários,
    /// preço/vagas desconhecidos), reaproveitando o núcleo do
    /// ParkingLotService. Não muda o dono, não muda o status de
    /// aprovação (aprovado continua no ar, pending continua na fila) e
    /// não gera aviso de local novo nem de decisão. Fica auditoria no
    /// log (admin, local, dono, quando). Cardápio, cupons, eventos,
    /// câmeras e reservas de terceiros não são editáveis por aqui —
    /// só os dados do local e a galeria de fotos.
    /// </summary>
    public async Task<AdminPlaceResponse> UpdatePlaceAsync(Guid adminId, Guid id,
        UpsertParkingLotRequest request, CancellationToken cancellationToken = default)
    {
        var admin = await RequireAdminAsync(adminId, cancellationToken);
        var lot = await GetPlaceOrThrowAsync(id, cancellationToken);
        var ownerId = lot.OwnerId;
        var approvalStatus = lot.ApprovalStatus;
        await parkingLotService.UpdateLotAsync(lot, request, cancellationToken);
        logger.LogInformation(
            "Local editado pela administração: admin {AdminId} " +
            "({AdminEmail}) editou o local {PlaceId} ({PlaceName}) do " +
            "dono {OwnerId} em {ChangedAtUtc:O}; dono e status de " +
            "aprovação ({ApprovalStatus}) inalterados.",
            admin.Id, admin.Email, lot.Id, lot.Name, ownerId, NowUtc(),
            approvalStatus);
        return await ToAdminPlaceAsync(lot, cancellationToken);
    }

    /// <summary>
    /// Transfere qualquer local para outra conta dona existente,
    /// pelo e-mail (POST /admin-api/places/{id}/transfer). Mesmas
    /// validações, auditoria e aviso ao novo dono da transferência
    /// pelo dono atual; status de aprovação inalterado. Só admin.
    /// </summary>
    public async Task<TransferPlaceResponse> TransferPlaceAsync(Guid adminId,
        Guid id, TransferPlaceRequest request,
        CancellationToken cancellationToken = default)
    {
        var admin = await RequireAdminAsync(adminId, cancellationToken);
        var lot = await GetPlaceOrThrowAsync(id, cancellationToken);
        return await parkingLotService.TransferLotAsync(
            admin, lot, request, byAdmin: true, cancellationToken);
    }

    /// <summary>
    /// Galeria de qualquer local como administração: adiciona fotos
    /// (POST /admin-api/places/{id}/photos), mesmas regras do dono
    /// (até 8, JPEG/PNG/WebP de até 5 MB, tudo-ou-nada). Auditoria
    /// no log como na edição.
    /// </summary>
    public async Task<AdminPlaceResponse> UploadPlacePhotosAsync(Guid adminId, Guid id,
        IReadOnlyList<ParkingLotService.PhotoUpload> files,
        CancellationToken cancellationToken = default)
    {
        var admin = await RequireAdminAsync(adminId, cancellationToken);
        var lot = await GetPlaceOrThrowAsync(id, cancellationToken);
        await parkingLotService.UploadPhotosForLotAsync(lot, files, cancellationToken);
        LogAdminPhotoChange(admin, lot, "adicionou fotos à galeria de");
        return await ToAdminPlaceAsync(lot, cancellationToken);
    }

    /// <summary>Remove uma foto da galeria de qualquer local (admin).</summary>
    public async Task<AdminPlaceResponse> DeletePlacePhotoAsync(Guid adminId, Guid id,
        Guid photoId, CancellationToken cancellationToken = default)
    {
        var admin = await RequireAdminAsync(adminId, cancellationToken);
        var lot = await GetPlaceOrThrowAsync(id, cancellationToken);
        await parkingLotService.DeletePhotoForLotAsync(lot, photoId, cancellationToken);
        LogAdminPhotoChange(admin, lot, "removeu uma foto da galeria de");
        return await ToAdminPlaceAsync(lot, cancellationToken);
    }

    /// <summary>Reordena a galeria de qualquer local (admin; primeira = capa).</summary>
    public async Task<AdminPlaceResponse> ReorderPlacePhotosAsync(Guid adminId, Guid id,
        IReadOnlyList<Guid> photoIds, CancellationToken cancellationToken = default)
    {
        var admin = await RequireAdminAsync(adminId, cancellationToken);
        var lot = await GetPlaceOrThrowAsync(id, cancellationToken);
        await parkingLotService.ReorderPhotosForLotAsync(lot, photoIds, cancellationToken);
        LogAdminPhotoChange(admin, lot, "reordenou a galeria de");
        return await ToAdminPlaceAsync(lot, cancellationToken);
    }

    /// <summary>Atalho legado de capa em qualquer local (admin): envia/substitui a capa.</summary>
    public async Task<AdminPlaceResponse> UploadPlacePhotoAsync(Guid adminId, Guid id,
        Stream content, string? fileName, string? contentType, long length,
        CancellationToken cancellationToken = default)
    {
        var admin = await RequireAdminAsync(adminId, cancellationToken);
        var lot = await GetPlaceOrThrowAsync(id, cancellationToken);
        await parkingLotService.UploadPhotoForLotAsync(lot, content, fileName,
            contentType, length, cancellationToken);
        LogAdminPhotoChange(admin, lot, "trocou a foto de capa de");
        return await ToAdminPlaceAsync(lot, cancellationToken);
    }

    /// <summary>Atalho legado de capa em qualquer local (admin): remove a capa.</summary>
    public async Task<AdminPlaceResponse> RemovePlacePhotoAsync(Guid adminId, Guid id,
        CancellationToken cancellationToken = default)
    {
        var admin = await RequireAdminAsync(adminId, cancellationToken);
        var lot = await GetPlaceOrThrowAsync(id, cancellationToken);
        await parkingLotService.RemovePhotoForLotAsync(lot, cancellationToken);
        LogAdminPhotoChange(admin, lot, "removeu a foto de capa de");
        return await ToAdminPlaceAsync(lot, cancellationToken);
    }

    private void LogAdminPhotoChange(User admin, ParkingLot lot, string action) =>
        logger.LogInformation(
            "Galeria editada pela administração: admin {AdminId} " +
            "({AdminEmail}) {Action} o local {PlaceId} ({PlaceName}) " +
            "do dono {OwnerId} em {ChangedAtUtc:O}.",
            admin.Id, admin.Email, action, lot.Id, lot.Name, lot.OwnerId,
            NowUtc());

    /// <summary>
    /// "Aprovar todos" da fila de locais (POST
    /// /admin-api/places/approve-all): aprova os locais pending ativos
    /// mais antigos, até <see cref="ApproveAllLimit"/> por chamada.
    /// Só pending é tocado — approved/rejected/suspended e local
    /// desativado pelo dono ficam intactos, como na fila. Cada local
    /// aprovado gera o mesmo aviso da aprovação individual (central de
    /// alertas + SignalR/push via NotificationService e e-mail via
    /// IEmailSender).
    ///
    /// Isolamento de falha: cada item é carregado rastreado por id,
    /// aprovado e gravado sozinho. Exceção ao carregar/gravar um item
    /// não derruba os demais — loga com o id, limpa o rastreamento
    /// (para a gravação recusada não envenenar o item seguinte), o item
    /// continua pending e entra em failedCount. Falha só no aviso,
    /// depois da gravação, não desfaz a aprovação nem conta como falha:
    /// é logada e o lote segue (o outro canal do aviso ainda é tentado).
    /// Item que deixou de estar pending entre a listagem e a sua vez
    /// (outra decisão simultânea) é pulado sem contar como falha.
    /// remainingCount é recontado ao fim: inclui os que falharam e os
    /// que ficaram além do teto. Fila vazia responde 200 com contadores
    /// zerados, sem erro. Fica registro de auditoria no log (quem
    /// aprovou em massa, quantos, quando), no padrão da exclusão de
    /// usuário.
    /// </summary>
    public async Task<AdminApproveAllResponse> ApproveAllPlacesAsync(
        Guid adminId, CancellationToken cancellationToken = default)
    {
        var admin = await RequireAdminAsync(adminId, cancellationToken);
        var ids = await parkingLots.ListPendingPlaceIdsForAdminAsync(
            ApproveAllLimit, cancellationToken);
        var approvedCount = 0;
        var failedCount = 0;
        foreach (var id in ids)
        {
            try
            {
                var lot = await parkingLots.GetForAdminApprovalAsync(
                    id, cancellationToken);
                if (lot is null
                    || lot.ApprovalStatus != PlaceApprovalStatus.Pending)
                {
                    logger.LogInformation(
                        "Aprovação em massa de locais: local {PlaceId} não " +
                        "está mais pending ativo e foi pulado.", id);
                    continue;
                }
                lot.Approve(NowUtc());
                await parkingLots.SaveChangesAsync(cancellationToken);
                approvedCount++;
                await NotifyPlaceApprovedBestEffortAsync(lot, cancellationToken);
            }
            catch (Exception exception)
                when (!cancellationToken.IsCancellationRequested)
            {
                failedCount++;
                logger.LogError(exception,
                    "Aprovação em massa de locais: falha ao aprovar o " +
                    "local {PlaceId}; ele continua na fila.", id);
            }
            finally
            {
                // Tracker limpo a cada item: gravação recusada não é
                // tentada de novo no próximo e o contexto não acumula a
                // fila inteira.
                parkingLots.ClearChangeTracker();
            }
        }

        var byStatus = await parkingLots.CountByApprovalStatusAsync(
            cancellationToken);
        var remainingCount = byStatus.GetValueOrDefault(
            PlaceApprovalStatus.Pending);
        logger.LogInformation(
            "Aprovação em massa de locais: admin {AdminId} ({AdminEmail}) " +
            "aprovou {ApprovedCount} local(is) em {ApprovedAtUtc:O}; " +
            "{FailedCount} falha(s), {RemainingCount} ainda na fila.",
            admin.Id, admin.Email, approvedCount, NowUtc(),
            failedCount, remainingCount);
        return new AdminApproveAllResponse(
            approvedCount, failedCount, remainingCount,
            ApproveAllMessage(approvedCount, failedCount, remainingCount,
                approvedSingular: "1 local aprovado.",
                approvedPlural: "{0} locais aprovados.",
                noneApproved: "Nenhum local foi aprovado.",
                emptyQueue: "Nenhum local aguardando aprovação.",
                failedSingular:
                    "1 não pôde ser aprovado e continua na fila.",
                failedPlural:
                    "{0} não puderam ser aprovados e continuam na fila.",
                remainingSingular:
                    "Resta 1 local aguardando aprovação — " +
                    "aprove novamente para continuar.",
                remainingPlural:
                    "Restam {0} locais aguardando aprovação — " +
                    "aprove novamente para continuar."));
    }

    /// <summary>
    /// Fila de solicitações de acesso de dono: status omitido é a fila
    /// pending (mais antigas primeiro); "approved"/"rejected" mostram o
    /// histórico de decisões. Valor fora da lista é 400.
    /// </summary>
    public async Task<IReadOnlyList<AdminOwnerRequestResponse>> ListOwnerRequestsAsync(
        Guid adminId, string? status, CancellationToken cancellationToken = default)
    {
        await RequireAdminAsync(adminId, cancellationToken);
        var requests = await users.ListOwnerRequestsAsync(
            ParseOwnerRequestStatus(status), cancellationToken);
        return requests.Select(ToAdminOwnerRequest).ToList();
    }

    /// <summary>
    /// Aprova o acesso de dono: a conta passa a poder cadastrar locais.
    /// Só de pending (senão 400); conta inexistente ou sem solicitação é
    /// 404. Avisa o solicitante por e-mail.
    /// </summary>
    public async Task<AdminOwnerRequestResponse> ApproveOwnerRequestAsync(
        Guid adminId, Guid userId, CancellationToken cancellationToken = default)
    {
        await RequireAdminAsync(adminId, cancellationToken);
        var user = await GetOwnerRequestOrThrowAsync(userId, cancellationToken);
        RequirePendingOwnerRequest(user);
        user.ApproveOwnerAccess(NowUtc());
        await users.SaveChangesAsync(cancellationToken);
        // Central de alertas + e-mail (os dois canais da decisão).
        await notificationService.NotifyOwnerRequestDecisionAsync(
            user, approved: true, reason: null, cancellationToken);
        await emailSender.SendOwnerRequestDecisionAsync(
            user.Email, user.Name,
            user.OwnerRequestEstablishmentName ?? string.Empty,
            "approved", reason: null, cancellationToken);
        return ToAdminOwnerRequest(user);
    }

    /// <summary>
    /// Recusa o acesso de dono com motivo obrigatório (sem motivo é 400);
    /// a conta pode corrigir e reenviar pela área da conta. Só de pending
    /// (senão 400); conta inexistente ou sem solicitação é 404. Avisa o
    /// solicitante por e-mail, com o motivo.
    /// </summary>
    public async Task<AdminOwnerRequestResponse> RejectOwnerRequestAsync(
        Guid adminId, Guid userId, AdminReasonRequest request,
        CancellationToken cancellationToken = default)
    {
        await RequireAdminAsync(adminId, cancellationToken);
        var reason = request.Reason?.Trim();
        if (string.IsNullOrWhiteSpace(reason))
            throw new ValidationException(
                "Informe o motivo da recusa para o solicitante saber o que ajustar.");
        if (reason.Length > 500)
            throw new ValidationException("O motivo deve ter no máximo 500 caracteres.");
        var user = await GetOwnerRequestOrThrowAsync(userId, cancellationToken);
        RequirePendingOwnerRequest(user);
        user.RejectOwnerAccess(reason, NowUtc());
        await users.SaveChangesAsync(cancellationToken);
        await notificationService.NotifyOwnerRequestDecisionAsync(
            user, approved: false, reason, cancellationToken);
        await emailSender.SendOwnerRequestDecisionAsync(
            user.Email, user.Name,
            user.OwnerRequestEstablishmentName ?? string.Empty,
            "rejected", reason, cancellationToken);
        return ToAdminOwnerRequest(user);
    }

    /// <summary>
    /// "Aprovar todos" da fila de solicitações de dono (POST
    /// /admin-api/owner-requests/approve-all): aprova as solicitações
    /// pending mais antigas, até <see cref="ApproveAllLimit"/> por
    /// chamada. Só pending com solicitação de fato é tocado —
    /// none/approved/rejected ficam intactos. Cada conta aprovada gera
    /// o mesmo aviso da aprovação individual (central de alertas +
    /// SignalR/push via NotificationService e e-mail via
    /// IEmailSender). Isolamento de falha, remainingCount recontado,
    /// fila vazia sem erro e auditoria em log seguem o mesmo desenho de
    /// <see cref="ApproveAllPlacesAsync"/>.
    /// </summary>
    public async Task<AdminApproveAllResponse> ApproveAllOwnerRequestsAsync(
        Guid adminId, CancellationToken cancellationToken = default)
    {
        var admin = await RequireAdminAsync(adminId, cancellationToken);
        var ids = await users.ListPendingOwnerRequestIdsAsync(
            ApproveAllLimit, cancellationToken);
        var approvedCount = 0;
        var failedCount = 0;
        foreach (var id in ids)
        {
            try
            {
                var user = await users.GetByIdAsync(id, cancellationToken);
                if (user is null
                    || user.OwnerAccessStatus != OwnerAccessStatus.Pending
                    || user.OwnerRequestedAtUtc is null)
                {
                    logger.LogInformation(
                        "Aprovação em massa de donos: solicitação da conta " +
                        "{UserId} não está mais pending e foi pulada.", id);
                    continue;
                }
                user.ApproveOwnerAccess(NowUtc());
                await users.SaveChangesAsync(cancellationToken);
                approvedCount++;
                await NotifyOwnerRequestApprovedBestEffortAsync(
                    user, cancellationToken);
            }
            catch (Exception exception)
                when (!cancellationToken.IsCancellationRequested)
            {
                failedCount++;
                logger.LogError(exception,
                    "Aprovação em massa de donos: falha ao aprovar a " +
                    "solicitação da conta {UserId}; ela continua na fila.",
                    id);
            }
            finally
            {
                users.ClearChangeTracker();
            }
        }

        var remainingCount = await users.CountOwnerRequestsAsync(
            OwnerAccessStatus.Pending, cancellationToken);
        logger.LogInformation(
            "Aprovação em massa de donos: admin {AdminId} ({AdminEmail}) " +
            "aprovou {ApprovedCount} solicitação(ões) de dono em " +
            "{ApprovedAtUtc:O}; {FailedCount} falha(s), " +
            "{RemainingCount} ainda na fila.",
            admin.Id, admin.Email, approvedCount, NowUtc(),
            failedCount, remainingCount);
        return new AdminApproveAllResponse(
            approvedCount, failedCount, remainingCount,
            ApproveAllMessage(approvedCount, failedCount, remainingCount,
                approvedSingular: "1 solicitação de dono aprovada.",
                approvedPlural: "{0} solicitações de dono aprovadas.",
                noneApproved: "Nenhuma solicitação de dono foi aprovada.",
                emptyQueue:
                    "Nenhuma solicitação de dono aguardando aprovação.",
                failedSingular:
                    "1 não pôde ser aprovada e continua na fila.",
                failedPlural:
                    "{0} não puderam ser aprovadas e continuam na fila.",
                remainingSingular:
                    "Resta 1 solicitação de dono aguardando aprovação — " +
                    "aprove novamente para continuar.",
                remainingPlural:
                    "Restam {0} solicitações de dono aguardando " +
                    "aprovação — aprove novamente para continuar."));
    }

    public async Task<IReadOnlyList<AdminUserResponse>> ListUsersAsync(Guid adminId,
        string? search, CancellationToken cancellationToken = default)
    {
        await RequireAdminAsync(adminId, cancellationToken);
        var found = await users.ListForAdminAsync(search, cancellationToken);
        var result = new List<AdminUserResponse>(found.Count);
        foreach (var user in found)
            result.Add(await ToAdminUserAsync(user, cancellationToken));
        return result;
    }

    /// <summary>
    /// Bloqueia a conta: não loga mais e token já emitido é recusado.
    /// Cupons já pegos continuam validáveis pelo código num local
    /// aprovado (o código é do aparelho/conta, quem valida é o dono do
    /// local) e avaliações já feitas permanecem; o que para é entrar,
    /// gerenciar locais e agir logado. Administrador não pode ser
    /// bloqueado por aqui (tire o e-mail da configuração do servidor).
    /// </summary>
    public async Task<AdminUserResponse> BlockUserAsync(Guid adminId, Guid id,
        CancellationToken cancellationToken = default)
    {
        await RequireAdminAsync(adminId, cancellationToken);
        var user = await GetUserOrThrowAsync(id, cancellationToken);
        if (adminOptions.IsAdmin(user.Email))
            throw new ValidationException(
                "Conta administradora não pode ser bloqueada pelo painel. " +
                "Remova o e-mail da configuração Admin do servidor.");
        user.Block(NowUtc());
        await users.SaveChangesAsync(cancellationToken);
        return await ToAdminUserAsync(user, cancellationToken);
    }

    public async Task<AdminUserResponse> UnblockUserAsync(Guid adminId, Guid id,
        CancellationToken cancellationToken = default)
    {
        await RequireAdminAsync(adminId, cancellationToken);
        var user = await GetUserOrThrowAsync(id, cancellationToken);
        user.Unblock();
        await users.SaveChangesAsync(cancellationToken);
        return await ToAdminUserAsync(user, cancellationToken);
    }

    /// <summary>
    /// Exclui a conta de um usuário pela administração
    /// (POST /admin-api/users/{id}/delete) — irreversível; para abuso
    /// do dia a dia, bloquear continua sendo a ferramenta reversível.
    /// Travas no servidor: só admin (403; anônimo nem chega aqui, é
    /// 401), conta inexistente é 404, o admin não exclui a si mesmo
    /// nem outra conta administradora (e-mail na lista Admin:Emails) e
    /// o e-mail de confirmação digitado precisa bater com o da conta
    /// (sem diferenciar maiúsculas), senão nada é apagado.
    ///
    /// Os efeitos são exatamente os da exclusão pela própria pessoa —
    /// mesmo núcleo (<see cref="AccountService.DeleteUserAndDataAsync(User, CancellationToken)"/>):
    /// locais e filhos apagados (arquivos de foto fora do disco),
    /// favoritos/avisos somem, cupons pegos em locais de terceiros
    /// desvinculados e ainda validáveis, avaliações em locais de
    /// terceiros anonimizadas como "Visitante" mantendo a nota, tokens
    /// de recuperação apagados, e-mail livre para cadastro novo sem
    /// herdar dados. Token JWT já emitido da conta excluída não acha
    /// mais a conta no banco e é recusado nas rotas autenticadas.
    /// Fica registro de auditoria no log do servidor (quem excluiu,
    /// quem foi excluído, quando e quantos locais).
    /// </summary>
    public async Task<MessageResponse> DeleteUserAsync(Guid adminId, Guid id,
        AdminDeleteUserRequest request, CancellationToken cancellationToken = default)
    {
        var admin = await RequireAdminAsync(adminId, cancellationToken);
        var user = await GetUserOrThrowAsync(id, cancellationToken);
        if (user.Id == admin.Id)
            throw new ValidationException(
                "Você não pode excluir a própria conta pelo painel. " +
                "Para encerrar a sua conta, use a área da conta.");
        if (adminOptions.IsAdmin(user.Email))
            throw new ValidationException(
                "Conta administradora não pode ser excluída pelo painel. " +
                "Remova o e-mail da configuração Admin do servidor antes.");
        var confirmEmail = request.ConfirmEmail?.Trim();
        if (string.IsNullOrWhiteSpace(confirmEmail)
            || !string.Equals(confirmEmail, user.Email,
                StringComparison.OrdinalIgnoreCase))
            throw new ValidationException(
                "O e-mail de confirmação não confere com o e-mail da conta. " +
                "Nada foi excluído.");

        var deletedUserId = user.Id;
        var deletedEmail = user.Email;
        var placesDeleted = await accountService.DeleteUserAndDataAsync(
            user, cancellationToken);

        logger.LogInformation(
            "Conta excluída pela administração: admin {AdminId} ({AdminEmail}) " +
            "excluiu o usuário {DeletedUserId} ({DeletedEmail}) em {DeletedAtUtc:O}; " +
            "{PlacesDeleted} local(is) apagado(s) junto.",
            admin.Id, admin.Email, deletedUserId, deletedEmail,
            NowUtc(), placesDeleted);

        return new MessageResponse(
            $"Conta de {deletedEmail} excluída. Os dados dela foram apagados da Maré.");
    }

    /// <summary>
    /// Atribui (ou troca) o plano de uma conta
    /// (PUT /admin-api/users/{id}/plan { plan, planExpiresAtUtc }):
    /// ativação manual do plano pago, sem pagamento online nesta
    /// etapa. Só administração (403; anônimo nem chega aqui, é 401),
    /// conta inexistente é 404 e código de plano inválido/ausente é
    /// 400 em português. planExpiresAtUtc omitido/null = sem validade;
    /// no passado, o plano efetivo cai para essential de imediato
    /// (jeito de encerrar plano pago). A troca vale na hora — a trava
    /// de recurso lê o plano do banco a cada operação, sem depender
    /// de token novo — e fica registrada no log do servidor
    /// (auditoria: quem trocou, de quem, de qual plano/validade para
    /// qual, quando). Devolve o usuário como na lista, com o plano
    /// gravado.
    /// </summary>
    public async Task<AdminUserResponse> UpdateUserPlanAsync(Guid adminId,
        Guid id, AdminUpdateUserPlanRequest request,
        CancellationToken cancellationToken = default)
    {
        var admin = await RequireAdminAsync(adminId, cancellationToken);
        var plan = PlanAccess.ParseCode(request.Plan)
            ?? throw new ValidationException(
                "Informe um plano válido: \"essential\" (Essencial, " +
                "grátis), \"plus\" (Plus), \"pro\" (Pro) ou " +
                "\"multi\" (Multi).");
        var user = await GetUserOrThrowAsync(id, cancellationToken);

        var previousPlan = PlanAccess.Code(user.Plan);
        var previousExpiresAtUtc = user.PlanExpiresAtUtc;
        user.SetPlan(plan, request.PlanExpiresAtUtc);
        await users.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Plano de conta alterado pela administração: admin {AdminId} " +
            "({AdminEmail}) trocou o plano do usuário {UserId} " +
            "({UserEmail}) de {PreviousPlan} (validade " +
            "{PreviousPlanExpiresAtUtc:O}) para {Plan} (validade " +
            "{PlanExpiresAtUtc:O}) em {ChangedAtUtc:O}.",
            admin.Id, admin.Email, user.Id, user.Email,
            previousPlan, previousExpiresAtUtc,
            PlanAccess.Code(user.Plan), user.PlanExpiresAtUtc, NowUtc());

        return await ToAdminUserAsync(user, cancellationToken);
    }


    public async Task<AdminPaymentsOverviewResponse> PaymentsAsync(Guid adminId,
        string? search, CancellationToken cancellationToken = default)
    {
        await RequireAdminAsync(adminId, cancellationToken);
        var now = NowUtc();
        var allPayments = await clientPayments.ListAsync(cancellationToken);
        var usersFound = await users.ListForAdminAsync(search, cancellationToken);
        var paymentUserIds = allPayments.Select(p => p.UserId).ToHashSet();
        var clients = new List<AdminPaymentClientResponse>();
        foreach (var user in usersFound.Where(u =>
            u.Plan != AccountPlan.Essential || paymentUserIds.Contains(u.Id) ||
            u.OwnerAccessStatus == OwnerAccessStatus.Approved))
        {
            var mine = allPayments.Where(p => p.UserId == user.Id).ToList();
            var open = mine.Where(p => p.Status == "pending").OrderBy(p => p.DueAtUtc).FirstOrDefault();
            var lastPaid = mine.Where(p => p.Status == "paid").OrderByDescending(p => p.PaidAtUtc).FirstOrDefault();
            var status = open is not null
                ? (open.DueAtUtc < now ? "overdue" : "pending")
                : user.Plan == AccountPlan.Essential ? "essential"
                : user.PlanExpiresAtUtc is { } exp && exp < now ? "overdue" : "paid";
            clients.Add(new AdminPaymentClientResponse(user.Id, user.Name, user.Email,
                user.AvatarUrl, PlanAccess.Code(user.Plan), OwnerAccess.AsUtc(user.PlanExpiresAtUtc),
                status, lastPaid?.Amount ?? open?.Amount, OwnerAccess.AsUtc(lastPaid?.PaidAtUtc),
                OwnerAccess.AsUtc(open?.DueAtUtc ?? user.PlanExpiresAtUtc),
                await parkingLots.CountByOwnerAsync(user.Id, cancellationToken)));
        }
        var visibleIds = clients.Select(c => c.UserId).ToHashSet();
        var payments = allPayments.Where(p => visibleIds.Contains(p.UserId))
            .Select(p => ToPayment(p, now)).ToList();
        return new AdminPaymentsOverviewResponse(
            clients.Count(c => c.PaymentStatus == "paid"),
            clients.Count(c => c.PaymentStatus == "pending"),
            clients.Count(c => c.PaymentStatus == "overdue"),
            allPayments.Where(p => p.Status == "paid" && p.PaidAtUtc is { } d && d.Year == now.Year && d.Month == now.Month).Sum(p => p.Amount),
            allPayments.Where(p => p.Status == "pending").Sum(p => p.Amount),
            clients.OrderBy(c => c.PaymentStatus == "overdue" ? 0 : c.PaymentStatus == "pending" ? 1 : 2)
                .ThenBy(c => c.NextDueAtUtc).ToList(), payments);
    }

    public async Task<AdminPaymentResponse> CreatePaymentAsync(Guid adminId, Guid userId,
        AdminPaymentRequest request, CancellationToken cancellationToken = default)
    {
        var admin = await RequireAdminAsync(adminId, cancellationToken);
        var user = await GetUserOrThrowAsync(userId, cancellationToken);
        var plan = PlanAccess.ParseCode(request.Plan)
            ?? throw new ValidationException("Informe um plano válido.");
        if (plan == AccountPlan.Essential)
            throw new ValidationException("Pagamento é para plano Plus, Pro ou Multi.");
        if (request.Amount <= 0 || request.Amount > 100000)
            throw new ValidationException("Informe um valor válido.");
        var months = Math.Clamp(request.Months ?? 1, 1, 24);
        var paid = string.Equals(request.Status, "paid", StringComparison.OrdinalIgnoreCase);
        var now = NowUtc();
        var due = AsUtc(request.DueAtUtc) ?? now;
        DateTime? paidAt = paid ? AsUtc(request.PaidAtUtc) ?? now : null;
        var method = string.IsNullOrWhiteSpace(request.Method) ? "pix" : request.Method.Trim().ToLowerInvariant();
        if (method.Length > 30) throw new ValidationException("Método muito longo.");
        var payment = ClientPayment.Create(user.Id, plan, request.Amount, method, paid,
            due, paidAt, months, TrimOrNull(request.Reference, 160),
            TrimOrNull(request.Notes, 500), admin.Id, now);
        clientPayments.Add(payment);
        if (paid) RenewPlan(user, plan, months, paidAt!.Value);
        await clientPayments.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Pagamento {Status} registrado pela administração: admin {AdminId}, usuário {UserId}, plano {Plan}, valor {Amount}.",
            payment.Status, admin.Id, user.Id, PlanAccess.Code(plan), request.Amount);
        return ToPayment(payment, now, user);
    }

    public async Task<AdminPaymentResponse> MarkPaymentPaidAsync(Guid adminId, Guid paymentId,
        AdminMarkPaymentPaidRequest request, CancellationToken cancellationToken = default)
    {
        await RequireAdminAsync(adminId, cancellationToken);
        var payment = await clientPayments.GetByIdAsync(paymentId, cancellationToken)
            ?? throw new NotFoundException("Pagamento não encontrado.");
        if (payment.Status == "paid") return ToPayment(payment, NowUtc());
        if (payment.Status == "cancelled")
            throw new ValidationException("Pagamento cancelado não pode ser marcado como pago.");
        var now = NowUtc(); var paidAt = AsUtc(request.PaidAtUtc) ?? now;
        var months = Math.Clamp(request.Months ?? payment.Months, 1, 24);
        payment.MarkPaid(paidAt, now);
        var user = payment.User ?? await GetUserOrThrowAsync(payment.UserId, cancellationToken);
        RenewPlan(user, payment.Plan, months, paidAt);
        await clientPayments.SaveChangesAsync(cancellationToken);
        return ToPayment(payment, now, user);
    }

    public async Task<AdminPaymentResponse> CancelPaymentAsync(Guid adminId, Guid paymentId,
        CancellationToken cancellationToken = default)
    {
        await RequireAdminAsync(adminId, cancellationToken);
        var payment = await clientPayments.GetByIdAsync(paymentId, cancellationToken)
            ?? throw new NotFoundException("Pagamento não encontrado.");
        if (payment.Status == "paid")
            throw new ValidationException("Pagamento já pago não pode ser cancelado aqui.");
        payment.Cancel(NowUtc());
        await clientPayments.SaveChangesAsync(cancellationToken);
        return ToPayment(payment, NowUtc());
    }

    private static void RenewPlan(User user, AccountPlan plan, int months, DateTime paidAtUtc)
    {
        var baseDate = user.Plan == plan && user.PlanExpiresAtUtc is { } exp && exp > paidAtUtc
            ? exp : paidAtUtc;
        user.SetPlan(plan, baseDate.AddMonths(months));
    }
    private static DateTime? AsUtc(DateTime? value) => value is { } d
        ? DateTime.SpecifyKind(d.Kind == DateTimeKind.Local ? d.ToUniversalTime() : d, DateTimeKind.Utc) : null;
    private static string? TrimOrNull(string? value, int max)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed)) return null;
        if (trimmed.Length > max) throw new ValidationException($"Texto deve ter no máximo {max} caracteres.");
        return trimmed;
    }
    private static AdminPaymentResponse ToPayment(ClientPayment p, DateTime now, User? user = null)
    {
        var owner = user ?? p.User;
        var status = p.Status == "pending" && p.DueAtUtc < now ? "overdue" : p.Status;
        return new AdminPaymentResponse(p.Id, p.UserId, owner?.Name ?? "", owner?.Email ?? "",
            PlanAccess.Code(p.Plan), p.Amount, p.Method, status,
            OwnerAccess.AsUtc(p.DueAtUtc)!.Value, OwnerAccess.AsUtc(p.PaidAtUtc),
            p.Months, p.Reference, p.Notes, OwnerAccess.AsUtc(p.CreatedAtUtc)!.Value);
    }

    /// <summary>
    /// Gera um link de redefinição de senha para a conta (uso único,
    /// 1 hora, só o hash no banco — mesmo token do "esqueci minha
    /// senha"). Serve quando o e-mail de recuperação não chega (sem
    /// SMTP em produção): o admin copia o link do painel e entrega à
    /// pessoa por um canal dela. Gerar um novo invalida os anteriores
    /// pendentes. Auditoria em log sem o token.
    /// </summary>
    public async Task<AdminPasswordResetLinkResponse>
        GeneratePasswordResetLinkAsync(Guid adminId, Guid id,
            CancellationToken cancellationToken = default)
    {
        var admin = await RequireAdminAsync(adminId, cancellationToken);
        var user = await GetUserOrThrowAsync(id, cancellationToken);
        var now = NowUtc();

        foreach (var pending in await resetTokens
                     .ListPendingByUserAsync(user.Id, cancellationToken))
            pending.Invalidate(now);

        var rawToken = AuthService.GenerateRawToken();
        var expiresAt = now + AuthService.ResetTokenLifetime;
        await resetTokens.AddAsync(PasswordResetToken.Create(
            user.Id, AuthService.HashToken(rawToken), now, expiresAt),
            cancellationToken);
        await resetTokens.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Link de redefinição de senha gerado pela administração: " +
            "admin {AdminId} ({AdminEmail}) para usuário {UserId} " +
            "({UserEmail}), expira em {ExpiresAtUtc:O}.",
            admin.Id, admin.Email, user.Id, user.Email, expiresAt);

        var resetUrl =
            $"{appOptions.FrontendUrl.TrimEnd('/')}/redefinir-senha?token={rawToken}";
        return new AdminPasswordResetLinkResponse(
            resetUrl, expiresAt, user.Name, user.Email);
    }

    // ----- internos -----

    private DateTime NowUtc() => timeProvider.GetUtcNow().UtcDateTime;

    private async Task<ParkingLot> GetPlaceOrThrowAsync(Guid id,
        CancellationToken cancellationToken) =>
        await parkingLots.GetForAdminAsync(id, cancellationToken)
        ?? throw new NotFoundException("Local não encontrado.");

    private async Task<User> GetUserOrThrowAsync(Guid id,
        CancellationToken cancellationToken) =>
        await users.GetByIdAsync(id, cancellationToken)
        ?? throw new NotFoundException("Usuário não encontrado.");

    private async Task<AdminPlaceResponse> ToAdminPlaceAsync(ParkingLot lot,
        CancellationToken cancellationToken)
    {
        var owner = lot.Owner
            ?? await users.GetByIdAsync(lot.OwnerId, cancellationToken)
            ?? throw new NotFoundException("Local não encontrado.");
        var place = await parkingLotService.OwnerResponseAsync(lot, cancellationToken);
        return new AdminPlaceResponse(place,
            new AdminPlaceOwnerResponse(owner.Id, owner.Name, owner.Email,
                owner.IsBlocked, owner.AvatarUrl));
    }

    private async Task<AdminUserResponse> ToAdminUserAsync(User user,
        CancellationToken cancellationToken) => new(
        user.Id, user.Name, user.Email,
        adminOptions.IsAdmin(user.Email), user.IsBlocked,
        await parkingLots.CountByOwnerAsync(user.Id, cancellationToken),
        user.CreatedAt.Kind == DateTimeKind.Utc
            ? user.CreatedAt
            : DateTime.SpecifyKind(user.CreatedAt, DateTimeKind.Utc),
        OwnerAccess.StatusCode(user.OwnerAccessStatus),
        await coupons.CountClaimsByUserAsync(user.Id, cancellationToken),
        await reviews.CountByUserAsync(user.Id, cancellationToken),
        // Plano GRAVADO + validade (o que a administração atribuiu),
        // não o efetivo: validade vencida aparece como está, para
        // dar para renovar pelo painel.
        PlanAccess.Code(user.Plan),
        OwnerAccess.AsUtc(user.PlanExpiresAtUtc),
        user.AvatarUrl);

    /// <summary>Conta com solicitação de dono; inexistente ou sem solicitação é 404.</summary>
    private async Task<User> GetOwnerRequestOrThrowAsync(Guid userId,
        CancellationToken cancellationToken)
    {
        var user = await users.GetByIdAsync(userId, cancellationToken);
        if (user is null || user.OwnerRequestedAtUtc is null)
            throw new NotFoundException("Solicitação de dono não encontrada.");
        return user;
    }

    private static void RequirePendingOwnerRequest(User user)
    {
        if (user.OwnerAccessStatus != OwnerAccessStatus.Pending)
            throw new ValidationException(
                "Esta solicitação de dono não está mais em análise " +
                $"(status atual: \"{OwnerAccess.StatusCode(user.OwnerAccessStatus)}\").");
    }

    private static AdminOwnerRequestResponse ToAdminOwnerRequest(User user) => new(
        user.Id, user.Name, user.Email, user.IsBlocked,
        OwnerAccess.StatusCode(user.OwnerAccessStatus),
        user.OwnerRequestEstablishmentName,
        user.OwnerRequestPlaceType is { } type
            ? OwnerAccess.PlaceTypeCode(type) : null,
        user.OwnerRequestCity,
        user.OwnerRequestPhone,
        user.OwnerRejectionReason,
        OwnerAccess.AsUtc(user.OwnerRequestedAtUtc),
        OwnerAccess.AsUtc(user.OwnerReviewedAtUtc),
        OwnerAccess.AsUtc(user.CreatedAt)!.Value,
        user.AvatarUrl);

    private static OwnerAccessStatus ParseOwnerRequestStatus(string? status)
    {
        if (string.IsNullOrWhiteSpace(status))
            return OwnerAccessStatus.Pending;
        return status.Trim().ToLowerInvariant() switch
        {
            "pending" => OwnerAccessStatus.Pending,
            "approved" => OwnerAccessStatus.Approved,
            "rejected" => OwnerAccessStatus.Rejected,
            _ => throw new ValidationException(
                $"Status inválido: \"{status.Trim()}\". Valores válidos: " +
                "\"pending\", \"approved\" ou \"rejected\"."),
        };
    }

    /// <summary>
    /// Avisa o dono da decisão nos dois canais: central de alertas
    /// (categoria decisions, respeitando a preferência da conta) e o
    /// e-mail de sempre.
    /// </summary>
    private async Task NotifyOwnerAsync(ParkingLot lot, string decision,
        string notificationType, string? reason,
        CancellationToken cancellationToken, bool reactivated = false)
    {
        await notificationService.NotifyPlaceDecisionAsync(
            lot, notificationType, reason, reactivated, cancellationToken);
        var owner = lot.Owner
            ?? await users.GetByIdAsync(lot.OwnerId, cancellationToken);
        if (owner is null) return;
        await emailSender.SendPlaceReviewDecisionAsync(
            owner.Email, owner.Name, lot.Name, decision, reason, cancellationToken);
    }

    /// <summary>
    /// Aviso de local aprovado na aprovação em massa: os mesmos dois
    /// canais da aprovação individual (central + e-mail), mas cada um
    /// isolado — a decisão já está gravada quando isto roda, então
    /// falha de aviso é logada e nunca derruba o lote nem conta como
    /// falha do item; se a central falhar, o e-mail ainda é tentado
    /// (e vice-versa). O tracker é limpo após falha na central para um
    /// aviso não gravado não envenenar o próximo item.
    /// </summary>
    private async Task NotifyPlaceApprovedBestEffortAsync(ParkingLot lot,
        CancellationToken cancellationToken)
    {
        try
        {
            await notificationService.NotifyPlaceDecisionAsync(
                lot, NotificationService.TypePlaceApproved,
                reason: null, reactivated: false, cancellationToken);
        }
        catch (Exception exception)
            when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception,
                "Aprovação em massa de locais: local {PlaceId} aprovado, " +
                "mas o aviso na central de alertas falhou.", lot.Id);
            parkingLots.ClearChangeTracker();
        }

        var owner = lot.Owner
            ?? await users.GetByIdAsync(lot.OwnerId, cancellationToken);
        if (owner is null) return;
        try
        {
            await emailSender.SendPlaceReviewDecisionAsync(
                owner.Email, owner.Name, lot.Name,
                "approved", reason: null, cancellationToken);
        }
        catch (Exception exception)
            when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception,
                "Aprovação em massa de locais: local {PlaceId} aprovado, " +
                "mas o e-mail de decisão falhou.", lot.Id);
        }
    }

    /// <summary>
    /// Aviso de solicitação de dono aprovada na aprovação em massa:
    /// mesmo desenho de <see cref="NotifyPlaceApprovedBestEffortAsync"/>
    /// (central + e-mail, cada canal isolado, decisão já gravada).
    /// </summary>
    private async Task NotifyOwnerRequestApprovedBestEffortAsync(User user,
        CancellationToken cancellationToken)
    {
        try
        {
            await notificationService.NotifyOwnerRequestDecisionAsync(
                user, approved: true, reason: null, cancellationToken);
        }
        catch (Exception exception)
            when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception,
                "Aprovação em massa de donos: solicitação da conta " +
                "{UserId} aprovada, mas o aviso na central de alertas " +
                "falhou.", user.Id);
            users.ClearChangeTracker();
        }

        try
        {
            await emailSender.SendOwnerRequestDecisionAsync(
                user.Email, user.Name,
                user.OwnerRequestEstablishmentName ?? string.Empty,
                "approved", reason: null, cancellationToken);
        }
        catch (Exception exception)
            when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception,
                "Aprovação em massa de donos: solicitação da conta " +
                "{UserId} aprovada, mas o e-mail de decisão falhou.",
                user.Id);
        }
    }

    /// <summary>
    /// Resumo em português da aprovação em massa para o painel mostrar
    /// direto (ex.: "12 locais aprovados. Restam 3 locais aguardando
    /// aprovação — aprove novamente para continuar."). Quem falhou já
    /// está dentro do remainingCount recontado, então a parte do
    /// "restam" só fala de quem ficou além das falhas (teto).
    /// </summary>
    private static string ApproveAllMessage(
        int approvedCount, int failedCount, int remainingCount,
        string approvedSingular, string approvedPlural,
        string noneApproved, string emptyQueue,
        string failedSingular, string failedPlural,
        string remainingSingular, string remainingPlural)
    {
        if (approvedCount == 0 && failedCount == 0 && remainingCount == 0)
            return emptyQueue;
        var parts = new List<string>
        {
            approvedCount switch
            {
                0 => noneApproved,
                1 => approvedSingular,
                _ => string.Format(approvedPlural, approvedCount),
            },
        };
        if (failedCount == 1)
            parts.Add(failedSingular);
        else if (failedCount > 1)
            parts.Add(string.Format(failedPlural, failedCount));
        var beyondFailed = remainingCount - failedCount;
        if (beyondFailed == 1)
            parts.Add(remainingSingular);
        else if (beyondFailed > 1)
            parts.Add(string.Format(remainingPlural, beyondFailed));
        return string.Join(" ", parts);
    }

    private static PlaceApprovalStatus? ParseStatus(string? status)
    {
        if (string.IsNullOrWhiteSpace(status)) return null;
        return status.Trim().ToLowerInvariant() switch
        {
            "pending" => PlaceApprovalStatus.Pending,
            "approved" => PlaceApprovalStatus.Approved,
            "rejected" => PlaceApprovalStatus.Rejected,
            "suspended" => PlaceApprovalStatus.Suspended,
            _ => throw new ValidationException(
                $"Status inválido: \"{status.Trim()}\". Valores válidos: " +
                "\"pending\", \"approved\", \"rejected\" ou \"suspended\"."),
        };
    }
}
