using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Parking.Application.Common;
using Parking.Application.Dtos;
using Parking.Application.Services;

namespace Parking.Api.Controllers;

/// <summary>
/// Agenda de eventos do local do dono autenticado (estacionamento,
/// quiosque ou bar — qualquer tipo, até 30 eventos por local contando
/// ativos e pausados): evento único numa data ou semanal (toda semana
/// no mesmo dia/horário), com categoria (música ao vivo, happy hour,
/// feijoada, esporte na TV, festa, promoção ou outro). Os ativos
/// alimentam a agenda pública (GET /public/parking-lots/{id}/events,
/// janela de 14 dias) e o selo "Hoje" dos cards. Local de outro dono:
/// 404; sem login: 401.
/// </summary>
[ApiController]
[Authorize]
[Route("parking-lots/{id:guid}/events")]
public class ParkingLotEventsController(PlaceEventService placeEventService)
    : ControllerBase
{
    private Guid OwnerId => Guid.Parse(User.FindFirstValue(JwtRegisteredClaimNames.Sub)!);

    /// <summary>
    /// Eventos do local (ativos e pausados), ordenados: ativos primeiro;
    /// dentro de cada grupo, semanais por weekday/horário e depois
    /// únicos por data/horário. Sem evento cadastrado, lista vazia.
    /// Outro dono: 404.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<PlaceEventResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<PlaceEventResponse>>> GetEvents(Guid id,
        CancellationToken cancellationToken) =>
        Ok(await placeEventService.ListMineAsync(OwnerId, id, cancellationToken));

    /// <summary>
    /// Cadastra um evento na agenda (máximo de 30 por local). Título de
    /// 2 a 120 caracteres; descrição opcional até 500. category:
    /// "liveMusic", "happyHour", "feijoada", "sportsTv", "party",
    /// "promotion" ou "other". recurrence: "none" (único — eventDate
    /// "yyyy-MM-dd" obrigatória, weekday é ignorado) ou "weekly" (toda
    /// semana — weekday 0–6 obrigatório, 0 = domingo, eventDate é
    /// ignorado). startTime/endTime "HH:mm"; endTime antes de startTime
    /// é virada de madrugada (crossesMidnight true); iguais é 400.
    /// isActive omitido assume true. Evento único com data no passado é
    /// aceito (não aparece na agenda pública). Evento ativo em local
    /// aprovado avisa quem favoritou (central de alertas, categoria
    /// events).
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(PlaceEventResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PlaceEventResponse>> CreateEvent(Guid id,
        UpsertPlaceEventRequest request, CancellationToken cancellationToken)
    {
        var response = await placeEventService.CreateAsync(OwnerId, id, request,
            cancellationToken);
        return Created($"/parking-lots/{id}/events/{response.Id}", response);
    }

    /// <summary>
    /// Edita um evento (substitui os campos; mesmas validações da
    /// criação; isActive omitido preserva o estado). Reativar um evento
    /// pausado em local aprovado avisa quem favoritou e ainda não tinha
    /// o aviso deste evento; editar sem reativar não gera aviso.
    /// </summary>
    [HttpPut("{eventId:guid}")]
    [ProducesResponseType(typeof(PlaceEventResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PlaceEventResponse>> UpdateEvent(Guid id,
        Guid eventId, UpsertPlaceEventRequest request,
        CancellationToken cancellationToken) =>
        Ok(await placeEventService.UpdateAsync(OwnerId, id, eventId, request,
            cancellationToken));

    /// <summary>
    /// Envia/troca o banner do evento (multipart, campo "file"): JPEG,
    /// PNG ou WebP de até 5 MB, mesma validação da galeria/avatar
    /// (arquivo renomeado não passa; inválido é 400 { error } em
    /// português e o banner atual fica). Parte da agenda: mesma trava
    /// de plano (Plus ou acima) de criar/editar evento. Devolve o
    /// evento atualizado, com imageUrl. Outro dono/local/evento: 404;
    /// sem login: 401.
    /// </summary>
    [HttpPost("{eventId:guid}/image")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    [ProducesResponseType(typeof(PlaceEventResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PlaceEventResponse>> UploadEventImage(Guid id,
        Guid eventId, IFormFile? file, CancellationToken cancellationToken)
    {
        if (file is null)
            throw new ValidationException(
                "Selecione uma imagem para o banner do evento (campo \"file\").");
        await using var content = file.OpenReadStream();
        return Ok(await placeEventService.UploadImageAsync(OwnerId, id, eventId,
            content, file.FileName, file.ContentType, file.Length,
            cancellationToken));
    }

    /// <summary>
    /// Remove o banner do evento (imageUrl volta a null). Idempotente
    /// e sem trava de plano. Devolve o evento atualizado.
    /// </summary>
    [HttpDelete("{eventId:guid}/image")]
    [ProducesResponseType(typeof(PlaceEventResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PlaceEventResponse>> RemoveEventImage(Guid id,
        Guid eventId, CancellationToken cancellationToken) =>
        Ok(await placeEventService.RemoveImageAsync(OwnerId, id, eventId,
            cancellationToken));

    /// <summary>Exclui um evento da agenda do local (o banner sai junto).</summary>
    [HttpDelete("{eventId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteEvent(Guid id, Guid eventId,
        CancellationToken cancellationToken)
    {
        await placeEventService.DeleteAsync(OwnerId, id, eventId, cancellationToken);
        return NoContent();
    }
}
