using Parking.Domain.Exceptions;

namespace Parking.Domain.Entities;

/// <summary>
/// Campanha de cupom de um local (estacionamento, quiosque ou bar — qualquer
/// tipo): o dono anuncia uma vantagem ("10% na primeira hora", "caipirinha em
/// dobro"...) com janela de validade e, opcionalmente, um limite total.
///
/// O limite (<see cref="UsageLimit"/>) é de cupons <b>pegos</b> (claims), não
/// de resgates: é o teto que o dono enxerga na tela ("restam X") e o que
/// protege a promoção de ser pega por gente demais. Quem pegou dentro do
/// limite pode resgatar até o fim da janela — a validação só devolve
/// "esgotado" se o dono reduzir o limite depois, abaixo dos resgates já
/// feitos. Null = sem limite.
///
/// <see cref="IsActive"/> false = pausada pelo dono (some do público e a
/// validação recusa, mas os códigos já pegos continuam existindo e voltam a
/// valer se ele reativar dentro da janela). Excluir a campanha exclui os
/// cupons pegos em cascata; excluir o local (exclusão lógica) não apaga nada.
///
/// Pontos e fidelidade: <see cref="PointsCost"/> null (ou 0 na entrada,
/// normalizado para null) é a campanha normal de sempre, pegável sem
/// login. Com custo (10 a 10000) a campanha vira <b>recompensa</b>: só
/// quem está logado e tem saldo pega, debitando os pontos na mesma
/// transação do claim (ver PointTransaction/CouponService). Editar o
/// custo não mexe em cupom já pego nem devolve ponto de quem já trocou.
/// </summary>
public class CouponCampaign
{
    private CouponCampaign() { } // EF Core

    private CouponCampaign(Guid parkingLotId, string title, string? description,
        DateTime? startsAtUtc, DateTime endsAtUtc, int? usageLimit, bool isActive,
        int? pointsCost, DateTime nowUtc)
    {
        Id = Guid.NewGuid();
        ParkingLotId = parkingLotId;
        Title = title;
        Description = description;
        StartsAtUtc = startsAtUtc;
        EndsAtUtc = endsAtUtc;
        UsageLimit = usageLimit;
        IsActive = isActive;
        PointsCost = pointsCost;
        CreatedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    public Guid Id { get; private set; }
    public Guid ParkingLotId { get; private set; }
    /// <summary>Vantagem anunciada (3–80 caracteres), ex.: "10% na primeira hora".</summary>
    public string Title { get; private set; } = string.Empty;
    /// <summary>Regras/detalhes opcionais (até 300 caracteres); null = sem regras escritas.</summary>
    public string? Description { get; private set; }
    /// <summary>Início da janela (UTC); null = vale desde já (desde a criação).</summary>
    public DateTime? StartsAtUtc { get; private set; }
    /// <summary>Fim da janela (UTC, obrigatório): depois disso o cupom expira.</summary>
    public DateTime EndsAtUtc { get; private set; }
    /// <summary>Limite total de cupons pegos (claims); null = sem limite.</summary>
    public int? UsageLimit { get; private set; }
    /// <summary>false = pausada pelo dono (some do público; validação recusa).</summary>
    public bool IsActive { get; private set; }
    /// <summary>
    /// Custo em pontos de fidelidade para pegar o cupom; null = campanha
    /// normal (sem custo, pegável sem login). Preenchido (10–10000) =
    /// recompensa: só logado com saldo pega, debitando ao pegar.
    /// </summary>
    public int? PointsCost { get; private set; }

    /// <summary>True quando a campanha é recompensa de pontos (custo positivo).</summary>
    public bool IsReward => PointsCost is > 0;
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    public ParkingLot? ParkingLot { get; private set; }

    public const int MinTitleLength = 3;
    public const int MaxTitleLength = 80;
    public const int MaxDescriptionLength = 300;
    public const int MinUsageLimit = 1;
    public const int MaxUsageLimit = 100000;
    public const int MinPointsCost = 10;
    public const int MaxPointsCost = 10000;

    public static CouponCampaign Create(Guid parkingLotId, string title,
        string? description, DateTime? startsAtUtc, DateTime endsAtUtc,
        int? usageLimit, bool isActive, DateTime nowUtc, int? pointsCost = null)
    {
        if (parkingLotId == Guid.Empty)
            throw new DomainException("Local é obrigatório.");
        Validate(title, description, startsAtUtc, endsAtUtc, usageLimit, pointsCost);
        return new CouponCampaign(parkingLotId, title.Trim(), TrimOrNull(description),
            AsUtc(startsAtUtc), AsUtc(endsAtUtc)!.Value, usageLimit, isActive,
            NormalizePointsCost(pointsCost), AsUtc(nowUtc)!.Value);
    }

    /// <summary>Edição completa pelo dono (PUT): substitui os campos da campanha.</summary>
    public void Update(string title, string? description, DateTime? startsAtUtc,
        DateTime endsAtUtc, int? usageLimit, bool isActive, DateTime nowUtc,
        int? pointsCost = null)
    {
        Validate(title, description, startsAtUtc, endsAtUtc, usageLimit, pointsCost);
        Title = title.Trim();
        Description = TrimOrNull(description);
        StartsAtUtc = AsUtc(startsAtUtc);
        EndsAtUtc = AsUtc(endsAtUtc)!.Value;
        UsageLimit = usageLimit;
        IsActive = isActive;
        PointsCost = NormalizePointsCost(pointsCost);
        UpdatedAtUtc = AsUtc(nowUtc)!.Value;
    }

    /// <summary>Pausa/reativa sem mexer no resto (PATCH .../active).</summary>
    public void SetActive(bool isActive, DateTime nowUtc)
    {
        IsActive = isActive;
        UpdatedAtUtc = AsUtc(nowUtc)!.Value;
    }

    /// <summary>0 na entrada é campanha normal, igual a null (gravado como null).</summary>
    private static int? NormalizePointsCost(int? pointsCost) =>
        pointsCost is > 0 ? pointsCost : null;

    private static void Validate(string? title, string? description,
        DateTime? startsAtUtc, DateTime endsAtUtc, int? usageLimit,
        int? pointsCost)
    {
        var trimmedTitle = title?.Trim() ?? string.Empty;
        if (trimmedTitle.Length < MinTitleLength)
            throw new DomainException(
                $"O título do cupom deve ter pelo menos {MinTitleLength} caracteres.");
        if (trimmedTitle.Length > MaxTitleLength)
            throw new DomainException(
                $"O título do cupom deve ter no máximo {MaxTitleLength} caracteres.");
        if (description?.Trim() is { Length: > MaxDescriptionLength })
            throw new DomainException(
                $"A descrição/regras do cupom deve ter no máximo {MaxDescriptionLength} caracteres.");
        if (startsAtUtc is { } starts && AsUtc(starts) >= AsUtc(endsAtUtc))
            throw new DomainException(
                "O início da campanha deve ser antes do fim (startsAt < endsAt).");
        if (usageLimit is { } limit && (limit < MinUsageLimit || limit > MaxUsageLimit))
            throw new DomainException(
                $"O limite de cupons (usageLimit) deve ser de {MinUsageLimit} a {MaxUsageLimit}, ou null para sem limite.");
        if (pointsCost is { } cost && cost != 0
            && (cost < MinPointsCost || cost > MaxPointsCost))
            throw new DomainException(
                $"O custo em pontos (pointsCost) deve ser de {MinPointsCost} a {MaxPointsCost}, " +
                "ou null/0 para campanha normal, sem custo de pontos.");
    }

    private static string? TrimOrNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Instante como UTC: Local converte, Unspecified é lido como UTC (JSON com Z).</summary>
    private static DateTime? AsUtc(DateTime? value) => value switch
    {
        null => null,
        { Kind: DateTimeKind.Utc } utc => utc,
        { Kind: DateTimeKind.Local } local => local.ToUniversalTime(),
        { } unspecified => DateTime.SpecifyKind(unspecified, DateTimeKind.Utc),
    };
}
