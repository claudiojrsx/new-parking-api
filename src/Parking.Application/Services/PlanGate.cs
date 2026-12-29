using Parking.Application.Common;
using Parking.Application.Interfaces;

namespace Parking.Application.Services;

/// <summary>
/// Trava de plano nos serviços do dono: carrega a conta dona do
/// recurso e confere o plano efetivo dela (ver
/// <see cref="PlanAccess"/>). Conta dona que não existe mais (excluída
/// com o local junto não deveria sobrar) é tratada como sem recurso:
/// a recusa é o mesmo 403 de plano, sem vazar existência de nada.
///
/// Quem chama já conferiu a posse do local (outro dono continua 404
/// antes da trava de plano, para não confirmar que o local existe).
/// Na reserva nova do visitante, a conta conferida é a do DONO do
/// local, não a de quem pede.
/// </summary>
public class PlanGate(
    IUserRepository users,
    AdminOptions adminOptions,
    TimeProvider timeProvider)
{
    /// <summary>403 em português se a conta não tiver o recurso no plano efetivo.</summary>
    public async Task RequireAsync(Guid ownerId, PlanFeature feature,
        CancellationToken cancellationToken = default)
    {
        var owner = await users.GetByIdAsync(ownerId, cancellationToken);
        if (owner is null)
            throw new ForbiddenException(
                $"Este recurso faz parte do plano " +
                $"{PlanAccess.DisplayName(PlanAccess.MinimumPlan(feature))} " +
                "da Maré. Veja os planos para liberar.");
        PlanAccess.RequireFeature(owner, adminOptions, feature, NowUtc());
    }

    /// <summary>True se a conta tiver o recurso (avisos de marketing: sem recurso, não gera).</summary>
    public async Task<bool> HasAsync(Guid ownerId, PlanFeature feature,
        CancellationToken cancellationToken = default)
    {
        var owner = await users.GetByIdAsync(ownerId, cancellationToken);
        return owner is not null
            && PlanAccess.HasFeature(owner, adminOptions, feature, NowUtc());
    }

    private DateTime NowUtc() => timeProvider.GetUtcNow().UtcDateTime;
}
