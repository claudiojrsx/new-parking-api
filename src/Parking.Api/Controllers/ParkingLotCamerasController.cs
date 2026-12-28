using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Parking.Application.Dtos;
using Parking.Application.Services;

namespace Parking.Api.Controllers;

/// <summary>
/// Câmeras do local do dono autenticado (estacionamento, quiosque ou
/// bar — qualquer tipo, até 4 por local): URL HTTPS de transmissão HLS
/// (.m3u8) ou snapshot (.jpg/.jpeg/.png/.webp), pública (aparece no
/// detalhe público) ou privada (só o dono vê). O servidor não busca nem
/// faz proxy da URL — quem conecta na origem é o navegador do visitante,
/// então a origem precisa servir HTTPS com CORS liberado. Local de outro
/// dono: 404; sem login: 401.
/// </summary>
[ApiController]
[Authorize]
[Route("parking-lots/{id:guid}/cameras")]
public class ParkingLotCamerasController(CameraService cameraService) : ControllerBase
{
    private Guid OwnerId => Guid.Parse(User.FindFirstValue(JwtRegisteredClaimNames.Sub)!);

    /// <summary>
    /// Câmeras do local (públicas e privadas), ordenadas por sortOrder.
    /// Sem câmera cadastrada, lista vazia. Outro dono: 404.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<PlaceCameraResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<PlaceCameraResponse>>> GetCameras(Guid id,
        CancellationToken cancellationToken) =>
        Ok(await cameraService.ListMineAsync(OwnerId, id, cancellationToken));

    /// <summary>
    /// Cadastra uma câmera no fim da lista (máximo de 4 por local). Nome
    /// de 2 a 80 caracteres; streamUrl só HTTPS público (sem
    /// usuário/senha embutidos, sem localhost nem IP privado/reservado,
    /// até 2048 caracteres); kind opcional — a extensão decide (.m3u8 =
    /// "hls", .jpg/.jpeg/.png/.webp = "snapshot"), sem extensão conhecida
    /// kind é obrigatório e kind divergente da extensão é 400. isPublic
    /// omitido assume false; câmera pública exige consentAccepted=true
    /// (aceite carimbado em consentAcceptedAt).
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(PlaceCameraResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PlaceCameraResponse>> CreateCamera(Guid id,
        UpsertPlaceCameraRequest request, CancellationToken cancellationToken)
    {
        var response = await cameraService.CreateAsync(OwnerId, id, request,
            cancellationToken);
        return Created($"/parking-lots/{id}/cameras/{response.Id}", response);
    }

    /// <summary>
    /// Edita uma câmera (substitui os campos; mesmas validações da
    /// criação). Tornar pública ou trocar a URL de uma câmera pública
    /// exige consentAccepted=true e recarimba o aceite; renomear sem
    /// trocar a URL preserva o carimbo original.
    /// </summary>
    [HttpPut("{cameraId:guid}")]
    [ProducesResponseType(typeof(PlaceCameraResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PlaceCameraResponse>> UpdateCamera(Guid id,
        Guid cameraId, UpsertPlaceCameraRequest request,
        CancellationToken cancellationToken) =>
        Ok(await cameraService.UpdateAsync(OwnerId, id, cameraId, request,
            cancellationToken));

    /// <summary>Exclui uma câmera; as restantes são renumeradas.</summary>
    [HttpDelete("{cameraId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteCamera(Guid id, Guid cameraId,
        CancellationToken cancellationToken)
    {
        await cameraService.DeleteAsync(OwnerId, id, cameraId, cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Reordena as câmeras: cameraIds com os ids de TODAS as câmeras do
    /// local, na ordem desejada. Id faltando, repetido ou de outro local:
    /// 400. Retorna a lista já reordenada.
    /// </summary>
    [HttpPut("order")]
    [ProducesResponseType(typeof(IReadOnlyList<PlaceCameraResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<PlaceCameraResponse>>> ReorderCameras(
        Guid id, ReorderPlaceCamerasRequest request,
        CancellationToken cancellationToken) =>
        Ok(await cameraService.ReorderAsync(OwnerId, id, request, cancellationToken));
}
