using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Parking.Application.Dtos;
using Parking.Application.Services;

namespace Parking.Api.Controllers;

/// <summary>Busca pública de estacionamentos (motorista, sem login). Só ativos, sem dados do dono.</summary>
[ApiController]
[AllowAnonymous]
[Route("public/parking-lots")]
public class PublicParkingLotsController(ParkingLotService parkingLotService) : ControllerBase
{
    /// <summary>
    /// Lista estacionamentos ativos. Todos os parâmetros são opcionais:
    /// search (nome/endereço/bairro, sem diferenciar acentos), neighborhood,
    /// latitude+longitude (juntas; ordena por distância e preenche distanceKm),
    /// radiusKm (exige coordenadas), onlyAvailable (só com vagas livres),
    /// onlyOpenNow (só abertos agora pelo horário cadastrado, fuso
    /// America/Sao_Paulo; sem horário cadastrado fica fora),
    /// amenities (códigos separados por vírgula — covered, cameras, valet,
    /// motorcycles, evCharging, accessible, pix, creditCard — lógica E:
    /// precisa ter todas as pedidas) e sort (distance, priceAsc, priceDesc
    /// ou name; preço = primeira hora; omitido mantém o padrão: distância
    /// com coordenadas, nome sem). Código de comodidade ou sort inválido
    /// retorna 400.
    /// Cada item traz isOpenNow (null = horário não informado),
    /// openingStatusLabel, todayHoursLabel, weeklyHours e amenities.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<PublicParkingLotResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<PublicParkingLotResponse>>> Search(
        [FromQuery] string? search,
        [FromQuery] string? neighborhood,
        [FromQuery] double? latitude,
        [FromQuery] double? longitude,
        [FromQuery] double? radiusKm,
        [FromQuery] bool onlyAvailable = false,
        [FromQuery] bool onlyOpenNow = false,
        [FromQuery] string? amenities = null,
        [FromQuery] string? sort = null,
        CancellationToken cancellationToken = default) =>
        Ok(await parkingLotService.SearchPublicAsync(
            search, neighborhood, latitude, longitude, radiusKm, onlyAvailable,
            onlyOpenNow, amenities, sort, cancellationToken));

    /// <summary>Detalhe público de um estacionamento ativo. latitude+longitude opcionais preenchem distanceKm.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(PublicParkingLotResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PublicParkingLotResponse>> GetById(Guid id,
        [FromQuery] double? latitude,
        [FromQuery] double? longitude,
        CancellationToken cancellationToken = default) =>
        Ok(await parkingLotService.GetPublicAsync(id, latitude, longitude, cancellationToken));
}
