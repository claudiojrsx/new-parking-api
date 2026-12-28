using Parking.Domain.Exceptions;

namespace Parking.Domain.Entities;

/// <summary>
/// Categoria do cardápio de um quiosque de praia ou bar (ex.: "Porções",
/// "Bebidas", "Drinks"). Estacionamento não tem cardápio — a regra é da
/// Application, que recusa as rotas de cardápio para o tipo parking.
///
/// As categorias são ordenadas por <see cref="SortOrder"/> (0, 1, 2...,
/// sem buracos: reordenar/excluir renumera) e cada uma guarda seus
/// <see cref="MenuItem"/>s. Excluir a categoria exclui os itens em
/// cascata (FK) — os arquivos de foto dos itens são apagados pela
/// Application.
/// </summary>
public class MenuCategory
{
    private MenuCategory() { } // EF Core

    private MenuCategory(Guid parkingLotId, string name, int sortOrder, DateTime nowUtc)
    {
        Id = Guid.NewGuid();
        ParkingLotId = parkingLotId;
        Name = name;
        SortOrder = sortOrder;
        CreatedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    public Guid Id { get; private set; }
    public Guid ParkingLotId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    /// <summary>Posição no cardápio (0 = primeira). Sem buracos.</summary>
    public int SortOrder { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    public ParkingLot? ParkingLot { get; private set; }
    public ICollection<MenuItem> Items { get; private set; } = new List<MenuItem>();

    /// <summary>Nome da categoria: 2–80 caracteres depois de aparar.</summary>
    public const int MinNameLength = 2;
    public const int MaxNameLength = 80;

    public static MenuCategory Create(Guid parkingLotId, string name, int sortOrder,
        DateTime nowUtc)
    {
        if (parkingLotId == Guid.Empty)
            throw new DomainException("Local é obrigatório.");
        if (sortOrder < 0)
            throw new DomainException("Ordem da categoria não pode ser negativa.");
        return new MenuCategory(parkingLotId, ValidateName(name), sortOrder,
            DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc));
    }

    public void Rename(string name, DateTime nowUtc)
    {
        Name = ValidateName(name);
        UpdatedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    /// <summary>Move a categoria para outra posição do cardápio.</summary>
    public void SetSortOrder(int sortOrder)
    {
        if (sortOrder < 0)
            throw new DomainException("Ordem da categoria não pode ser negativa.");
        SortOrder = sortOrder;
    }

    private static string ValidateName(string? name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length is < MinNameLength or > MaxNameLength)
            throw new DomainException(
                $"Nome da categoria deve ter de {MinNameLength} a {MaxNameLength} caracteres.");
        return trimmed;
    }
}
