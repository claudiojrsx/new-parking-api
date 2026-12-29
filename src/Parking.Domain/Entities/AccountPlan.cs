namespace Parking.Domain.Entities;

/// <summary>
/// Plano da conta do dono na Maré (gating de recursos por conta, não por
/// local). Códigos da API e texto gravado na coluna <c>Plan</c> de
/// <c>Users</c>: "essential"/"plus"/"pro"/"multi" (o mapeamento fica na
/// configuração do EF, na Infrastructure — mesmo padrão de
/// <see cref="PlaceType"/> e <see cref="OwnerAccessStatus"/>).
///
/// - <see cref="Essential"/>: grátis. Mapa/busca, foto, horário,
///   cardápio/serviços, movimento e avaliações, sem trava.
/// - <see cref="Plus"/>: R$ 29,90/mês por local. Libera cupons, agenda
///   de eventos e reservas.
/// - <see cref="Pro"/>: R$ 49,90/mês por local. Tudo do Plus e mais
///   pontos/recompensas, câmeras, métricas do dono e avisos de
///   marketing para quem favoritou (pushMarketing).
/// - <see cref="Multi"/>: R$ 99,90/mês por conta, recursos do Pro em
///   até 10 locais da conta. O teto de 10 é comercial (acima disso, a
///   pessoa fala com a equipe): NÃO há bloqueio técnico de criação de
///   local, para não quebrar contas existentes com muitos locais.
///
/// A ordem dos valores é a hierarquia dos planos (Essential &lt; Plus
/// &lt; Pro &lt; Multi) e a Application compara por ela. Conta nova e
/// conta existente nascem <see cref="Essential"/> (default da coluna);
/// quem atribui plano pago é a administração, manualmente (sem
/// pagamento online nesta etapa). Plano com validade vencida
/// (<see cref="User.PlanExpiresAtUtc"/>) vale como Essential na hora
/// de conferir o recurso — o conteúdo já criado continua válido e
/// visível (grandfather; ver README, seção de planos). Conta
/// administradora (Admin:Emails no servidor) pode tudo, independente
/// do plano gravado — isso é regra da Application, não deste enum.
/// </summary>
public enum AccountPlan
{
    // Essential = 0 de propósito: é o valor padrão do CLR e o default
    // da coluna. Conta nova/existente nasce Essential sem definir nada.
    Essential = 0,
    Plus = 1,
    Pro = 2,
    Multi = 3,
}
