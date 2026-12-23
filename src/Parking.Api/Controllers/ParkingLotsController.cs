using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Parking.Application.Common;
using Parking.Application.Dtos;
using Parking.Application.Services;

namespace Parking.Api.Controllers;

/// <summary>CRUD dos estacionamentos do dono autenticado.</summary>
[ApiController]
[Authorize]
[Route("parking-lots")]
public class ParkingLotsController(ParkingLotService parkingLotService) : ControllerBase
{
    private Guid OwnerId => Guid.Parse(User.FindFirstValue(JwtRegisteredClaimNames.Sub)!);

    [HttpPost]
    [ProducesResponseType(typeof(ParkingLotResponse), StatusCodes.Status201Created)]
    public async Task<ActionResult<ParkingLotResponse>> Create(UpsertParkingLotRequest request,
        CancellationToken cancellationToken)
    {
        var response = await parkingLotService.CreateAsync(OwnerId, request, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = response.Id }, response);
    }

    /// <summary>Lista os estacionamentos ativos do dono.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ParkingLotResponse>>> List(CancellationToken cancellationToken) =>
        Ok(await parkingLotService.ListMineAsync(OwnerId, cancellationToken));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ParkingLotResponse>> GetById(Guid id, CancellationToken cancellationToken) =>
        Ok(await parkingLotService.GetMineAsync(OwnerId, id, cancellationToken));

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<ParkingLotResponse>> Update(Guid id, UpsertParkingLotRequest request,
        CancellationToken cancellationToken) =>
        Ok(await parkingLotService.UpdateAsync(OwnerId, id, request, cancellationToken));

    /// <summary>Exclusão lógica: marca IsActive = false.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        await parkingLotService.DeleteAsync(OwnerId, id, cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Envia ou substitui a foto de capa (multipart/form-data, campo "file").
    /// Só JPEG, PNG ou WebP de até 5 MB. Retorna o estacionamento atualizado,
    /// com photoUrl relativo (/uploads/...) servido pela própria API.
    /// </summary>
    [HttpPost("{id:guid}/photo")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    [ProducesResponseType(typeof(ParkingLotResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ParkingLotResponse>> UploadPhoto(Guid id, IFormFile? file,
        CancellationToken cancellationToken)
    {
        if (file is null)
            throw new ValidationException("Selecione uma foto para enviar (campo \"file\").");

        await using var content = file.OpenReadStream();
        return Ok(await parkingLotService.UploadPhotoAsync(OwnerId, id, content,
            file.FileName, file.ContentType, file.Length, cancellationToken));
    }

    /// <summary>Remove a foto de capa e apaga o arquivo do disco.</summary>
    [HttpDelete("{id:guid}/photo")]
    [ProducesResponseType(typeof(ParkingLotResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ParkingLotResponse>> RemovePhoto(Guid id,
        CancellationToken cancellationToken) =>
        Ok(await parkingLotService.RemovePhotoAsync(OwnerId, id, cancellationToken));

    /// <summary>Atualiza as vagas livres (o botão +/- do admin).</summary>
    [HttpPatch("{id:guid}/availability")]
    public async Task<ActionResult<AvailabilityResponse>> UpdateAvailability(Guid id,
        UpdateAvailabilityRequest request, CancellationToken cancellationToken) =>
        Ok(await parkingLotService.UpdateAvailabilityAsync(OwnerId, id, request, cancellationToken));
}
