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

    /// <summary>
    /// Edita qualquer local como administração: mesmo payload e
    /// mesmas validações do PUT /parking-lots/{id} do dono (tipo
    /// imutável, comodidades por tipo, horários). Não muda o dono
    /// nem o status de aprovação e fica auditoria no log. Só admin
    /// (403; anônimo 401). Cardápio/cupons/eventos/câmeras/reservas
    /// de terceiros ficam fora — só dados do local e galeria.
    /// </summary>
    [HttpPut("places/{id:guid}")]
    [ProducesResponseType(typeof(AdminPlaceResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AdminPlaceResponse>> UpdatePlace(Guid id,
        UpsertParkingLotRequest request, CancellationToken cancellationToken) =>
        Ok(await adminService.UpdatePlaceAsync(AdminId, id, request, cancellationToken));

    /// <summary>
    /// Adiciona fotos à galeria de qualquer local (admin; multipart,
    /// campo "files"; mesmas regras do dono: até 8, JPEG/PNG/WebP
    /// até 5 MB). Devolve o local na visão da administração.
    /// </summary>
    [HttpPost("places/{id:guid}/photos")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(42 * 1024 * 1024)]
    public async Task<ActionResult<AdminPlaceResponse>> UploadPlacePhotos(Guid id,
        List<IFormFile>? files, CancellationToken cancellationToken)
    {
        if (files is null || files.Count == 0)
            throw new Parking.Application.Common.ValidationException(
                "Selecione ao menos uma foto para enviar (campo \"files\").");
        var uploads = new List<ParkingLotService.PhotoUpload>();
        var streams = new List<Stream>();
        try
        {
            foreach (var file in files)
            {
                var stream = file.OpenReadStream();
                streams.Add(stream);
                uploads.Add(new ParkingLotService.PhotoUpload(
                    stream, file.FileName, file.ContentType, file.Length));
            }
            return Ok(await adminService.UploadPlacePhotosAsync(
                AdminId, id, uploads, cancellationToken));
        }
        finally
        {
            foreach (var stream in streams)
                await stream.DisposeAsync();
        }
    }

    /// <summary>Remove uma foto da galeria de qualquer local (admin).</summary>
    [HttpDelete("places/{id:guid}/photos/{photoId:guid}")]
    public async Task<ActionResult<AdminPlaceResponse>> DeletePlacePhoto(Guid id,
        Guid photoId, CancellationToken cancellationToken) =>
        Ok(await adminService.DeletePlacePhotoAsync(
            AdminId, id, photoId, cancellationToken));

    /// <summary>Reordena a galeria de qualquer local (admin; primeira = capa).</summary>
    [HttpPut("places/{id:guid}/photos/order")]
    public async Task<ActionResult<AdminPlaceResponse>> ReorderPlacePhotos(Guid id,
        ReorderPhotosRequest request, CancellationToken cancellationToken) =>
        Ok(await adminService.ReorderPlacePhotosAsync(
            AdminId, id, request.PhotoIds ?? [], cancellationToken));

    /// <summary>Atalho legado de capa em qualquer local (admin; multipart, campo "file").</summary>
    [HttpPost("places/{id:guid}/photo")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<ActionResult<AdminPlaceResponse>> UploadPlacePhoto(Guid id,
        IFormFile? file, CancellationToken cancellationToken)
    {
        if (file is null)
            throw new Parking.Application.Common.ValidationException(
                "Selecione uma foto para enviar (campo \"file\").");
        await using var content = file.OpenReadStream();
        return Ok(await adminService.UploadPlacePhotoAsync(AdminId, id, content,
            file.FileName, file.ContentType, file.Length, cancellationToken));
    }

    /// <summary>Atalho legado de capa em qualquer local (admin): remove a capa.</summary>
    [HttpDelete("places/{id:guid}/photo")]
    public async Task<ActionResult<AdminPlaceResponse>> RemovePlacePhoto(Guid id,
        CancellationToken cancellationToken) =>
        Ok(await adminService.RemovePlacePhotoAsync(AdminId, id, cancellationToken));

    /// <summary>
    /// Transfere qualquer local para outra conta dona existente,
    /// pelo e-mail ({ email, confirmEmail } iguais). Status de
    /// aprovação inalterado, auditoria no log e aviso ao novo dono.
    /// Só admin (403; anônimo 401).
    /// </summary>
    [HttpPost("places/{id:guid}/transfer")]
    [ProducesResponseType(typeof(TransferPlaceResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TransferPlaceResponse>> TransferPlace(
        Guid id, TransferPlaceRequest request,
        CancellationToken cancellationToken) =>
        Ok(await adminService.TransferPlaceAsync(
            AdminId, id, request, cancellationToken));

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

    [HttpGet("payments")]
    public async Task<ActionResult<AdminPaymentsOverviewResponse>> Payments(
        [FromQuery] string? search, CancellationToken cancellationToken) =>
        Ok(await adminService.PaymentsAsync(AdminId, search, cancellationToken));

    [HttpPost("users/{id:guid}/payments")]
    public async Task<ActionResult<AdminPaymentResponse>> CreatePayment(Guid id,
        AdminPaymentRequest request, CancellationToken cancellationToken) =>
        Ok(await adminService.CreatePaymentAsync(AdminId, id, request, cancellationToken));

    [HttpPost("payments/{id:guid}/mark-paid")]
    public async Task<ActionResult<AdminPaymentResponse>> MarkPaymentPaid(Guid id,
        AdminMarkPaymentPaidRequest request, CancellationToken cancellationToken) =>
        Ok(await adminService.MarkPaymentPaidAsync(AdminId, id, request, cancellationToken));

    [HttpPost("payments/{id:guid}/cancel")]
    public async Task<ActionResult<AdminPaymentResponse>> CancelPayment(Guid id,
        CancellationToken cancellationToken) =>
        Ok(await adminService.CancelPaymentAsync(AdminId, id, cancellationToken));

    /// <summary>
    /// Gera link de redefinição de senha da conta (uso único, 1 hora)
    /// para o admin copiar do painel e entregar à pessoa — caminho
    /// quando o e-mail de recuperação não chega. Só admin (403;
    /// anônimo 401), conta inexistente é 404, auditoria em log sem o
    /// token. A senha atual nunca aparece (não existe em texto puro).
    /// </summary>
    [HttpPost("users/{id:guid}/password-reset-link")]
    [ProducesResponseType(typeof(AdminPasswordResetLinkResponse),
        StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AdminPasswordResetLinkResponse>>
        GeneratePasswordResetLink(Guid id,
            CancellationToken cancellationToken) =>
        Ok(await adminService.GeneratePasswordResetLinkAsync(
            AdminId, id, cancellationToken));
}
