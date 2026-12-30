using Parking.Domain.Exceptions;

namespace Parking.Domain.Entities;

/// <summary>
/// Grupo de adicionais de UM item do cardápio (pacote "Goomer" da
/// comanda): ex. "Tamanho" (obrigatório, escolher 1: P +R$ 0, M +R$ 8,
/// G +R$ 15 — o preço base do item é o do menor tamanho e cada opção
/// soma o seu <see cref="MenuItemOption.PriceDelta"/>) ou "Adicionais"
/// (opcional, até 3: bacon +R$ 6, queijo extra +R$ 5...). O grupo é
/// POR ITEM, de propósito sem reuso entre itens: editar o "Tamanho" da
/// pizza não mexe no da porção, e excluir o item apaga os grupos dele
/// em cascata. Grupo sem opção nenhuma pode existir no editor (o dono
/// monta em etapas), mas grupo obrigatório sem opção disponível torna
/// o item não pedível na comanda (regra da Application, erro claro).
///
/// <see cref="Required"/> + <see cref="MinSelections"/>/
/// <see cref="MaxSelections"/>: o servidor confere a quantidade
/// escolhida por grupo a cada pedido. Obrigatório exige
/// MinSelections ≥ 1; MaxSelections ≥ 1 e ≥ MinSelections. Teto de
/// <see cref="MaxGroupsPerItem"/> grupos por item e de
/// <see cref="MenuItemOption.MaxOptionsPerGroup"/> opções por grupo
/// (tetos conferidos na Application, como os do cardápio).
/// </summary>
public class MenuItemOptionGroup
{
    /// <summary>Teto de grupos de adicionais por item (Application).</summary>
    public const int MaxGroupsPerItem = 10;
    public const int MinNameLength = 1;
    public const int MaxNameLength = 80;
    /// <summary>Teto de Min/MaxSelections (não faz sentido passar disso).</summary>
    public const int MaxSelectionsLimit = 50;

    private MenuItemOptionGroup() { } // EF Core

    private MenuItemOptionGroup(Guid menuItemId, string name, bool required,
        int minSelections, int maxSelections, int sortOrder, DateTime nowUtc)
    {
        Id = Guid.NewGuid();
        MenuItemId = menuItemId;
        Name = name;
        Required = required;
        MinSelections = minSelections;
        MaxSelections = maxSelections;
        SortOrder = sortOrder;
        CreatedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    public Guid Id { get; private set; }
    public Guid MenuItemId { get; private set; }
    /// <summary>Nome do grupo como o cliente vê ("Tamanho", "Adicionais").</summary>
    public string Name { get; private set; } = string.Empty;
    /// <summary>true = o cliente precisa escolher neste grupo para pedir.</summary>
    public bool Required { get; private set; }
    /// <summary>Mínimo de opções escolhidas (obrigatório: pelo menos 1).</summary>
    public int MinSelections { get; private set; }
    /// <summary>Máximo de opções escolhidas neste grupo.</summary>
    public int MaxSelections { get; private set; }
    /// <summary>Posição entre os grupos do item (0 = primeiro). Sem buracos.</summary>
    public int SortOrder { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    public MenuItem? MenuItem { get; private set; }
    public ICollection<MenuItemOption> Options { get; private set; } =
        new List<MenuItemOption>();

    /// <summary>
    /// Mínimo que vale no pedido: grupo obrigatório nunca aceita zero,
    /// mesmo se um dado antigo tiver MinSelections 0.
    /// </summary>
    public int EffectiveMinSelections =>
        Required ? Math.Max(1, MinSelections) : MinSelections;

    public static MenuItemOptionGroup Create(Guid menuItemId, string name,
        bool required, int minSelections, int maxSelections, int sortOrder,
        DateTime nowUtc)
    {
        if (menuItemId == Guid.Empty)
            throw new DomainException("Item do cardápio é obrigatório.");
        if (sortOrder < 0)
            throw new DomainException("Ordem do grupo não pode ser negativa.");
        ValidateSelections(required, minSelections, maxSelections);
        return new MenuItemOptionGroup(menuItemId, ValidateName(name),
            required, minSelections, maxSelections, sortOrder,
            DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc));
    }

    public void Update(string name, bool required, int minSelections,
        int maxSelections, DateTime nowUtc)
    {
        ValidateSelections(required, minSelections, maxSelections);
        Name = ValidateName(name);
        Required = required;
        MinSelections = minSelections;
        MaxSelections = maxSelections;
        UpdatedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    /// <summary>Move o grupo para outra posição entre os grupos do item.</summary>
    public void SetSortOrder(int sortOrder)
    {
        if (sortOrder < 0)
            throw new DomainException("Ordem do grupo não pode ser negativa.");
        SortOrder = sortOrder;
    }

    private static void ValidateSelections(bool required, int minSelections,
        int maxSelections)
    {
        if (minSelections < 0 || minSelections > MaxSelectionsLimit)
            throw new DomainException(
                $"O mínimo de escolhas do grupo (minSelections) deve ser de " +
                $"0 a {MaxSelectionsLimit}.");
        if (maxSelections < 1 || maxSelections > MaxSelectionsLimit)
            throw new DomainException(
                $"O máximo de escolhas do grupo (maxSelections) deve ser de " +
                $"1 a {MaxSelectionsLimit}.");
        if (maxSelections < minSelections)
            throw new DomainException(
                "O máximo de escolhas do grupo (maxSelections) não pode " +
                "ser menor que o mínimo (minSelections).");
        if (required && minSelections < 1)
            throw new DomainException(
                "Grupo obrigatório precisa de minSelections de pelo menos 1.");
    }

    private static string ValidateName(string? name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length is < MinNameLength or > MaxNameLength)
            throw new DomainException(
                $"Nome do grupo de adicionais deve ter de {MinNameLength} " +
                $"a {MaxNameLength} caracteres.");
        return trimmed;
    }
}

/// <summary>
/// Opção dentro de um <see cref="MenuItemOptionGroup"/>: nome +
/// <see cref="PriceDelta"/> que SOMA ao preço base do item (nunca
/// negativo — desconto não é adicional; tamanho menor é o preço base
/// e os maiores somam). <see cref="IsAvailable"/> false = opção
/// esgotada: some do cardápio público e não entra no pedido, mas
/// continua no editor do dono para voltar depois.
/// </summary>
public class MenuItemOption
{
    /// <summary>Teto de opções por grupo (Application).</summary>
    public const int MaxOptionsPerGroup = 50;
    public const int MinNameLength = 1;
    public const int MaxNameLength = 80;
    /// <summary>Delta máximo de uma opção (mesmo teto do preço do item).</summary>
    public const decimal MaxPriceDelta = MenuItem.MaxPrice;

    private MenuItemOption() { } // EF Core

    private MenuItemOption(Guid groupId, string name, decimal priceDelta,
        bool isAvailable, int sortOrder, DateTime nowUtc)
    {
        Id = Guid.NewGuid();
        GroupId = groupId;
        Name = name;
        PriceDelta = priceDelta;
        IsAvailable = isAvailable;
        SortOrder = sortOrder;
        CreatedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    public Guid Id { get; private set; }
    public Guid GroupId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    /// <summary>Quanto soma ao preço base do item (≥ 0; 0 = incluso).</summary>
    public decimal PriceDelta { get; private set; }
    /// <summary>false = opção esgotada (fora do público e do pedido).</summary>
    public bool IsAvailable { get; private set; }
    /// <summary>Posição dentro do grupo (0 = primeira). Sem buracos.</summary>
    public int SortOrder { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    public MenuItemOptionGroup? Group { get; private set; }

    public static MenuItemOption Create(Guid groupId, string name,
        decimal priceDelta, bool isAvailable, int sortOrder, DateTime nowUtc)
    {
        if (groupId == Guid.Empty)
            throw new DomainException("Grupo de adicionais é obrigatório.");
        if (sortOrder < 0)
            throw new DomainException("Ordem da opção não pode ser negativa.");
        return new MenuItemOption(groupId, ValidateName(name),
            ValidatePriceDelta(priceDelta), isAvailable, sortOrder,
            DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc));
    }

    public void Update(string name, decimal priceDelta, bool isAvailable,
        DateTime nowUtc)
    {
        Name = ValidateName(name);
        PriceDelta = ValidatePriceDelta(priceDelta);
        IsAvailable = isAvailable;
        UpdatedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    /// <summary>Move a opção para outra posição dentro do grupo.</summary>
    public void SetSortOrder(int sortOrder)
    {
        if (sortOrder < 0)
            throw new DomainException("Ordem da opção não pode ser negativa.");
        SortOrder = sortOrder;
    }

    private static string ValidateName(string? name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length is < MinNameLength or > MaxNameLength)
            throw new DomainException(
                $"Nome da opção deve ter de {MinNameLength} a " +
                $"{MaxNameLength} caracteres.");
        return trimmed;
    }

    private static decimal ValidatePriceDelta(decimal priceDelta)
    {
        if (priceDelta < 0 || priceDelta > MaxPriceDelta)
            throw new DomainException(
                "O valor adicional da opção (priceDelta) deve estar entre " +
                "0 e 9999,99 — adicional soma ao preço, nunca desconta.");
        if (decimal.Round(priceDelta, 2) != priceDelta)
            throw new DomainException(
                "O valor adicional da opção (priceDelta) deve ter no " +
                "máximo 2 casas decimais (ex.: 6,00).");
        return priceDelta;
    }
}
