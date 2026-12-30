namespace Parking.Application.Dtos;

/// <summary>
/// Recursos liberados pelo plano EFETIVO da conta (campo
/// <c>planFeatures</c> do perfil, GET /me): é o que o front usa para
/// mostrar cadeado nos recursos pagos. Cupons, agenda de eventos e
/// reservas são do plano Plus ou acima; pontos/recompensas, câmeras,
/// métricas do dono, avisos de marketing para quem favoritou
/// (pushMarketing) e a agenda de verdade do estúdio de beleza
/// (studioBooking) e a comanda digital (menuOrdering: pedido pelo
/// cardápio com validação no local) são do Pro/Multi. Conta administradora vem com
/// tudo true. A trava de verdade é no servidor (403 em português ao
/// criar/editar/ativar recurso sem plano) — este DTO é só a leitura
/// para a interface não oferecer o que o servidor recusaria.
/// </summary>
public record PlanFeaturesResponse(
    bool Coupons,
    bool Events,
    bool Reservations,
    bool Points,
    bool Cameras,
    bool Metrics,
    bool PushMarketing,
    bool StudioBooking,
    bool MenuOrdering);

/// <summary>
/// Administração atribui o plano de uma conta
/// (PUT /admin-api/users/{id}/plan): <paramref name="Plan"/> é o
/// código "essential", "plus", "pro" ou "multi" (caixa não importa;
/// inválido/ausente é 400 em português) e
/// <paramref name="PlanExpiresAtUtc"/> é a validade opcional em ISO
/// 8601 UTC (omitida/null = sem validade, não vence; no passado, o
/// plano efetivo cai para essential de imediato). Sem pagamento
/// online nesta etapa: a atribuição é manual, pela administração, e
/// fica registrada no log do servidor (auditoria).
/// </summary>
public record AdminUpdateUserPlanRequest(
    string? Plan,
    DateTime? PlanExpiresAtUtc = null);
