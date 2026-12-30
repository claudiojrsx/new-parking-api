using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Parking.Application.Dtos;
using Parking.Application.Services;

namespace Parking.Api.Controllers;

/// <summary>
/// Agenda de verdade do estúdio de beleza do dono autenticado:
/// profissionais (serviços que atendem + jornada semanal) e bloqueios
/// de agenda. Só beautyStudio — outro tipo é 400 em português; local
/// de outro dono é 404; sem login é 401. Criar/editar/ativar exige
/// plano Pro/Multi (403); listar, desativar e excluir é sempre
/// permitido. Administração não gerencia agenda de terceiro: não há
/// rota admin para isto.
/// </summary>
[ApiController]
[Authorize]
[Route("parking-lots/{id:guid}")]
public class ParkingLotStudioController(StudioBookingService studioBooking)
    : ControllerBase
{
    private Guid OwnerId => Guid.Parse(User.FindFirstValue(JwtRegisteredClaimNames.Sub)!);

    /// <summary>
    /// Profissionais do estúdio: { items: [{ id, name, photoUrl,
    /// isActive, sortOrder, serviceIds, workingHours }] } por
    /// sortOrder. serviceIds vazio = atende todos; workingHours vazio
    /// = segue o horário do local (preenchido traz os 7 dias,
    /// dayOfWeek 0 = domingo).
    /// </summary>
    [HttpGet("studio-professionals")]
    [ProducesResponseType(typeof(StudioProfessionalListResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StudioProfessionalListResponse>> GetProfessionals(
        Guid id, CancellationToken cancellationToken) =>
        Ok(await studioBooking.ListProfessionalsAsync(
            OwnerId, id, cancellationToken));

    /// <summary>
    /// Cria profissional: { name (2–80), isActive? (padrão true),
    /// serviceIds? (vazio/omitido = atende todos; ids de serviços do
    /// próprio local) }. Teto de 20 por estúdio. Exige Pro (403).
    /// </summary>
    [HttpPost("studio-professionals")]
    [ProducesResponseType(typeof(StudioProfessionalResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StudioProfessionalResponse>> CreateProfessional(
        Guid id, CreateStudioProfessionalRequest request,
        CancellationToken cancellationToken)
    {
        var response = await studioBooking.CreateProfessionalAsync(
            OwnerId, id, request, cancellationToken);
        return Created(
            $"/parking-lots/{id}/studio-professionals/{response.Id}", response);
    }

    /// <summary>
    /// Edita profissional: { name, isActive?, serviceIds? } (omitido
    /// preserva; serviceIds [] = atende todos). Editar/ativar exige
    /// Pro; só desativar é sempre permitido.
    /// </summary>
    [HttpPut("studio-professionals/{professionalId:guid}")]
    [ProducesResponseType(typeof(StudioProfessionalResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StudioProfessionalResponse>> UpdateProfessional(
        Guid id, Guid professionalId, UpdateStudioProfessionalRequest request,
        CancellationToken cancellationToken) =>
        Ok(await studioBooking.UpdateProfessionalAsync(
            OwnerId, id, professionalId, request, cancellationToken));

    /// <summary>
    /// Exclui o profissional (sempre permitido): agendamentos dele são
    /// desvinculados (snapshot fica) e bloqueios só dele somem.
    /// </summary>
    [HttpDelete("studio-professionals/{professionalId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteProfessional(
        Guid id, Guid professionalId, CancellationToken cancellationToken)
    {
        await studioBooking.DeleteProfessionalAsync(
            OwnerId, id, professionalId, cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Substitui a jornada semanal do profissional: { days: [...] }
    /// com [] (limpa, segue o local) ou os 7 dias únicos (fechado, 24
    /// horas ou "HH:mm" com virada). Exige Pro. Devolve o profissional.
    /// </summary>
    [HttpPut("studio-professionals/{professionalId:guid}/working-hours")]
    [ProducesResponseType(typeof(StudioProfessionalResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StudioProfessionalResponse>> UpdateWorkingHours(
        Guid id, Guid professionalId, UpdateStudioWorkingHoursRequest request,
        CancellationToken cancellationToken) =>
        Ok(await studioBooking.UpdateWorkingHoursAsync(
            OwnerId, id, professionalId, request, cancellationToken));

    /// <summary>
    /// Bloqueios de agenda do estúdio: { items: [{ id, professionalId,
    /// professionalName, startsAtUtc, endsAtUtc, reason }] },
    /// professionalId null = estúdio inteiro.
    /// </summary>
    [HttpGet("studio-blocks")]
    [ProducesResponseType(typeof(StudioBlockListResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StudioBlockListResponse>> GetBlocks(
        Guid id, CancellationToken cancellationToken) =>
        Ok(await studioBooking.ListBlocksAsync(OwnerId, id, cancellationToken));

    /// <summary>
    /// Cria bloqueio: { professionalId? (omitido = estúdio inteiro),
    /// startsAtUtc, endsAtUtc (fim depois do início), reason? (até
    /// 200) }. Exige Pro (403).
    /// </summary>
    [HttpPost("studio-blocks")]
    [ProducesResponseType(typeof(StudioBlockResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StudioBlockResponse>> CreateBlock(
        Guid id, CreateStudioBlockRequest request,
        CancellationToken cancellationToken)
    {
        var response = await studioBooking.CreateBlockAsync(
            OwnerId, id, request, cancellationToken);
        return Created($"/parking-lots/{id}/studio-blocks/{response.Id}",
            response);
    }

    /// <summary>Exclui um bloqueio (sempre permitido).</summary>
    [HttpDelete("studio-blocks/{blockId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteBlock(
        Guid id, Guid blockId, CancellationToken cancellationToken)
    {
        await studioBooking.DeleteBlockAsync(
            OwnerId, id, blockId, cancellationToken);
        return NoContent();
    }
}
