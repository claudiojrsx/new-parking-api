using Parking.Application.Dtos;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;

namespace Parking.Application.Common;

/// <summary>Recurso do dono travado por plano (ver <see cref="PlanAccess"/>).</summary>
public enum PlanFeature
{
    Coupons,
    Events,
    Reservations,
    Points,
    Cameras,
    Metrics,
    PushMarketing,
    /// <summary>Agenda de verdade do estúdio de beleza (serviço+profissional+grade).</summary>
    StudioBooking,
    /// <summary>Comanda digital: pedido pelo cardápio com validação no local.</summary>
    MenuOrdering,
}

/// <summary>
/// Regras do gating de planos da Maré, num lugar só: códigos da API,
/// plano efetivo (validade vencida = essential; administração pode
/// tudo), recurso mínimo de cada trava e a recusa 403 em português.
///
/// Planos por conta (preço comercial no README/página de planos):
/// essential grátis; plus libera cupons, agenda de eventos e
/// reservas; pro/multi liberam também pontos/recompensas, câmeras,
/// métricas do dono, avisos de marketing para quem favoritou
/// (pushMarketing), a agenda de verdade do estúdio de beleza
/// (studioBooking: profissionais, jornada, bloqueios e grade de
/// horários por serviço — a reserva genérica continua Plus) e a
/// comanda digital (menuOrdering: pedido pelo cardápio com validação
/// por código/QR de mesa — o cardápio em si continua sem trava). Essencial continua com mapa/busca, foto, horário,
/// cardápio/serviços, movimento e avaliações, sem trava nenhuma.
///
/// Grandfather: a trava é em CRIAR/EDITAR/ATIVAR recurso novo e em
/// ACESSAR métricas — nunca em usar o que já existe. Cupom antigo
/// continua pegável pelo visitante e validável pelo dono até expirar,
/// evento/agenda existente continua público, reserva já feita
/// continua gerenciável (confirmar/recusar/cancelar/concluir) e
/// câmera já publicada continua visível. A única exceção é pedido
/// NOVO de reserva: exige dono plus ou acima, mesmo que o local já
/// tivesse reservas ligadas antes (as pendentes/confirmadas
/// existentes o dono gerencia normalmente). Na agenda do estúdio o
/// mesmo desenho vale um degrau acima: agendamento NOVO exige dono
/// pro/multi; profissionais/bloqueios já criados continuam listáveis,
/// desativáveis e excluíveis sem plano, e agendamento já feito
/// continua gerenciável (confirmar/cancelar/remarcar). Na comanda
/// digital: ligar/configurar/aceitar pedido exige pro/multi; desligar,
/// listar, recusar/cancelar e concluir pedido já aceito é sempre
/// permitido, e pedido novo só entra com o dono pro/multi.
/// </summary>
public static class PlanAccess
{
    /// <summary>Código da API do plano: "essential"/"plus"/"pro"/"multi".</summary>
    public static string Code(AccountPlan plan) => plan switch
    {
        AccountPlan.Plus => "plus",
        AccountPlan.Pro => "pro",
        AccountPlan.Multi => "multi",
        _ => "essential",
    };

    /// <summary>Nome de exibição do plano, para a mensagem de recusa.</summary>
    public static string DisplayName(AccountPlan plan) => plan switch
    {
        AccountPlan.Plus => "Plus",
        AccountPlan.Pro => "Pro",
        AccountPlan.Multi => "Multi",
        _ => "Essencial",
    };

    /// <summary>
    /// Código informado pela administração → plano; null se ausente ou
    /// inválido (quem chama monta o 400). Caixa e espaços não importam.
    /// </summary>
    public static AccountPlan? ParseCode(string? code) =>
        code?.Trim().ToLowerInvariant() switch
        {
            "essential" => AccountPlan.Essential,
            "plus" => AccountPlan.Plus,
            "pro" => AccountPlan.Pro,
            "multi" => AccountPlan.Multi,
            _ => null,
        };

    /// <summary>
    /// Plano que vale agora: validade vencida (PlanExpiresAtUtc no
    /// passado ou exatamente agora) cai para essential. Sem validade,
    /// o plano gravado vale sem prazo. Administração NÃO entra aqui —
    /// ela é tratada em <see cref="HasFeature"/>/<see cref="Features"/>
    /// e no perfil (que mostra "multi" para admin).
    /// </summary>
    public static AccountPlan EffectivePlan(User user, DateTime nowUtc) =>
        user.PlanExpiresAtUtc is { } expires && expires <= nowUtc
            ? AccountPlan.Essential
            : user.Plan;

    /// <summary>Plano mínimo que libera o recurso.</summary>
    public static AccountPlan MinimumPlan(PlanFeature feature) => feature switch
    {
        PlanFeature.Coupons or PlanFeature.Events or PlanFeature.Reservations =>
            AccountPlan.Plus,
        _ => AccountPlan.Pro,
    };

    /// <summary>
    /// A conta pode usar o recurso agora? Administração (Admin:Emails
    /// no servidor) pode tudo, independente do plano gravado; as
    /// demais, pelo plano efetivo.
    /// </summary>
    public static bool HasFeature(User user, AdminOptions adminOptions,
        PlanFeature feature, DateTime nowUtc) =>
        adminOptions.IsAdmin(user.Email)
        || EffectivePlan(user, nowUtc) >= MinimumPlan(feature);

    /// <summary>Todos os recursos da conta, para o planFeatures do perfil.</summary>
    public static PlanFeaturesResponse Features(User user,
        AdminOptions adminOptions, DateTime nowUtc) => new(
        HasFeature(user, adminOptions, PlanFeature.Coupons, nowUtc),
        HasFeature(user, adminOptions, PlanFeature.Events, nowUtc),
        HasFeature(user, adminOptions, PlanFeature.Reservations, nowUtc),
        HasFeature(user, adminOptions, PlanFeature.Points, nowUtc),
        HasFeature(user, adminOptions, PlanFeature.Cameras, nowUtc),
        HasFeature(user, adminOptions, PlanFeature.Metrics, nowUtc),
        HasFeature(user, adminOptions, PlanFeature.PushMarketing, nowUtc),
        HasFeature(user, adminOptions, PlanFeature.StudioBooking, nowUtc),
        HasFeature(user, adminOptions, PlanFeature.MenuOrdering, nowUtc));

    /// <summary>
    /// Trava do servidor: sem o recurso, 403 em português nomeando o
    /// plano mínimo ("Este recurso faz parte do plano Plus da Maré.
    /// Veja os planos para liberar."). O front usa planFeatures para
    /// o cadeado, mas quem decide é sempre esta conferência.
    /// </summary>
    public static void RequireFeature(User user, AdminOptions adminOptions,
        PlanFeature feature, DateTime nowUtc)
    {
        if (!HasFeature(user, adminOptions, feature, nowUtc))
            throw new ForbiddenException(
                $"Este recurso faz parte do plano " +
                $"{DisplayName(MinimumPlan(feature))} da Maré. " +
                "Veja os planos para liberar.");
    }

    /// <summary>
    /// Plano/validade como o perfil mostra: código EFETIVO e validade
    /// gravada (para o front poder dizer "venceu em..."). Conta
    /// administradora mostra "multi" sem validade, com todos os
    /// recursos liberados — o plano gravado dela continua existindo e
    /// aparece na lista de usuários da administração.
    /// </summary>
    public static (string Plan, DateTime? PlanExpiresAtUtc) ProfilePlan(
        User user, AdminOptions adminOptions, DateTime nowUtc) =>
        adminOptions.IsAdmin(user.Email)
            ? (Code(AccountPlan.Multi), null)
            : (Code(EffectivePlan(user, nowUtc)),
                OwnerAccess.AsUtc(user.PlanExpiresAtUtc));
}
