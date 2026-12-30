using Parking.Application.Common;
using Parking.Application.Dtos;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;

namespace Parking.Application.Services;

/// <summary>
/// Cardápio dos locais que não são estacionamento (quiosque, bar,
/// pizzaria, café e sorveteria; no estúdio de beleza é a lista de
/// serviços, na mesma
/// estrutura): categorias ordenadas com
/// itens (nome, descrição, preço, disponibilidade, destaque e foto).
/// Estacionamento não tem cardápio — na área do dono as rotas retornam
/// 400 explicando; no público, 404 (como local inexistente/inativo).
///
/// Regras: nome de categoria e de item de 2–80 caracteres; descrição do
/// item opcional até 300; preço de 0 a 9999.99 com no máximo 2 casas
/// decimais (<b>0 = "consultar"</b>, preço variável); tetos de
/// <see cref="MaxCategoriesPerLot"/> categorias e
/// <see cref="MaxItemsPerLot"/> itens por local. Categorias e itens são
/// ordenados por sortOrder sem buracos (criar entra no fim; excluir
/// renumera; reordenar exige exatamente os ids existentes, sem repetir).
/// Foto do item usa o mesmo storage e a mesma validação da galeria
/// (JPEG/PNG/WebP até 5 MB, magic bytes), sob os uploads do lote;
/// trocar a foto, excluir o item ou excluir a categoria apaga os
/// arquivos.
/// </summary>
public class MenuService(IParkingLotRepository parkingLots, IMenuRepository menus,
    IPhotoStorage photoStorage, IStudioRepository studio,
    TimeProvider timeProvider)
{
    /// <summary>Máximo de categorias por cardápio.</summary>
    public const int MaxCategoriesPerLot = 20;

    /// <summary>Máximo de itens por cardápio (somando as categorias).</summary>
    public const int MaxItemsPerLot = 200;

    // ----- leitura -----

    /// <summary>Cardápio do dono (vazio se ainda não montou). Outro dono: 404; estacionamento: 400.</summary>
    public async Task<MenuResponse> GetMineAsync(Guid ownerId, Guid parkingLotId,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedMenuLotAsync(ownerId, parkingLotId, cancellationToken);
        var categories = await menus.ListCategoriesAsync(lot.Id, cancellationToken);
        return ToResponse(lot.Id, categories);
    }

    /// <summary>
    /// Cardápio público (sem login). Local inexistente, inativo ou
    /// estacionamento (não tem cardápio): 404. Local sem cardápio
    /// montado devolve categories vazio.
    /// </summary>
    public async Task<MenuResponse> GetPublicAsync(Guid parkingLotId,
        CancellationToken cancellationToken = default)
    {
        var lot = await parkingLots.GetActiveByIdAsync(parkingLotId, cancellationToken);
        if (lot is null || lot.Type == PlaceType.Parking)
            throw new NotFoundException("Cardápio não encontrado.");
        var categories = await menus.ListCategoriesAsync(lot.Id, cancellationToken);
        return ToResponse(lot.Id, categories);
    }

    // ----- categorias -----

    /// <summary>Cria categoria no fim do cardápio (teto de 20).</summary>
    public async Task<MenuCategoryResponse> CreateCategoryAsync(Guid ownerId,
        Guid parkingLotId, UpsertMenuCategoryRequest request,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedMenuLotAsync(ownerId, parkingLotId, cancellationToken);
        var name = ParseCategoryName(request.Name);
        var categories = await menus.ListCategoriesAsync(lot.Id, cancellationToken);
        if (categories.Count >= MaxCategoriesPerLot)
            throw new ValidationException(
                $"O cardápio comporta no máximo {MaxCategoriesPerLot} categorias.");

        var category = MenuCategory.Create(lot.Id, name, categories.Count, NowUtc());
        // Via DbSet, não só pela navegação: categoria nova com Id já
        // preenchido adicionada a um lote rastreado viraria Modified
        // (UPDATE em vez de INSERT) — a lição dos horários da semana.
        menus.AddCategory(category);
        await menus.SaveChangesAsync(cancellationToken);
        return ToResponse(category);
    }

    /// <summary>Renomeia uma categoria do cardápio.</summary>
    public async Task<MenuCategoryResponse> UpdateCategoryAsync(Guid ownerId,
        Guid parkingLotId, Guid categoryId, UpsertMenuCategoryRequest request,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedMenuLotAsync(ownerId, parkingLotId, cancellationToken);
        var name = ParseCategoryName(request.Name);
        var categories = await menus.ListCategoriesAsync(lot.Id, cancellationToken);
        var category = FindCategory(categories, categoryId);
        category.Rename(name, NowUtc());
        await menus.SaveChangesAsync(cancellationToken);
        return ToResponse(category);
    }

    /// <summary>
    /// Exclui a categoria e os itens dela (cascata), apaga os arquivos de
    /// foto dos itens e renumera as categorias restantes.
    /// </summary>
    public async Task DeleteCategoryAsync(Guid ownerId, Guid parkingLotId, Guid categoryId,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedMenuLotAsync(ownerId, parkingLotId, cancellationToken);
        var categories = await menus.ListCategoriesAsync(lot.Id, cancellationToken);
        var category = FindCategory(categories, categoryId);
        var photoUrls = category.Items
            .Select(item => item.PhotoUrl)
            .Where(url => url is not null)
            .Cast<string>()
            .ToList();

        // Agenda do estúdio: vínculos profissional↔serviço e
        // agendamentos dos itens saem antes (FK Restrict/SetNull —
        // ver StudioBookingService); snapshot do agendamento fica.
        var itemIds = category.Items.Select(item => item.Id).ToList();
        await studio.RemoveServiceLinksAsync(itemIds, cancellationToken);
        await studio.DetachReservationsFromServicesAsync(
            itemIds, cancellationToken);
        menus.RemoveCategory(category);
        Renumber(categories.Where(c => c.Id != category.Id).ToList(),
            (c, index) => c.SetSortOrder(index));
        await menus.SaveChangesAsync(cancellationToken);
        foreach (var url in photoUrls)
            await photoStorage.DeleteAsync(url, cancellationToken);
    }

    /// <summary>
    /// Reordena as categorias: a lista precisa trazer os ids de TODAS as
    /// categorias do cardápio, sem repetir. Devolve o cardápio inteiro.
    /// </summary>
    public async Task<MenuResponse> ReorderCategoriesAsync(Guid ownerId, Guid parkingLotId,
        ReorderMenuCategoriesRequest request, CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedMenuLotAsync(ownerId, parkingLotId, cancellationToken);
        var categories = await menus.ListCategoriesAsync(lot.Id, cancellationToken);
        var ordered = ValidateOrder(request.CategoryIds, categories,
            c => c.Id,
            "A nova ordem deve trazer os ids de todas as categorias do cardápio, " +
            "sem repetir e sem categoria de outro local.");
        Renumber(ordered, (c, index) => c.SetSortOrder(index));
        await menus.SaveChangesAsync(cancellationToken);
        return ToResponse(lot.Id, ordered);
    }

    // ----- itens -----

    /// <summary>Cria item no fim da categoria (teto de 200 itens no cardápio).</summary>
    public async Task<MenuItemResponse> CreateItemAsync(Guid ownerId, Guid parkingLotId,
        Guid categoryId, CreateMenuItemRequest request,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedMenuLotAsync(ownerId, parkingLotId, cancellationToken);
        var (name, description, price) = ParseItemFields(
            request.Name, request.Description, request.Price);
        if (request.DurationMinutes is { } duration)
            MenuItem.ValidateDuration(duration);
        var categories = await menus.ListCategoriesAsync(lot.Id, cancellationToken);
        var category = FindCategory(categories, categoryId);
        if (categories.Sum(c => c.Items.Count) >= MaxItemsPerLot)
            throw new ValidationException(
                $"O cardápio comporta no máximo {MaxItemsPerLot} itens.");

        var item = MenuItem.Create(category.Id, lot.Id, name, description, price,
            request.IsAvailable ?? true, request.IsFeatured ?? false,
            category.Items.Count, NowUtc(),
            request.DurationMinutes ?? MenuItem.DefaultDurationMinutes);
        category.Items.Add(item);
        // Via DbSet pelo mesmo motivo da categoria (Id já preenchido).
        menus.AddItem(item);
        await menus.SaveChangesAsync(cancellationToken);
        return ToResponse(item);
    }

    /// <summary>
    /// Edita um item; categoryId diferente move o item de categoria (sem
    /// sortOrder, vai para o fim da nova; com sortOrder, entra naquela
    /// posição). Categoria destino inexistente ou de outro local: 404.
    /// </summary>
    public async Task<MenuItemResponse> UpdateItemAsync(Guid ownerId, Guid parkingLotId,
        Guid itemId, UpdateMenuItemRequest request,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedMenuLotAsync(ownerId, parkingLotId, cancellationToken);
        var (name, description, price) = ParseItemFields(
            request.Name, request.Description, request.Price);
        if (request.SortOrder is < 0)
            throw new ValidationException("Ordem do item (sortOrder) não pode ser negativa.");
        if (request.DurationMinutes is { } duration)
            MenuItem.ValidateDuration(duration);

        var categories = await menus.ListCategoriesAsync(lot.Id, cancellationToken);
        var (category, item) = FindItem(categories, itemId);
        var target = request.CategoryId is { } targetId && targetId != Guid.Empty
            ? FindCategory(categories, targetId)
            : category;

        item.Update(name, description, price,
            request.IsAvailable ?? true, request.IsFeatured ?? false, NowUtc(),
            request.DurationMinutes);

        if (target.Id != category.Id)
        {
            // Muda de categoria: sai da antiga (renumera) e entra na nova
            // na posição pedida ou no fim, empurrando os seguintes.
            category.Items.Remove(item);
            Renumber(OrderedItems(category), (i, index) => i.SetSortOrder(index));
            var targetItems = OrderedItems(target);
            var position = Math.Clamp(request.SortOrder ?? targetItems.Count,
                0, targetItems.Count);
            targetItems.Insert(position, item);
            target.Items.Add(item);
            item.MoveToCategory(target.Id, position, NowUtc());
            Renumber(targetItems, (i, index) => i.SetSortOrder(index));
        }
        else if (request.SortOrder is { } sortOrder)
        {
            var items = OrderedItems(category);
            items.Remove(item);
            items.Insert(Math.Clamp(sortOrder, 0, items.Count), item);
            Renumber(items, (i, index) => i.SetSortOrder(index));
        }

        await menus.SaveChangesAsync(cancellationToken);
        return ToResponse(item);
    }

    /// <summary>Exclui o item, apaga o arquivo da foto e renumera a categoria.</summary>
    public async Task DeleteItemAsync(Guid ownerId, Guid parkingLotId, Guid itemId,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedMenuLotAsync(ownerId, parkingLotId, cancellationToken);
        var categories = await menus.ListCategoriesAsync(lot.Id, cancellationToken);
        var (category, item) = FindItem(categories, itemId);
        var photoUrl = item.PhotoUrl;

        await studio.RemoveServiceLinksAsync([item.Id], cancellationToken);
        await studio.DetachReservationsFromServicesAsync(
            [item.Id], cancellationToken);
        category.Items.Remove(item);
        menus.RemoveItem(item);
        Renumber(OrderedItems(category), (i, index) => i.SetSortOrder(index));
        await menus.SaveChangesAsync(cancellationToken);
        await photoStorage.DeleteAsync(photoUrl, cancellationToken);
    }

    /// <summary>
    /// Reordena os itens de uma categoria: ids de TODOS os itens dela,
    /// sem repetir. Devolve o cardápio inteiro.
    /// </summary>
    public async Task<MenuResponse> ReorderItemsAsync(Guid ownerId, Guid parkingLotId,
        Guid categoryId, ReorderMenuItemsRequest request,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedMenuLotAsync(ownerId, parkingLotId, cancellationToken);
        var categories = await menus.ListCategoriesAsync(lot.Id, cancellationToken);
        var category = FindCategory(categories, categoryId);
        var ordered = ValidateOrder(request.ItemIds, OrderedItems(category),
            i => i.Id,
            "A nova ordem deve trazer os ids de todos os itens da categoria, " +
            "sem repetir e sem item de outra categoria.");
        Renumber(ordered, (i, index) => i.SetSortOrder(index));
        await menus.SaveChangesAsync(cancellationToken);
        return ToResponse(lot.Id, categories);
    }

    /// <summary>Alterna a disponibilidade do item (esgotou / voltou).</summary>
    public async Task<MenuItemResponse> UpdateItemAvailabilityAsync(Guid ownerId,
        Guid parkingLotId, Guid itemId, UpdateMenuItemAvailabilityRequest request,
        CancellationToken cancellationToken = default)
    {
        var isAvailable = request.IsAvailable
            ?? throw new ValidationException(
                "Informe a disponibilidade do item (isAvailable: true ou false).");
        var lot = await GetOwnedMenuLotAsync(ownerId, parkingLotId, cancellationToken);
        var categories = await menus.ListCategoriesAsync(lot.Id, cancellationToken);
        var (_, item) = FindItem(categories, itemId);
        item.SetAvailable(isAvailable, NowUtc());
        await menus.SaveChangesAsync(cancellationToken);
        return ToResponse(item);
    }

    /// <summary>Alterna o destaque do item.</summary>
    public async Task<MenuItemResponse> UpdateItemFeaturedAsync(Guid ownerId,
        Guid parkingLotId, Guid itemId, UpdateMenuItemFeaturedRequest request,
        CancellationToken cancellationToken = default)
    {
        var isFeatured = request.IsFeatured
            ?? throw new ValidationException(
                "Informe o destaque do item (isFeatured: true ou false).");
        var lot = await GetOwnedMenuLotAsync(ownerId, parkingLotId, cancellationToken);
        var categories = await menus.ListCategoriesAsync(lot.Id, cancellationToken);
        var (_, item) = FindItem(categories, itemId);
        item.SetFeatured(isFeatured, NowUtc());
        await menus.SaveChangesAsync(cancellationToken);
        return ToResponse(item);
    }

    // ----- foto do item -----

    /// <summary>
    /// Envia ou substitui a foto do item (JPEG/PNG/WebP até 5 MB, mesma
    /// validação da galeria), sob os uploads do lote. A foto antiga é
    /// apagada depois de gravar a nova.
    /// </summary>
    public async Task<MenuItemResponse> UploadItemPhotoAsync(Guid ownerId, Guid parkingLotId,
        Guid itemId, Stream content, string? fileName, string? contentType, long length,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedMenuLotAsync(ownerId, parkingLotId, cancellationToken);
        var categories = await menus.ListCategoriesAsync(lot.Id, cancellationToken);
        var (_, item) = FindItem(categories, itemId);

        var (buffered, extension) = await PhotoValidation.ValidateAsync(
            new PhotoValidation.PhotoUpload(content, fileName, contentType, length),
            cancellationToken);
        await using var _ = buffered;

        var previousPhotoUrl = item.PhotoUrl;
        var photoUrl = await photoStorage.SaveAsync(lot.Id, buffered, extension,
            cancellationToken);
        try
        {
            item.SetPhoto(photoUrl, NowUtc());
            await menus.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            // Banco não gravou: não deixa arquivo órfão no storage.
            await photoStorage.DeleteAsync(photoUrl, cancellationToken);
            throw;
        }

        if (!string.Equals(previousPhotoUrl, photoUrl, StringComparison.Ordinal))
            await photoStorage.DeleteAsync(previousPhotoUrl, cancellationToken);
        return ToResponse(item);
    }

    /// <summary>Remove a foto do item (registro e arquivo). Sem foto, é no-op.</summary>
    public async Task<MenuItemResponse> RemoveItemPhotoAsync(Guid ownerId, Guid parkingLotId,
        Guid itemId, CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedMenuLotAsync(ownerId, parkingLotId, cancellationToken);
        var categories = await menus.ListCategoriesAsync(lot.Id, cancellationToken);
        var (_, item) = FindItem(categories, itemId);
        var photoUrl = item.PhotoUrl;

        item.ClearPhoto(NowUtc());
        await menus.SaveChangesAsync(cancellationToken);
        await photoStorage.DeleteAsync(photoUrl, cancellationToken);
        return ToResponse(item);
    }

    // ----- apoio -----

    /// <summary>
    /// Local do dono que pode ter cardápio. Inexistente, inativo ou de
    /// outro dono: 404 (não confirma a existência). Estacionamento: 400.
    /// </summary>
    private async Task<ParkingLot> GetOwnedMenuLotAsync(Guid ownerId, Guid parkingLotId,
        CancellationToken cancellationToken)
    {
        var lot = await parkingLots.GetByIdAsync(parkingLotId, cancellationToken);
        if (lot is null || !lot.IsActive || lot.OwnerId != ownerId)
            throw new NotFoundException("Local não encontrado.");
        if (lot.Type == PlaceType.Parking)
            throw new ValidationException(
                "Cardápio só se aplica a quiosques de praia, bares, pizzarias, " +
                "cafés, sorveterias e estúdios de beleza (lista de serviços). " +
                "Este local é um estacionamento: ele usa tabela de preços e vagas, " +
                "sem cardápio.");
        return lot;
    }

    private static MenuCategory FindCategory(
        IReadOnlyList<MenuCategory> categories, Guid categoryId) =>
        categories.FirstOrDefault(c => c.Id == categoryId)
        ?? throw new NotFoundException("Categoria não encontrada.");

    private static (MenuCategory Category, MenuItem Item) FindItem(
        IReadOnlyList<MenuCategory> categories, Guid itemId)
    {
        foreach (var category in categories)
        {
            var item = category.Items.FirstOrDefault(i => i.Id == itemId);
            if (item is not null)
                return (category, item);
        }
        throw new NotFoundException("Item do cardápio não encontrado.");
    }

    private static List<MenuItem> OrderedItems(MenuCategory category) =>
        category.Items.OrderBy(i => i.SortOrder).ToList();

    /// <summary>Fecha os buracos da ordem (0, 1, 2...) na lista já ordenada.</summary>
    private static void Renumber<T>(IReadOnlyList<T> ordered, Action<T, int> setSortOrder)
    {
        for (var index = 0; index < ordered.Count; index++)
            setSortOrder(ordered[index], index);
    }

    /// <summary>
    /// Confere a nova ordem pedida: exatamente os ids existentes, sem
    /// repetir — e devolve as entidades já na ordem nova.
    /// </summary>
    private static List<T> ValidateOrder<T>(IReadOnlyList<Guid>? ids,
        IReadOnlyList<T> existing, Func<T, Guid> idOf, string errorMessage)
    {
        var byId = existing.ToDictionary(idOf);
        if (ids is null
            || ids.Count != byId.Count
            || ids.Distinct().Count() != ids.Count
            || ids.Any(id => !byId.ContainsKey(id)))
            throw new ValidationException(errorMessage);
        return ids.Select(id => byId[id]).ToList();
    }

    // ----- validações de entrada (400 em português, antes de tocar no banco) -----

    private static string ParseCategoryName(string? name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Any(char.IsControl))
            throw new ValidationException(
                "Nome da categoria contém caracteres de controle não permitidos.");
        if (trimmed.Length is < MenuCategory.MinNameLength or > MenuCategory.MaxNameLength)
            throw new ValidationException(
                $"Nome da categoria deve ter de {MenuCategory.MinNameLength} a " +
                $"{MenuCategory.MaxNameLength} caracteres.");
        return trimmed;
    }

    private static (string Name, string? Description, decimal Price) ParseItemFields(
        string? name, string? description, decimal? price)
    {
        var trimmedName = name?.Trim() ?? string.Empty;
        if (trimmedName.Any(char.IsControl))
            throw new ValidationException(
                "Nome do item contém caracteres de controle não permitidos.");
        if (trimmedName.Length is < MenuItem.MinNameLength or > MenuItem.MaxNameLength)
            throw new ValidationException(
                $"Nome do item deve ter de {MenuItem.MinNameLength} a " +
                $"{MenuItem.MaxNameLength} caracteres.");

        if (description is not null
            && description.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t')))
            throw new ValidationException(
                "Descrição do item contém caracteres de controle não permitidos.");
        var trimmedDescription = string.IsNullOrWhiteSpace(description)
            ? null
            : description.Trim();
        if (trimmedDescription is { Length: > MenuItem.MaxDescriptionLength })
            throw new ValidationException(
                $"Descrição do item deve ter no máximo {MenuItem.MaxDescriptionLength} caracteres.");

        var value = price ?? throw new ValidationException(
            "Informe o preço do item (price). Use 0 para \"consultar\" " +
            "(preço variável, ex.: por peso).");
        if (value < 0 || value > MenuItem.MaxPrice)
            throw new ValidationException(
                "Preço do item deve estar entre 0 e 9999,99 " +
                "(0 significa \"consultar\", para preço variável).");
        if (decimal.Round(value, 2) != value)
            throw new ValidationException(
                "Preço do item deve ter no máximo 2 casas decimais (ex.: 49,90).");

        return (trimmedName, trimmedDescription, value);
    }

    // ----- DTOs -----

    private static MenuResponse ToResponse(Guid parkingLotId,
        IReadOnlyList<MenuCategory> categories) =>
        new(parkingLotId, categories
            .OrderBy(c => c.SortOrder)
            .Select(ToResponse)
            .ToList());

    private static MenuCategoryResponse ToResponse(MenuCategory category) =>
        new(category.Id, category.Name, category.SortOrder,
            OrderedItems(category).Select(ToResponse).ToList());

    private static MenuItemResponse ToResponse(MenuItem item) =>
        new(item.Id, item.CategoryId, item.Name, item.Description, item.Price,
            item.IsAvailable, item.IsFeatured, item.SortOrder, item.PhotoUrl,
            item.DurationMinutes);

    private DateTime NowUtc() => timeProvider.GetUtcNow().UtcDateTime;
}
