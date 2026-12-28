namespace Parking.Application.Dtos;

// Pontos e fidelidade (GET /me/points): saldo + histórico do
// livro-razão + recompensas pegáveis agora. Contrato fechado com o
// front: balance int; transactions recentes primeiro (teto 100), points
// sempre positivo e o sinal vem de type ("earn"/"spend"); rewards são
// as campanhas-recompensa ativas dentro da validade, de local ativo e
// aprovado, ordenadas por custo crescente e sem as esgotadas.

/// <summary>Um lançamento do histórico de pontos da conta.</summary>
public record PointTransactionResponse(
    Guid Id,
    /// <summary>"earn" (ganhou) ou "spend" (trocou por recompensa).</summary>
    string Type,
    /// <summary>Quantidade de pontos, sempre positiva.</summary>
    int Points,
    /// <summary>Texto pronto em português (ex.: "Cupom usado em ...").</summary>
    string Description,
    /// <summary>Nome do local do lançamento; null se não houver local.</summary>
    string? PlaceName,
    DateTime CreatedAtUtc);

/// <summary>
/// Recompensa pegável agora (campanha com pointsCost): ativa, dentro da
/// validade, local ativo e aprovado e ainda não esgotada.
/// <paramref name="Remaining"/> é quantos cupons ainda podem ser pegos
/// (limite − pegos); null = sem limite.
/// </summary>
public record PointRewardResponse(
    Guid CampaignId,
    string Title,
    string? Description,
    int PointsCost,
    Guid PlaceId,
    string PlaceName,
    DateTime EndsAtUtc,
    int? Remaining);

/// <summary>Saldo, histórico recente e recompensas disponíveis da conta.</summary>
public record MyPointsResponse(
    int Balance,
    IReadOnlyList<PointTransactionResponse> Transactions,
    IReadOnlyList<PointRewardResponse> Rewards);

/// <summary>
/// Pontos na exportação de dados da conta (GET /me/export): saldo e o
/// histórico completo no mesmo formato de /me/points (sem teto de 100 —
/// exportação é para a pessoa levar tudo que é dela).
/// </summary>
public record PointsExportResponse(
    int Balance,
    IReadOnlyList<PointTransactionResponse> Transactions);
