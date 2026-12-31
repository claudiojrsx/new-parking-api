namespace Parking.Application.Dtos;

/// <summary>
/// Avaliação enviada pelo visitante, sem login. <paramref name="ReviewerToken"/>
/// é o token aleatório que o front guarda no aparelho (localStorage): o
/// servidor grava só o hash SHA-256 dele. Reenviar com o mesmo token
/// atualiza a própria avaliação em vez de duplicar.
/// </summary>
public record UpsertReviewRequest(
    int Rating,
    string? AuthorName,
    string? Comment,
    string? ReviewerToken);

/// <summary>
/// Moderação do dono: ocultar/reexibir e/ou responder. Campo omitido/null
/// não mexe; <paramref name="OwnerResponse"/> vazio ("") limpa a resposta.
/// O dono não edita nota/comentário do visitante nem apaga a avaliação.
/// </summary>
public record ModerateReviewRequest(bool? IsHidden, string? OwnerResponse);

/// <summary>
/// Uma avaliação, como aparece no detalhe público e na área do dono.
/// <paramref name="AuthorAvatarUrl"/> é a foto de perfil da conta
/// autora (POST /me/avatar); null quando a avaliação é anônima (só do
/// aparelho, sem conta) ou a conta não tem foto. O e-mail/id da conta
/// continuam nunca aparecendo aqui.
/// </summary>
public record ReviewResponse(
    Guid Id,
    Guid ParkingLotId,
    int Rating,
    string AuthorName,
    string? Comment,
    /// <summary>Resposta pública do dono; null = ainda sem resposta.</summary>
    string? OwnerResponse,
    DateTime? OwnerRespondedAtUtc,
    /// <summary>Só faz sentido na área do dono: oculta some do público e da média.</summary>
    bool IsHidden,
    /// <summary>True quando o visitante editou depois de publicar.</summary>
    bool IsEdited,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    string? AuthorAvatarUrl = null);

/// <summary>Quantas avaliações visíveis têm cada nota (distribuição 5 → 1).</summary>
public record RatingDistributionItemResponse(int Rating, int Count);

/// <summary>
/// Página de avaliações de um estacionamento com o resumo (média e
/// distribuição só das visíveis). Na área do dono, <paramref name="TotalCount"/>
/// inclui as ocultas e <paramref name="HiddenCount"/> diz quantas são; no
/// público, os dois contam só as visíveis (HiddenCount = 0).
/// </summary>
public record ParkingLotReviewsResponse(
    Guid ParkingLotId,
    /// <summary>Média das avaliações visíveis (1 casa); null sem nenhuma.</summary>
    double? AverageRating,
    /// <summary>Quantidade de avaliações visíveis.</summary>
    int ReviewCount,
    int HiddenCount,
    int TotalCount,
    IReadOnlyList<RatingDistributionItemResponse> RatingDistribution,
    int Page,
    int PageSize,
    int TotalPages,
    IReadOnlyList<ReviewResponse> Items);

/// <summary>Agregado de avaliações visíveis de um lote (média/contagem dos cards).</summary>
public record ReviewAggregate(Guid ParkingLotId, double? AverageRating, int ReviewCount);
