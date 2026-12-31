using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Parking.Application.Dtos;
using Parking.Application.Services;

namespace Parking.Api.Controllers;

/// <summary>
/// Central de reservas do dono (/me/owner-reservations): todas as
/// reservas dos locais ativos da conta logada numa lista só, para a
/// tela que junta os locais. Só leitura e sem trava de plano
/// (gerenciar reserva já feita nunca trava); as ações continuam nas
/// rotas por local
/// (/parking-lots/{id}/reservations/{reservationId}/confirm|reject|
/// cancel|complete|no-show). Sem token é 401; conta sem locais ou sem
/// reservas devolve listas vazias.
/// </summary>
[ApiController]
[Authorize]
[Route("me/owner-reservations")]
public class MeOwnerReservationsController(ReservationService reservationService)
    : ControllerBase
{
    private Guid UserId => Guid.Parse(User.FindFirstValue(JwtRegisteredClaimNames.Sub)!);

    /// <summary>
    /// Reservas dos locais ativos do dono:
    /// { items: [...], pendingCount, places: [{ id, name, type,
    /// pendingCount }] }. Cada item é o mesmo DTO da lista por local,
    /// com placeId/placeName/placeType e visitorName/visitorEmail.
    /// pendingCount (total e por local) conta pendentes não expiradas
    /// sem os filtros da consulta. Filtros opcionais combináveis:
    /// placeId (um local; de outro dono/inexistente/desativado devolve
    /// items vazio, sem vazar existência; id malformado é 400),
    /// status (pending, confirmed, rejected, cancelled, completed,
    /// noShow ou expired; inválido é 400), period (today = início
    /// hoje em America/Sao_Paulo, qualquer status; upcoming = padrão,
    /// ainda não terminou com início de hoje em diante e status
    /// pending/confirmed; past = já terminou ou status final; all =
    /// tudo; inválido é 400) e search (trecho do nome/e-mail/telefone
    /// do visitante, sem acento/caixa; telefone também pelos
    /// dígitos). Pendente vencida expira ao listar, como nas outras
    /// listas. Ordenação: today/upcoming início crescente, past
    /// início decrescente, all próximas primeiro e depois histórico;
    /// teto de 300 itens.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(OwnerReservationsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<OwnerReservationsResponse>> ListOwnerCentral(
        [FromQuery] string? placeId, [FromQuery] string? status,
        [FromQuery] string? period, [FromQuery] string? search,
        CancellationToken cancellationToken) =>
        Ok(await reservationService.ListOwnerCentralAsync(
            UserId, placeId, status, period, search, cancellationToken));
}
