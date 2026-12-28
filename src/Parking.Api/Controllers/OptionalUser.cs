using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace Parking.Api.Controllers;

/// <summary>
/// Login opcional nos endpoints públicos (pegar cupom, avaliar): o
/// controller é [AllowAnonymous], então sem token — ou com token
/// inválido/expirado — a requisição segue anônima, como sempre; com um
/// JWT válido, o sub identifica a conta e o serviço vincula o registro
/// a ela. O middleware de autenticação roda antes da autorização, então
/// um Bearer válido popula o User mesmo em rota anônima, e um inválido
/// simplesmente não autentica (sem 401 no fluxo público).
/// </summary>
public static class OptionalUser
{
    /// <summary>Id da conta do JWT, ou null se anônimo/token inválido.</summary>
    public static Guid? GetOptionalUserId(this ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true
        && Guid.TryParse(user.FindFirstValue(JwtRegisteredClaimNames.Sub), out var userId)
            ? userId
            : null;
}
