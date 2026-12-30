using Parking.Domain.Exceptions;

namespace Parking.Domain.Entities;

/// <summary>
/// Item do cardápio de um quiosque de praia ou bar (ex.: "Porção de
/// camarão", R$ 89,90). Pertence a uma <see cref="MenuCategory"/> (FK com
/// cascata: excluir a categoria exclui os itens) e carrega também o
/// <see cref="ParkingLotId"/> denormalizado — é o que permite contar os
/// itens do local (teto de 200, hasMenu/menuItemCount dos cards) e
/// conferir a posse sem join pela categoria. A FK do lote é Restrict de
/// propósito: cascade nos dois caminhos (lote → itens e lote →
/// categorias → itens) é recusado pelo SQL Server (multiple cascade
/// paths); a exclusão do local é lógica (IsActive), então nada se perde.
///
/// <see cref="StockQuantity"/> é o estoque finito opcional da comanda
/// (null = ilimitado, o comportamento de sempre): o pedido baixa o
/// estoque na criação, cancelar/recusar devolve uma única vez e
/// estoque zerado mostra o item esgotado (<see cref="IsSoldOut"/>),
/// igual ao <see cref="IsAvailable"/> desligado pelo dono. Adicionais
/// do item (grupos/opções) vivem em <see cref="MenuItemOptionGroup"/>.
///
/// <see cref="Price"/> 0 significa "consultar" (preço variável, ex.:
/// peixe do dia por peso) — o front mostra "consultar" em vez de
/// R$ 0,00. <see cref="PhotoUrl"/> é a URL pública do upload
/// (/uploads/parking-lots/{id}/{guid}.ext no Local, absoluta do
/// bucket no S3), o mesmo storage da
/// galeria.
/// </summary>
public class MenuItem
{
    private MenuItem() { } // EF Core

    private MenuItem(Guid categoryId, Guid parkingLotId, string name, string? description,
        decimal price, bool isAvailable, bool isFeatured, int sortOrder, DateTime nowUtc,
        int durationMinutes = DefaultDurationMinutes)
    {
        Id = Guid.NewGuid();
        CategoryId = categoryId;
        ParkingLotId = parkingLotId;
        Name = name;
        Description = description;
        Price = price;
        IsAvailable = isAvailable;
        IsFeatured = isFeatured;
        SortOrder = sortOrder;
        DurationMinutes = durationMinutes;
        CreatedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    public Guid Id { get; private set; }
    public Guid CategoryId { get; private set; }
    /// <summary>Lote dono do cardápio (denormalizado; ver resumo da classe).</summary>
    public Guid ParkingLotId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    /// <summary>Preço em reais; 0 = "consultar" (preço variável).</summary>
    public decimal Price { get; private set; }
    /// <summary>false = esgotado no momento (continua visível no cardápio).</summary>
    public bool IsAvailable { get; private set; }
    /// <summary>true = destaque do cardápio (o front realça).</summary>
    public bool IsFeatured { get; private set; }
    /// <summary>Posição dentro da categoria (0 = primeiro). Sem buracos.</summary>
    public int SortOrder { get; private set; }
    /// <summary>
    /// Duração do serviço em minutos (5–480, padrão 30): é o tempo que o
    /// agendamento de estúdio de beleza ocupa na agenda do profissional.
    /// Nos demais tipos é só informação do cardápio (não muda reserva
    /// genérica nenhuma); itens antigos migram para o padrão 30.
    /// </summary>
    public int DurationMinutes { get; private set; } = DefaultDurationMinutes;

    /// <summary>
    /// Estoque finito da comanda; null = ilimitado (padrão). O dono
    /// define/repõe no editor do cardápio; o pedido baixa ao criar e
    /// cancelar/recusar devolve (regras e lock na Application).
    /// </summary>
    public int? StockQuantity { get; private set; }

    /// <summary>Foto do item (URL /uploads/... ou absoluta); null = sem foto.</summary>
    public string? PhotoUrl { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    public MenuCategory? Category { get; private set; }
    public ParkingLot? ParkingLot { get; private set; }
    /// <summary>Grupos de adicionais do item (só dele, sem reuso).</summary>
    public ICollection<MenuItemOptionGroup> OptionGroups { get; private set; } =
        new List<MenuItemOptionGroup>();

    /// <summary>
    /// Esgotado para o cliente: dono desligou a disponibilidade OU o
    /// estoque finito chegou a zero. Calculado, não é coluna.
    /// </summary>
    public bool IsSoldOut => !IsAvailable || StockQuantity == 0;

    /// <summary>Nome do item: 2–80 caracteres depois de aparar.</summary>
    public const int MinNameLength = 2;
    public const int MaxNameLength = 80;
    /// <summary>Descrição opcional: até 300 caracteres.</summary>
    public const int MaxDescriptionLength = 300;
    /// <summary>Preço máximo de um item (0 = consultar).</summary>
    public const decimal MaxPrice = 9999.99m;
    /// <summary>Duração padrão do serviço quando não informada (30 min).</summary>
    public const int DefaultDurationMinutes = 30;
    public const int MinDurationMinutes = 5;
    public const int MaxDurationMinutes = 480;
    /// <summary>Teto do estoque finito (null = ilimitado).</summary>
    public const int MaxStockQuantity = 100_000;

    public static MenuItem Create(Guid categoryId, Guid parkingLotId, string name,
        string? description, decimal price, bool isAvailable, bool isFeatured,
        int sortOrder, DateTime nowUtc,
        int durationMinutes = DefaultDurationMinutes,
        int? stockQuantity = null)
    {
        if (categoryId == Guid.Empty)
            throw new DomainException("Categoria é obrigatória.");
        if (parkingLotId == Guid.Empty)
            throw new DomainException("Local é obrigatório.");
        if (sortOrder < 0)
            throw new DomainException("Ordem do item não pode ser negativa.");
        var item = new MenuItem(categoryId, parkingLotId, ValidateName(name),
            ValidateDescription(description), ValidatePrice(price),
            isAvailable, isFeatured, sortOrder,
            DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc),
            ValidateDuration(durationMinutes));
        item.StockQuantity = ValidateStockQuantity(stockQuantity);
        return item;
    }

    /// <summary>Edita os campos do item (categoria e ordem são métodos próprios).</summary>
    public void Update(string name, string? description, decimal price,
        bool isAvailable, bool isFeatured, DateTime nowUtc,
        int? durationMinutes = null,
        int? stockQuantity = null, bool clearStockQuantity = false)
    {
        Name = ValidateName(name);
        Description = ValidateDescription(description);
        Price = ValidatePrice(price);
        IsAvailable = isAvailable;
        IsFeatured = isFeatured;
        // Omitido na edição preserva a duração atual (cliente antigo não
        // reseta o serviço para o padrão sem querer).
        if (durationMinutes is { } duration)
            DurationMinutes = ValidateDuration(duration);
        // Estoque: omitido preserva; valor define/repõe;
        // clearStockQuantity volta para ilimitado (null).
        if (clearStockQuantity)
            StockQuantity = null;
        else if (stockQuantity is not null)
            StockQuantity = ValidateStockQuantity(stockQuantity);
        UpdatedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    /// <summary>Define/repõe o estoque finito (null = ilimitado). Seed/ajuste.</summary>
    public void SetStockQuantity(int? stockQuantity, DateTime nowUtc)
    {
        StockQuantity = ValidateStockQuantity(stockQuantity);
        UpdatedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    /// <summary>
    /// Baixa de estoque do pedido (Application já conferiu saldo com a
    /// linha travada; aqui é a última trava: nunca fica negativo).
    /// Item ilimitado não muda.
    /// </summary>
    public void DecreaseStock(int quantity, DateTime nowUtc)
    {
        if (StockQuantity is not { } stock)
            return;
        if (quantity < 0 || quantity > stock)
            throw new DomainException(
                $"\"{Name}\" não tem estoque suficiente para este pedido.");
        StockQuantity = stock - quantity;
        UpdatedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    /// <summary>
    /// Devolução de estoque (cancelar/recusar, uma única vez — a
    /// Application guarda a flag no pedido). Item que voltou a
    /// ilimitado continua ilimitado; o teto evita estourar a coluna
    /// se o dono repôs por cima da devolução.
    /// </summary>
    public void IncreaseStock(int quantity, DateTime nowUtc)
    {
        if (StockQuantity is not { } stock || quantity <= 0)
            return;
        StockQuantity = Math.Min(MaxStockQuantity, stock + quantity);
        UpdatedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    public static int? ValidateStockQuantity(int? stockQuantity)
    {
        if (stockQuantity is { } stock
            && stock is < 0 or > MaxStockQuantity)
            throw new DomainException(
                $"O estoque do item (stockQuantity) deve ser de 0 a " +
                $"{MaxStockQuantity}, ou omitido para ilimitado.");
        return stockQuantity;
    }

    /// <summary>Define a duração do serviço (seed/ajuste pontual).</summary>
    public void SetDurationMinutes(int durationMinutes, DateTime nowUtc)
    {
        DurationMinutes = ValidateDuration(durationMinutes);
        UpdatedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    public static int ValidateDuration(int durationMinutes) =>
        durationMinutes is >= MinDurationMinutes and <= MaxDurationMinutes
            ? durationMinutes
            : throw new DomainException(
                $"A duração do serviço (durationMinutes) deve ser de " +
                $"{MinDurationMinutes} a {MaxDurationMinutes} minutos.");

    /// <summary>Move o item para outra categoria do mesmo local.</summary>
    public void MoveToCategory(Guid categoryId, int sortOrder, DateTime nowUtc)
    {
        if (categoryId == Guid.Empty)
            throw new DomainException("Categoria é obrigatória.");
        if (sortOrder < 0)
            throw new DomainException("Ordem do item não pode ser negativa.");
        CategoryId = categoryId;
        SortOrder = sortOrder;
        UpdatedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    /// <summary>Move o item para outra posição dentro da categoria.</summary>
    public void SetSortOrder(int sortOrder)
    {
        if (sortOrder < 0)
            throw new DomainException("Ordem do item não pode ser negativa.");
        SortOrder = sortOrder;
    }

    public void SetAvailable(bool isAvailable, DateTime nowUtc)
    {
        IsAvailable = isAvailable;
        UpdatedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    public void SetFeatured(bool isFeatured, DateTime nowUtc)
    {
        IsFeatured = isFeatured;
        UpdatedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    /// <summary>Define a foto do item (URL pública gerada pelo upload).</summary>
    public void SetPhoto(string photoUrl, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(photoUrl))
            throw new DomainException("URL da foto é obrigatória.");
        PhotoUrl = photoUrl.Trim();
        UpdatedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    /// <summary>Remove a foto do item (o arquivo é apagado pela Application).</summary>
    public void ClearPhoto(DateTime nowUtc)
    {
        PhotoUrl = null;
        UpdatedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    private static string ValidateName(string? name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length is < MinNameLength or > MaxNameLength)
            throw new DomainException(
                $"Nome do item deve ter de {MinNameLength} a {MaxNameLength} caracteres.");
        return trimmed;
    }

    private static string? ValidateDescription(string? description)
    {
        var trimmed = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        if (trimmed is { Length: > MaxDescriptionLength })
            throw new DomainException(
                $"Descrição do item deve ter no máximo {MaxDescriptionLength} caracteres.");
        return trimmed;
    }

    private static decimal ValidatePrice(decimal price)
    {
        if (price < 0 || price > MaxPrice)
            throw new DomainException(
                "Preço do item deve estar entre 0 e 9999,99 " +
                "(0 significa \"consultar\", para preço variável).");
        if (decimal.Round(price, 2) != price)
            throw new DomainException(
                "Preço do item deve ter no máximo 2 casas decimais (ex.: 49,90).");
        return price;
    }
}
