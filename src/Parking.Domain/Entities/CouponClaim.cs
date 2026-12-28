using Parking.Domain.Exceptions;

namespace Parking.Domain.Entities;

/// <summary>
/// Cupom pego por um visitante: um código único por aparelho por campanha
/// — e, para quem pegou logado (ou fundiu o aparelho na conta depois), um
/// por conta por campanha também (<see cref="UserId"/> opcional; null =
/// cupom anônimo, só do aparelho, como sempre foi). O front guarda um token aleatório no aparelho e o envia no
/// header <c>X-Device-Token</c> ao pegar; aqui só o hash SHA-256 dele é
/// gravado (<see cref="DeviceTokenHash"/>) — nunca o token, nunca IP ou
/// user-agent, mesmo padrão das avaliações. Pegar de novo com o mesmo
/// aparelho devolve o mesmo código (índice único campanha + hash).
///
/// <see cref="ParkingLotId"/> é denormalizado (o local da campanha) para a
/// validação do dono e o "meus cupons" não precisarem de join — mas a FK
/// dele é Restrict, não Cascade: campanha já cai em cascata do local e o
/// claim cai em cascata da campanha, então um segundo caminho em cascata
/// local → claim quebraria no SQL Server (multiple cascade paths). Na
/// prática o local é excluído logicamente (IsActive), então nada se perde.
///
/// O código é curto e legível para o visitante mostrar/ditar no balcão:
/// <c>MARE-XXXX-XXXX</c> com alfabeto sem caracteres ambíguos (sem I, L, O,
/// 0, 1), gerado com RNG criptográfico na Application, único no banco.
/// <see cref="RedeemedAtUtc"/> null = ainda não usado; preenchido uma única
/// vez na validação do dono (uso único).
/// </summary>
public class CouponClaim
{
    private CouponClaim() { } // EF Core

    private CouponClaim(Guid campaignId, Guid parkingLotId, string code,
        string deviceTokenHash, DateTime claimedAtUtc, Guid? userId)
    {
        Id = Guid.NewGuid();
        CampaignId = campaignId;
        ParkingLotId = parkingLotId;
        Code = code;
        DeviceTokenHash = deviceTokenHash;
        ClaimedAtUtc = claimedAtUtc;
        RedeemedAtUtc = null;
        UserId = userId;
    }

    public Guid Id { get; private set; }
    public Guid CampaignId { get; private set; }
    /// <summary>Local da campanha (denormalizado; FK Restrict — ver resumo da classe).</summary>
    public Guid ParkingLotId { get; private set; }
    /// <summary>Código legível único, formato MARE-XXXX-XXXX (maiúsculas, com hífens).</summary>
    public string Code { get; private set; } = string.Empty;
    /// <summary>Hash SHA-256 (hex) do token do aparelho. O token em si nunca é gravado.</summary>
    public string DeviceTokenHash { get; private set; } = string.Empty;
    public DateTime ClaimedAtUtc { get; private set; }
    /// <summary>Quando o dono validou/resgatou (UTC); null = ainda não usado.</summary>
    public DateTime? RedeemedAtUtc { get; private set; }
    /// <summary>
    /// Conta dona do cupom, quando ele foi pego logado ou vinculado depois
    /// (merge do aparelho no login). Null = cupom anônimo, só do aparelho.
    /// Índice único filtrado (CampaignId, UserId) garante um por conta por
    /// campanha sem impedir vários anônimos (UserId null).
    /// </summary>
    public Guid? UserId { get; private set; }

    public CouponCampaign? Campaign { get; private set; }
    public ParkingLot? ParkingLot { get; private set; }
    public User? User { get; private set; }

    /// <summary>Tamanho do código gravado ("MARE-XXXX-XXXX").</summary>
    public const int CodeLength = 14;

    public static CouponClaim Create(Guid campaignId, Guid parkingLotId, string code,
        string deviceTokenHash, DateTime claimedAtUtc, Guid? userId = null)
    {
        if (campaignId == Guid.Empty)
            throw new DomainException("Campanha é obrigatória.");
        if (parkingLotId == Guid.Empty)
            throw new DomainException("Local é obrigatório.");
        if (string.IsNullOrWhiteSpace(code))
            throw new DomainException("Código do cupom é obrigatório.");
        if (string.IsNullOrWhiteSpace(deviceTokenHash))
            throw new DomainException("Token do aparelho é obrigatório.");

        return new CouponClaim(campaignId, parkingLotId, code.Trim().ToUpperInvariant(),
            deviceTokenHash, DateTime.SpecifyKind(claimedAtUtc, DateTimeKind.Utc), userId);
    }

    /// <summary>
    /// Marca o resgate (validação do dono). Uso único: quem chama confere
    /// antes se já foi resgatado para responder "já usado" sem tocar aqui.
    /// </summary>
    /// <summary>
    /// Vincula o cupom a uma conta (pegou logado depois de já ter pego no
    /// aparelho, ou merge no login). Quem chama confere antes que ele está
    /// sem dono — vínculo nunca é roubado de outra conta.
    /// </summary>
    public void LinkToUser(Guid userId)
    {
        if (userId == Guid.Empty)
            throw new DomainException("Usuário é obrigatório.");
        UserId = userId;
    }

    /// <summary>
    /// Desvincula da conta (exclusão de conta): o cupom volta a ser só do
    /// aparelho, com o mesmo código — um cupom já emitido continua
    /// validável no balcão, sem dono e sem dado pessoal.
    /// </summary>
    public void UnlinkFromUser() => UserId = null;

    public void Redeem(DateTime nowUtc) =>
        RedeemedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
}
