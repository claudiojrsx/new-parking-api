using Parking.Domain.Exceptions;

namespace Parking.Domain.Entities;

/// <summary>
/// Lançamento do livro-razão de pontos de fidelidade da Maré: cada ganho
/// (<see cref="TypeEarn"/>) e cada troca (<see cref="TypeSpend"/>) de uma
/// conta vira uma linha aqui, com <see cref="Points"/> sempre positivo (o
/// sinal vem do tipo). O saldo da conta é materializado em
/// <see cref="User.PointsBalance"/> e anda junto, na mesma transação, com
/// o lançamento — o livro é o histórico/auditoria e a soma
/// earn − spend de uma conta é sempre o saldo dela.
///
/// Regras da v1 (ver PointsService/CouponService):
/// - Ganhar: cupom vinculado a uma conta (<see cref="CouponClaim.UserId"/>)
///   validado/resgatado pelo dono rende +10 pontos, uma vez por claim. O
///   índice único filtrado (CouponClaimId) só dos earn garante o dedupe
///   no banco: revalidar (alreadyUsed) ou corrida de validação nunca
///   credita duas vezes. Cupom anônimo usado não gera ponto. Pedido da
///   comanda digital entregue pelo dono rende os mesmos +10, uma vez por
///   pedido (<see cref="MenuOrderId"/>, índice único filtrado próprio).
/// - Gastar: campanha com <see cref="CouponCampaign.PointsCost"/> é
///   recompensa; pegar logado debita o custo na mesma transação do claim
///   (lock da linha do usuário serializa trocas simultâneas da mesma
///   conta — saldo nunca fica negativo). Índice único filtrado só dos
///   spend garante um débito por claim. Sem reembolso automático se a
///   recompensa expirar sem uso (decisão da v1, documentada no README).
///
/// <see cref="PlaceId"/>/<see cref="CampaignId"/> são referências
/// denormalizadas SEM FK de propósito: o histórico precisa sobreviver à
/// exclusão da campanha/local (o nome do local vai congelado em
/// <see cref="PlaceName"/> e a descrição já conta a história). Já
/// <see cref="CouponClaimId"/> tem FK com SET NULL: é a chave do dedupe
/// enquanto o claim existe; se o claim some (campanha excluída), o
/// lançamento fica, sem claim — e sem como ganhar/gastar de novo por ele,
/// porque o código deixou de existir. A FK da conta é CASCADE: excluir a
/// conta apaga os lançamentos dela junto.
/// </summary>
public class PointTransaction
{
    private PointTransaction() { } // EF Core

    private PointTransaction(Guid userId, string type, int points,
        string description, Guid? placeId, string? placeName,
        Guid? campaignId, Guid? couponClaimId, DateTime createdAtUtc,
        Guid? menuOrderId = null)
    {
        Id = Guid.NewGuid();
        UserId = userId;
        Type = type;
        Points = points;
        Description = description;
        PlaceId = placeId;
        PlaceName = placeName;
        CampaignId = campaignId;
        CouponClaimId = couponClaimId;
        MenuOrderId = menuOrderId;
        CreatedAtUtc = createdAtUtc;
    }

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }

    /// <summary>"earn" (ganhou) ou "spend" (trocou por recompensa).</summary>
    public string Type { get; private set; } = string.Empty;

    /// <summary>Quantidade de pontos do lançamento, sempre positiva.</summary>
    public int Points { get; private set; }

    /// <summary>Texto pronto em português para o histórico (ex.: "Cupom usado em ...").</summary>
    public string Description { get; private set; } = string.Empty;

    /// <summary>Local do lançamento (denormalizado, sem FK — ver resumo da classe).</summary>
    public Guid? PlaceId { get; private set; }

    /// <summary>Nome do local congelado no lançamento; sobrevive à exclusão do local.</summary>
    public string? PlaceName { get; private set; }

    /// <summary>Campanha do lançamento (denormalizado, sem FK).</summary>
    public Guid? CampaignId { get; private set; }

    /// <summary>
    /// Claim que gerou o lançamento: no earn, o cupom validado; no spend,
    /// o cupom-recompensa pego. Chave do dedupe (índices únicos filtrados
    /// por tipo). Null depois que o claim é excluído (FK SET NULL).
    /// </summary>
    public Guid? CouponClaimId { get; private set; }

    /// <summary>
    /// Pedido da comanda digital que gerou o lançamento (só no earn de
    /// pedido entregue). Denormalizado SEM FK, como PlaceId/CampaignId:
    /// o histórico sobrevive à exclusão do local/conta do dono e a FK
    /// criaria multiple cascade paths no SQL Server (conta → lançamento
    /// e conta → pedido → lançamento). O dedupe é o índice único
    /// filtrado sobre esta coluna.
    /// </summary>
    public Guid? MenuOrderId { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public User? User { get; private set; }
    public CouponClaim? CouponClaim { get; private set; }

    public const string TypeEarn = "earn";
    public const string TypeSpend = "spend";

    /// <summary>Pontos por cupom vinculado validado pelo dono (regra da v1).</summary>
    public const int EarnPointsPerRedeemedCoupon = 10;

    /// <summary>Pontos por pedido da comanda digital entregue pelo dono.</summary>
    public const int EarnPointsPerDeliveredMenuOrder = 10;

    public const int MaxTypeLength = 20;
    public const int MaxDescriptionLength = 300;
    public const int MaxPlaceNameLength = 160;

    /// <summary>Ganho de pontos (cupom vinculado validado no balcão).</summary>
    public static PointTransaction Earn(Guid userId, int points, string description,
        Guid? placeId, string? placeName, Guid? campaignId, Guid? couponClaimId,
        DateTime createdAtUtc) =>
        Create(userId, TypeEarn, points, description, placeId, placeName,
            campaignId, couponClaimId, createdAtUtc);

    /// <summary>Troca de pontos por uma recompensa (claim de campanha com custo).</summary>
    public static PointTransaction Spend(Guid userId, int points, string description,
        Guid? placeId, string? placeName, Guid? campaignId, Guid? couponClaimId,
        DateTime createdAtUtc) =>
        Create(userId, TypeSpend, points, description, placeId, placeName,
            campaignId, couponClaimId, createdAtUtc);

    /// <summary>Ganho de pontos (pedido da comanda digital entregue).</summary>
    public static PointTransaction EarnForMenuOrder(Guid userId, int points,
        string description, Guid? placeId, string? placeName,
        Guid menuOrderId, DateTime createdAtUtc) =>
        Create(userId, TypeEarn, points, description, placeId, placeName,
            campaignId: null, couponClaimId: null, createdAtUtc, menuOrderId);

    private static PointTransaction Create(Guid userId, string type, int points,
        string description, Guid? placeId, string? placeName,
        Guid? campaignId, Guid? couponClaimId, DateTime createdAtUtc,
        Guid? menuOrderId = null)
    {
        if (userId == Guid.Empty)
            throw new DomainException("Usuário é obrigatório.");
        if (points <= 0)
            throw new DomainException("Os pontos do lançamento devem ser positivos.");
        if (string.IsNullOrWhiteSpace(description)
            || description.Trim().Length > MaxDescriptionLength)
            throw new DomainException("Descrição do lançamento de pontos inválida.");
        if (placeName is { Length: > MaxPlaceNameLength })
            placeName = placeName[..MaxPlaceNameLength];

        return new PointTransaction(userId, type, points, description.Trim(),
            placeId, string.IsNullOrWhiteSpace(placeName) ? null : placeName.Trim(),
            campaignId, couponClaimId,
            DateTime.SpecifyKind(createdAtUtc, DateTimeKind.Utc), menuOrderId);
    }
}
