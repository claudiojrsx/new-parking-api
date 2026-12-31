using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Parking.Application.Common;
using Parking.Application.Dtos;
using Parking.Application.Services;

namespace Parking.Api.Controllers;

/// <summary>
/// Conta do visitante/dono logado (/me): perfil, favoritos sincronizados,
/// cupons e avaliações vinculados, exportação dos dados e exclusão de
/// conta. A conta é a mesma do /auth (dono de local e visitante são a
/// mesma pessoa na Maré) e continua opcional para usar a plataforma —
/// sem login, favoritos/cupons/avaliações seguem só no aparelho e o
/// merge (POST /me/favorites/merge, /me/coupons/merge,
/// /me/reviews/merge) funde o aparelho na conta depois do login, sem
/// duplicar e sem roubar registro de outra conta.
///
/// Tudo aqui é só da própria conta (id do JWT): registro alheio responde
/// 404 e sem token é 401. Erros de validação voltam { "error": "..." }
/// em português.
/// </summary>
[ApiController]
[Authorize]
[Route("me")]
public class MeController(
    AccountService accountService,
    CouponService couponService,
    ReviewService reviewService,
    NotificationService notificationService,
    PointsService pointsService,
    PushSubscriptionService pushSubscriptionService,
    IMemoryCache cache) : ControllerBase
{
    private Guid UserId => Guid.Parse(User.FindFirstValue(JwtRegisteredClaimNames.Sub)!);

    // Limite anti-abuso das operações sensíveis (trocar senha, excluir
    // conta) e dos merges: 30/min por IP, contagem só em memória (o IP
    // nunca é gravado), mesmo padrão dos endpoints públicos. Trocar
    // senha/excluir confere a senha atual — sem limite, viraria oráculo
    // de força bruta para quem pegasse um JWT válido.
    private const int MaxSensitiveCallsPerMinutePerIp = 30;

    private bool TryConsumeBudget(string bucket)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "desconhecido";
        var key = $"{bucket}:{ip}";
        var used = cache.GetOrCreate(key, entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(1);
            return 0;
        });
        if (used + 1 > MaxSensitiveCallsPerMinutePerIp)
            return false;
        cache.Set(key, used + 1, TimeSpan.FromMinutes(1));
        return true;
    }

    private ActionResult TooManyCalls() => StatusCode(
        StatusCodes.Status429TooManyRequests,
        new { error = "Muitas tentativas. Aguarde um minuto e tente de novo." });

    // ----- perfil -----

    /// <summary>Perfil da conta: id, name, email, createdAt, placesCount (locais cadastrados, incl. desativados) e avatarUrl (foto de perfil, null sem foto).</summary>
    [HttpGet]
    [ProducesResponseType(typeof(ProfileResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ProfileResponse>> GetProfile(
        CancellationToken cancellationToken) =>
        Ok(await accountService.GetProfileAsync(UserId, cancellationToken));

    /// <summary>Troca o nome de exibição ({ name }, 2–120 caracteres). Devolve o perfil atualizado; inválido é 400 { error }.</summary>
    [HttpPatch]
    [ProducesResponseType(typeof(ProfileResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ProfileResponse>> UpdateProfile(
        UpdateProfileRequest request, CancellationToken cancellationToken) =>
        Ok(await accountService.UpdateProfileAsync(UserId, request, cancellationToken));

    /// <summary>
    /// Envia/troca a foto de perfil (multipart/form-data, campo
    /// "file"): JPEG, PNG ou WebP de até 5 MB, conferidos por
    /// extensão, content-type e assinatura do arquivo (inválido é
    /// 400 { error } em português e a foto atual fica). A foto nova
    /// vai para o storage existente em chave própria de avatar
    /// (avatars/{userId}/... no R2/S3, /uploads/avatars/{userId}/...
    /// no Local) e a anterior é apagada best-effort. Devolve o perfil
    /// atualizado (mesmo formato do GET /me, com avatarUrl novo).
    /// Sem token é 401.
    /// </summary>
    [HttpPost("avatar")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    [ProducesResponseType(typeof(ProfileResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<ProfileResponse>> UploadAvatar(
        IFormFile? file, CancellationToken cancellationToken)
    {
        if (!TryConsumeBudget("me-avatar"))
            return TooManyCalls();
        if (file is null)
            throw new ValidationException(
                "Selecione uma foto de perfil para enviar (campo \"file\").");

        await using var content = file.OpenReadStream();
        return Ok(await accountService.UploadAvatarAsync(UserId, content,
            file.FileName, file.ContentType, file.Length, cancellationToken));
    }

    /// <summary>
    /// Remove a foto de perfil: avatarUrl volta a null e o arquivo
    /// sai do storage best-effort. Idempotente (sem foto também é
    /// 200). Devolve o perfil atualizado, com avatarUrl null.
    /// </summary>
    [HttpDelete("avatar")]
    [ProducesResponseType(typeof(ProfileResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<ProfileResponse>> RemoveAvatar(
        CancellationToken cancellationToken)
    {
        if (!TryConsumeBudget("me-avatar"))
            return TooManyCalls();
        return Ok(await accountService.RemoveAvatarAsync(
            UserId, cancellationToken));
    }

    /// <summary>
    /// Troca a senha ({ currentPassword, newPassword }): senha atual
    /// errada é 400, nova de 8 a 100 caracteres; links de recuperação
    /// pendentes são invalidados.
    /// </summary>
    [HttpPost("change-password")]
    [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<MessageResponse>> ChangePassword(
        ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        if (!TryConsumeBudget("me-sensitive"))
            return TooManyCalls();
        return Ok(await accountService.ChangePasswordAsync(
            UserId, request, cancellationToken));
    }

    /// <summary>
    /// Exclui a conta de verdade ({ password, confirmDeletePlaces? }):
    /// senha errada é 400; com locais cadastrados e sem
    /// confirmDeletePlaces=true é 409 { error, placesCount } e nada é
    /// apagado. Confirmando, apaga conta, favoritos e locais próprios
    /// (com fotos/cardápio/câmeras/campanhas); cupons já pegos são
    /// desvinculados e continuam validáveis anônimos; avaliações em
    /// locais de terceiros são anonimizadas.
    /// </summary>
    [HttpDelete]
    [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<MessageResponse>> DeleteAccount(
        DeleteAccountRequest request, CancellationToken cancellationToken)
    {
        if (!TryConsumeBudget("me-sensitive"))
            return TooManyCalls();
        return Ok(await accountService.DeleteAccountAsync(
            UserId, request, cancellationToken));
    }

    /// <summary>
    /// Exporta os dados da conta num JSON só (perfil, favoritos com nome
    /// do local, cupons vinculados, avaliações próprias e locais próprios
    /// em resumo) — só da própria conta, para baixar/guardar.
    /// </summary>
    [HttpGet("export")]
    [ProducesResponseType(typeof(AccountExportResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AccountExportResponse>> Export(
        CancellationToken cancellationToken)
    {
        var export = await accountService.ExportAsync(UserId, cancellationToken);
        Response.Headers.ContentDisposition =
            "attachment; filename=\"mare-meus-dados.json\"";
        return Ok(export);
    }

    /// <summary>
    /// Solicita (ou reenvia, depois de recusa) o acesso de dono de
    /// estabelecimento ({ establishmentName, placeType, city, phone }):
    /// visitante/recusado vai para "pending" aguardando a administração.
    /// Já em análise, já aprovado ou conta administradora é 400 { error }.
    /// Devolve o perfil atualizado (ownerAccessStatus, canCreatePlaces,
    /// ownerRequest).
    /// </summary>
    [HttpPost("owner-request")]
    [ProducesResponseType(typeof(ProfileResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ProfileResponse>> RequestOwnerAccess(
        OwnerRequestRequest request, CancellationToken cancellationToken) =>
        Ok(await accountService.RequestOwnerAccessAsync(
            UserId, request, cancellationToken));

    // ----- favoritos -----

    /// <summary>Favoritos da conta ([{ parkingLotId, createdAt }], recentes primeiro). Cards vêm do by-ids público.</summary>
    [HttpGet("favorites")]
    [ProducesResponseType(typeof(IReadOnlyList<FavoriteResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<FavoriteResponse>>> ListFavorites(
        CancellationToken cancellationToken) =>
        Ok(await accountService.ListFavoritesAsync(UserId, cancellationToken));

    /// <summary>
    /// Favorita o local na conta, idempotente (de novo devolve o mesmo).
    /// Local inexistente é 404; inativo é aceito (o card volta se reativar).
    /// </summary>
    [HttpPut("favorites/{parkingLotId:guid}")]
    [ProducesResponseType(typeof(FavoriteResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<FavoriteResponse>> AddFavorite(Guid parkingLotId,
        CancellationToken cancellationToken) =>
        Ok(await accountService.AddFavoriteAsync(UserId, parkingLotId, cancellationToken));

    /// <summary>Desfavorita, idempotente (não favoritado também é 204).</summary>
    [HttpDelete("favorites/{parkingLotId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> RemoveFavorite(Guid parkingLotId,
        CancellationToken cancellationToken)
    {
        await accountService.RemoveFavoriteAsync(UserId, parkingLotId, cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Funde os favoritos do aparelho na conta ({ parkingLotIds: [...] },
    /// máx. 200): sem duplicar, id inexistente ignorado, inativo aceito.
    /// Devolve a lista final.
    /// </summary>
    [HttpPost("favorites/merge")]
    [ProducesResponseType(typeof(IReadOnlyList<FavoriteResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<IReadOnlyList<FavoriteResponse>>> MergeFavorites(
        MergeFavoritesRequest request, CancellationToken cancellationToken)
    {
        if (!TryConsumeBudget("me-merge"))
            return TooManyCalls();
        return Ok(await accountService.MergeFavoritesAsync(
            UserId, request, cancellationToken));
    }

    // ----- cupons -----

    /// <summary>
    /// Cupons vinculados à conta, no mesmo formato do status em lote
    /// (código, campanha, local, status claimed/redeemed/expired/paused,
    /// validade), recentes primeiro.
    /// </summary>
    [HttpGet("coupons")]
    [ProducesResponseType(typeof(IReadOnlyList<CouponClaimResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<CouponClaimResponse>>> ListCoupons(
        CancellationToken cancellationToken) =>
        Ok(await couponService.ListMineAsync(UserId, cancellationToken));

    /// <summary>
    /// Funde os cupons do aparelho na conta ({ deviceToken }): vincula os
    /// sem dono, nunca rouba de outra conta; se a conta já tem cupom da
    /// campanha, o duplicado anônimo ainda utilizável é invalidado (um
    /// benefício só). Devolve a lista final da conta.
    /// </summary>
    [HttpPost("coupons/merge")]
    [ProducesResponseType(typeof(IReadOnlyList<CouponClaimResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<IReadOnlyList<CouponClaimResponse>>> MergeCoupons(
        MergeDeviceRequest request, CancellationToken cancellationToken)
    {
        if (!TryConsumeBudget("me-merge"))
            return TooManyCalls();
        return Ok(await couponService.MergeDeviceAsync(
            UserId, request, cancellationToken));
    }

    // ----- avaliações -----

    /// <summary>Avaliações da conta, com nome do local (inclui ocultas pela moderação, marcadas isHidden).</summary>
    [HttpGet("reviews")]
    [ProducesResponseType(typeof(IReadOnlyList<MyReviewResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<MyReviewResponse>>> ListReviews(
        CancellationToken cancellationToken) =>
        Ok(await reviewService.ListMineAsync(UserId, cancellationToken));

    /// <summary>
    /// Edita a própria avaliação ({ rating?, authorName?, comment? };
    /// omitido não mexe, comment vazio limpa). Alheia/anônima/inexistente
    /// é 404.
    /// </summary>
    [HttpPatch("reviews/{id:guid}")]
    [ProducesResponseType(typeof(MyReviewResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MyReviewResponse>> UpdateReview(Guid id,
        UpdateMyReviewRequest request, CancellationToken cancellationToken) =>
        Ok(await reviewService.UpdateMineAsync(UserId, id, request, cancellationToken));

    /// <summary>Apaga a própria avaliação. Alheia/anônima/inexistente é 404.</summary>
    [HttpDelete("reviews/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteReview(Guid id,
        CancellationToken cancellationToken)
    {
        await reviewService.DeleteMineByIdAsync(UserId, id, cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Funde as avaliações do aparelho na conta ({ deviceToken }): vincula
    /// as sem dono, nunca rouba de outra conta; se a conta já avaliou o
    /// local, a duplicada anônima é apagada (fica a da conta). Devolve a
    /// lista final da conta.
    /// </summary>
    [HttpPost("reviews/merge")]
    [ProducesResponseType(typeof(IReadOnlyList<MyReviewResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<IReadOnlyList<MyReviewResponse>>> MergeReviews(
        MergeDeviceRequest request, CancellationToken cancellationToken)
    {
        if (!TryConsumeBudget("me-merge"))
            return TooManyCalls();
        return Ok(await reviewService.MergeDeviceAsync(
            UserId, request, cancellationToken));
    }

    // ----- pontos e fidelidade -----

    /// <summary>
    /// Pontos de fidelidade da conta: { balance, transactions,
    /// rewards } — saldo, histórico recente (earn/spend, recentes
    /// primeiro, teto de 100) e recompensas pegáveis agora (campanhas
    /// com pointsCost ativas na validade, de local ativo/aprovado,
    /// ordenadas por custo crescente, sem as esgotadas). Ganha +10 por
    /// cupom vinculado validado pelo dono; trocar é pegar a recompensa
    /// pelo claim público logado, debitando na hora.
    /// </summary>
    [HttpGet("points")]
    [ProducesResponseType(typeof(MyPointsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<MyPointsResponse>> GetPoints(
        CancellationToken cancellationToken) =>
        Ok(await pointsService.GetMineAsync(UserId, cancellationToken));

    // ----- central de alertas -----

    /// <summary>
    /// Avisos da conta, recentes primeiro (?take=50, teto 100), com o
    /// contador de não lidos. Listar também gera preguiçosamente os
    /// avisos de cupom vencendo e aplica a retenção (ver
    /// NotificationService) — o front só consome.
    /// </summary>
    [HttpGet("notifications")]
    [ProducesResponseType(typeof(NotificationListResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<NotificationListResponse>> ListNotifications(
        [FromQuery] int? take, CancellationToken cancellationToken) =>
        Ok(await notificationService.ListAsync(UserId, take, cancellationToken));

    /// <summary>Só o contador de não lidos, para o badge do header.</summary>
    [HttpGet("notifications/unread-count")]
    [ProducesResponseType(typeof(UnreadCountResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<UnreadCountResponse>> UnreadNotificationsCount(
        CancellationToken cancellationToken) =>
        Ok(await notificationService.UnreadCountAsync(UserId, cancellationToken));

    /// <summary>
    /// Marca um aviso como lido (idempotente) e devolve o contador.
    /// Aviso de outra conta/inexistente é 404.
    /// </summary>
    [HttpPost("notifications/{id:guid}/read")]
    [ProducesResponseType(typeof(UnreadCountResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<UnreadCountResponse>> MarkNotificationRead(
        Guid id, CancellationToken cancellationToken) =>
        Ok(await notificationService.MarkReadAsync(UserId, id, cancellationToken));

    /// <summary>Marca todos os avisos como lidos; devolve { unreadCount: 0 }.</summary>
    [HttpPost("notifications/read-all")]
    [ProducesResponseType(typeof(UnreadCountResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<UnreadCountResponse>> MarkAllNotificationsRead(
        CancellationToken cancellationToken) =>
        Ok(await notificationService.MarkAllReadAsync(UserId, cancellationToken));

    /// <summary>Preferências de aviso por categoria (coupons/movement/decisions/events/points/reservations).</summary>
    [HttpGet("notification-preferences")]
    [ProducesResponseType(typeof(NotificationPreferencesResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<NotificationPreferencesResponse>>
        GetNotificationPreferences(CancellationToken cancellationToken) =>
        Ok(await notificationService.GetPreferencesAsync(UserId, cancellationToken));

    /// <summary>
    /// Substitui as preferências: coupons, movement e decisions são
    /// obrigatórios; events, points e reservations omitidos/null
    /// preservam o valor atual (compatibilidade). Categoria desligada
    /// não gera aviso novo.
    /// </summary>
    [HttpPut("notification-preferences")]
    [ProducesResponseType(typeof(NotificationPreferencesResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<NotificationPreferencesResponse>>
        UpdateNotificationPreferences(UpdateNotificationPreferencesRequest request,
            CancellationToken cancellationToken) =>
        Ok(await notificationService.UpdatePreferencesAsync(
            UserId, request, cancellationToken));

    // ----- avisos push no celular (Web Push/VAPID) -----

    /// <summary>
    /// Configuração push para o front assinar no navegador:
    /// { enabled, publicKey }. Sem chaves VAPID no servidor,
    /// enabled=false e publicKey=null (o front esconde a opção).
    /// </summary>
    [HttpGet("push-subscriptions/config")]
    [ProducesResponseType(typeof(PushConfigResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<PushConfigResponse>> GetPushConfig(
        CancellationToken cancellationToken) =>
        Ok(await pushSubscriptionService.GetConfigAsync(UserId, cancellationToken));

    /// <summary>
    /// Registra a assinatura push do aparelho
    /// ({ endpoint, keys: { p256dh, auth }, userAgent? }), upsert por
    /// endpoint: já registrada atualiza; de outra conta, passa a ser
    /// desta (troca de conta no mesmo aparelho). Inválida é 400.
    /// </summary>
    [HttpPost("push-subscriptions")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> RegisterPushSubscription(
        RegisterPushSubscriptionRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryConsumeBudget("me-push"))
            return TooManyCalls();
        await pushSubscriptionService.RegisterAsync(
            UserId, request, cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Remove a assinatura push do aparelho ({ endpoint }), idempotente:
    /// de outra conta/inexistente também é 204, sem vazar existência.
    /// </summary>
    [HttpDelete("push-subscriptions")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> RemovePushSubscription(
        RemovePushSubscriptionRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryConsumeBudget("me-push"))
            return TooManyCalls();
        await pushSubscriptionService.RemoveAsync(
            UserId, request, cancellationToken);
        return NoContent();
    }
}
