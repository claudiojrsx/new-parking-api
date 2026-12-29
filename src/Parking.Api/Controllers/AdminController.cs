using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Parking.Application.Dtos;
using Parking.Application.Services;

namespace Parking.Api.Controllers;

/// <summary>
/// Administração da Maré (/admin-api): fila de aprovação de locais,
/// suspensão/reativação, fila de solicitações de acesso de dono e
/// usuários/bloqueio. Só conta administradora — e-mail na lista
/// Admin:Emails configurada no servidor; qualquer outra conta
/// autenticada recebe 403 (o dono não aprova o próprio local nem a
/// própria solicitação), anônimo recebe 401.
/// </summary>
[ApiController]
[Authorize]
[Route("admin-api")]
public class AdminController(AdminService adminService) : ControllerBase
{
    private Guid AdminId => Guid.Parse(User.FindFirstValue(JwtRegisteredClaimNames.Sub)!);

    [HttpGet("summary")]
    public async Task<ActionResult<AdminSummaryResponse>> Summary(
        CancellationToken cancellationToken) =>
        Ok(await adminService.SummaryAsync(AdminId, cancellationToken));

    [HttpGet("places")]
    public async Task<ActionResult<IReadOnlyList<AdminPlaceResponse>>> Places(
        [FromQuery] string? status, [FromQuery] string? search,
        CancellationToken cancellationToken) =>
        Ok(await adminService.ListPlacesAsync(AdminId, status, search, cancellationToken));

    [HttpGet("places/{id:guid}")]
    public async Task<ActionResult<AdminPlaceResponse>> Place(Guid id,
        CancellationToken cancellationToken) =>
        Ok(await adminService.GetPlaceAsync(AdminId, id, cancellationToken));

    [HttpPost("places/{id:guid}/approve")]
    public async Task<ActionResult<AdminPlaceResponse>> Approve(Guid id,
        CancellationToken cancellationToken) =>
        Ok(await adminService.ApproveAsync(AdminId, id, cancellationToken));

    /// <summary>
    /// "Aprovar todos" da fila de locais: aprova os pending ativos mais
    /// antigos (teto de 200 por chamada), cada um com o aviso individual
    /// de sempre. Responde { approvedCount, failedCount, remainingCount,
    /// message }; fila vazia é 200 com contadores zerados.
    /// </summary>
    [HttpPost("places/approve-all")]
    public async Task<ActionResult<AdminApproveAllResponse>> ApproveAllPlaces(
        CancellationToken cancellationToken) =>
        Ok(await adminService.ApproveAllPlacesAsync(AdminId, cancellationToken));

    [HttpPost("places/{id:guid}/reject")]
    public async Task<ActionResult<AdminPlaceResponse>> Reject(Guid id,
        AdminReasonRequest request, CancellationToken cancellationToken) =>
        Ok(await adminService.RejectAsync(AdminId, id, request, cancellationToken));

    [HttpPost("places/{id:guid}/suspend")]
    public async Task<ActionResult<AdminPlaceResponse>> Suspend(Guid id,
        AdminReasonRequest request, CancellationToken cancellationToken) =>
        Ok(await adminService.SuspendAsync(AdminId, id, request, cancellationToken));

    [HttpPost("places/{id:guid}/reactivate")]
    public async Task<ActionResult<AdminPlaceResponse>> Reactivate(Guid id,
        CancellationToken cancellationToken) =>
        Ok(await adminService.ReactivateAsync(AdminId, id, cancellationToken));

    /// <summary>
    /// Solicitações de acesso de dono (?status=pending|approved|rejected;
    /// omitido = pending, mais antigas primeiro; inválido é 400).
    /// </summary>
    [HttpGet("owner-requests")]
    public async Task<ActionResult<IReadOnlyList<AdminOwnerRequestResponse>>> OwnerRequests(
        [FromQuery] string? status, CancellationToken cancellationToken) =>
        Ok(await adminService.ListOwnerRequestsAsync(AdminId, status, cancellationToken));

    /// <summary>Aprova o acesso de dono (só de pending; sem solicitação é 404).</summary>
    [HttpPost("owner-requests/{userId:guid}/approve")]
    public async Task<ActionResult<AdminOwnerRequestResponse>> ApproveOwnerRequest(
        Guid userId, CancellationToken cancellationToken) =>
        Ok(await adminService.ApproveOwnerRequestAsync(
            AdminId, userId, cancellationToken));

    /// <summary>
    /// "Aprovar todos" da fila de solicitações de dono: aprova as
    /// pending mais antigas (teto de 200 por chamada), cada uma com o
    /// aviso individual de sempre. Responde { approvedCount,
    /// failedCount, remainingCount, message }; fila vazia é 200 com
    /// contadores zerados.
    /// </summary>
    [HttpPost("owner-requests/approve-all")]
    public async Task<ActionResult<AdminApproveAllResponse>>
        ApproveAllOwnerRequests(CancellationToken cancellationToken) =>
        Ok(await adminService.ApproveAllOwnerRequestsAsync(
            AdminId, cancellationToken));

    /// <summary>Recusa o acesso de dono com motivo obrigatório (só de pending).</summary>
    [HttpPost("owner-requests/{userId:guid}/reject")]
    public async Task<ActionResult<AdminOwnerRequestResponse>> RejectOwnerRequest(
        Guid userId, AdminReasonRequest request, CancellationToken cancellationToken) =>
        Ok(await adminService.RejectOwnerRequestAsync(
            AdminId, userId, request, cancellationToken));

    [HttpGet("users")]
    public async Task<ActionResult<IReadOnlyList<AdminUserResponse>>> Users(
        [FromQuery] string? search, CancellationToken cancellationToken) =>
        Ok(await adminService.ListUsersAsync(AdminId, search, cancellationToken));

    /// <summary>
    /// Atribui o plano da conta ({ plan, planExpiresAtUtc }): códigos
    /// "essential"/"plus"/"pro"/"multi", validade opcional (omitida =
    /// sem prazo). Só admin (403; anônimo 401), código inválido é 400
    /// em português e a troca vale na hora, com registro de auditoria
    /// no log do servidor.
    /// </summary>
    [HttpPut("users/{id:guid}/plan")]
    public async Task<ActionResult<AdminUserResponse>> UpdateUserPlan(
        Guid id, AdminUpdateUserPlanRequest request,
        CancellationToken cancellationToken) =>
        Ok(await adminService.UpdateUserPlanAsync(
            AdminId, id, request, cancellationToken));

    [HttpPost("users/{id:guid}/block")]
    public async Task<ActionResult<AdminUserResponse>> BlockUser(Guid id,
        CancellationToken cancellationToken) =>
        Ok(await adminService.BlockUserAsync(AdminId, id, cancellationToken));

    [HttpPost("users/{id:guid}/unblock")]
    public async Task<ActionResult<AdminUserResponse>> UnblockUser(Guid id,
        CancellationToken cancellationToken) =>
        Ok(await adminService.UnblockUserAsync(AdminId, id, cancellationToken));

    /// <summary>
    /// Exclui a conta do usuário (irreversível; mesmos efeitos da
    /// exclusão pela própria pessoa). Exige { confirmEmail } igual ao
    /// e-mail da conta; admin não exclui a si mesmo nem outra conta
    /// administradora.
    /// </summary>
    [HttpPost("users/{id:guid}/delete")]
    public async Task<ActionResult<MessageResponse>> DeleteUser(Guid id,
        AdminDeleteUserRequest request, CancellationToken cancellationToken) =>
        Ok(await adminService.DeleteUserAsync(AdminId, id, request, cancellationToken));
}
