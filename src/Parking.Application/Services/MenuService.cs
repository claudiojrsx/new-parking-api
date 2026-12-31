using Parking.Application.Common;
using Parking.Application.Dtos;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;

namespace Parking.Application.Services;

/// <summary>
/// Cardápio dos locais que não são estacionamento (quiosque, bar,
/// pizzaria, café, sorveteria e padaria; no estúdio de beleza é a lista
/// de serviços e na perfumaria é o catálogo de produtos, na mesma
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
///
/// Adicionais e estoque (pacote Goomer da comanda): cada item pode ter
/// grupos de adicionais próprios (tamanho obrigatório com deltas,
/// adicionais opcionais com teto — sem reuso entre itens) e estoque
/// finito opcional (null = ilimitado). O editor é o mesmo para todos
/// os tipos com cardápio, sem trava de plano (como o cardápio inteiro
/// sempre foi — catálogo de perfumaria inclusive, plano Essencial);
/// quem consome é a comanda, que é Pro (perfumaria não tem comanda:
/// o estoque dela é só o esgotado público do catálogo, gerido pelo
/// dono neste CRUD). No estúdio,
/// adicionais/estoque são só cadastro — a agenda ignora. Cardápio
/// público expõe stockQuantity/isSoldOut e só opções disponíveis; o
/// do dono expõe tudo, com isAvailable de cada opção.
/// </summary>
public class MenuService(IParkingLotRepository parkingLots, IMenuRepository menus,
    IPhotoStorage photoStorage, IStudioRepository studio,
    TimeProvider timeProvider)
{
    /// <summary>Máximo de categorias por cardápio.</summary>
    public const int MaxCategoriesPerLot = 20;

    /// <summary>Máximo de itens por cardápio (somando as categorias).</summary>
    public const int MaxItemsPerLot = 200;

    /// <summary>Máximo de grupos de adicionais por item.</summary>
    public const int MaxOptionGroupsPerItem = MenuItemOptionGroup.MaxGroupsPerItem;

    /// <summary>Máximo de opções por grupo de adicionais.</summary>
    public const int MaxOptionsPerGroup = MenuItemOption.MaxOptionsPerGroup;

    // ----- leitura -----

    /// <summary>Cardápio do dono (vazio se ainda não montou). Outro dono: 404; estacionamento: 400.</summary>
    public async Task<MenuResponse> GetMineAsync(Guid ownerId, Guid parkingLotId,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedMenuLotAsync(ownerId, parkingLotId, cancellationToken);
        var categories = await menus.ListCategoriesAsync(lot.Id, cancellationToken);
        return ToResponse(lot.Id, categories, publicView: false);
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
        return ToResponse(lot.Id, categories, publicView: true);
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
        return ToResponse(lot.Id, ordered, publicView: false);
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
        ParseStockQuantity(request.StockQuantity);
        var categories = await menus.ListCategoriesAsync(lot.Id, cancellationToken);
        var category = FindCategory(categories, categoryId);
        if (categories.Sum(c => c.Items.Count) >= MaxItemsPerLot)
            throw new ValidationException(
                $"O cardápio comporta no máximo {MaxItemsPerLot} itens.");

        var item = MenuItem.Create(category.Id, lot.Id, name, description, price,
            request.IsAvailable ?? true, request.IsFeatured ?? false,
            category.Items.Count, NowUtc(),
            request.DurationMinutes ?? MenuItem.DefaultDurationMinutes,
            request.StockQuantity);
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
        ParseStockQuantity(request.StockQuantity);
        if (request.ClearStockQuantity == true
            && request.StockQuantity is not null)
            throw new ValidationException(
                "Informe o estoque (stockQuantity) OU limpe para " +
                "ilimitado (clearStockQuantity), não os dois.");

        var categories = await menus.ListCategoriesAsync(lot.Id, cancellationToken);
        var (category, item) = FindItem(categories, itemId);
        var target = request.CategoryId is { } targetId && targetId != Guid.Empty
            ? FindCategory(categories, targetId)
            : category;

        item.Update(name, description, price,
            request.IsAvailable ?? true, request.IsFeatured ?? false, NowUtc(),
            request.DurationMinutes,
            request.StockQuantity, request.ClearStockQuantity == true);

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
        return ToResponse(lot.Id, categories, publicView: false);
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

    // ----- adicionais do item (grupos e opções) -----

    /// <summary>
    /// Cria grupo de adicionais no fim dos grupos do item (teto de 10).
    /// Grupo de outro item/local: 404 pelo item. Sem trava de plano,
    /// como o cardápio inteiro.
    /// </summary>
    public async Task<MenuItemOptionGroupResponse> CreateOptionGroupAsync(
        Guid ownerId, Guid parkingLotId, Guid itemId,
        CreateMenuItemOptionGroupRequest request,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedMenuLotAsync(ownerId, parkingLotId, cancellationToken);
        var categories = await menus.ListCategoriesAsync(lot.Id, cancellationToken);
        var (_, item) = FindItem(categories, itemId);
        if (item.OptionGroups.Count >= MaxOptionGroupsPerItem)
            throw new ValidationException(
                $"Cada item comporta no máximo {MaxOptionGroupsPerItem} " +
                "grupos de adicionais.");
        var required = request.Required ?? false;
        var group = MenuItemOptionGroup.Create(item.Id,
            ParseOptionName(request.Name, "do grupo de adicionais"),
            required,
            request.MinSelections ?? (required ? 1 : 0),
            request.MaxSelections ?? 1,
            item.OptionGroups.Count, NowUtc());
        item.OptionGroups.Add(group);
        // Via DbSet pelo mesmo motivo do item (Id já preenchido).
        menus.AddOptionGroup(group);
        await menus.SaveChangesAsync(cancellationToken);
        return ToResponse(group);
    }

    /// <summary>Edita grupo (omitido preserva; sortOrder reposiciona).</summary>
    public async Task<MenuItemOptionGroupResponse> UpdateOptionGroupAsync(
        Guid ownerId, Guid parkingLotId, Guid itemId, Guid groupId,
        UpdateMenuItemOptionGroupRequest request,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedMenuLotAsync(ownerId, parkingLotId, cancellationToken);
        var categories = await menus.ListCategoriesAsync(lot.Id, cancellationToken);
        var (_, item) = FindItem(categories, itemId);
        var group = FindGroup(item, groupId);
        if (request.SortOrder is < 0)
            throw new ValidationException(
                "Ordem do grupo (sortOrder) não pode ser negativa.");
        group.Update(
            request.Name is null
                ? group.Name
                : ParseOptionName(request.Name, "do grupo de adicionais"),
            request.Required ?? group.Required,
            request.MinSelections ?? group.MinSelections,
            request.MaxSelections ?? group.MaxSelections,
            NowUtc());
        if (request.SortOrder is { } sortOrder)
        {
            var groups = OrderedGroups(item);
            groups.Remove(group);
            groups.Insert(Math.Clamp(sortOrder, 0, groups.Count), group);
            Renumber(groups, (g, index) => g.SetSortOrder(index));
        }
        await menus.SaveChangesAsync(cancellationToken);
        return ToResponse(group);
    }

    /// <summary>Exclui o grupo e as opções dele; renumera os grupos restantes.</summary>
    public async Task DeleteOptionGroupAsync(Guid ownerId, Guid parkingLotId,
        Guid itemId, Guid groupId, CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedMenuLotAsync(ownerId, parkingLotId, cancellationToken);
        var categories = await menus.ListCategoriesAsync(lot.Id, cancellationToken);
        var (_, item) = FindItem(categories, itemId);
        var group = FindGroup(item, groupId);
        item.OptionGroups.Remove(group);
        menus.RemoveOptionGroup(group);
        Renumber(OrderedGroups(item), (g, index) => g.SetSortOrder(index));
        await menus.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Reordena os grupos do item: ids de TODOS, sem repetir. Devolve o item.</summary>
    public async Task<MenuItemResponse> ReorderOptionGroupsAsync(Guid ownerId,
        Guid parkingLotId, Guid itemId,
        ReorderMenuItemOptionGroupsRequest request,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedMenuLotAsync(ownerId, parkingLotId, cancellationToken);
        var categories = await menus.ListCategoriesAsync(lot.Id, cancellationToken);
        var (_, item) = FindItem(categories, itemId);
        var ordered = ValidateOrder(request.GroupIds, OrderedGroups(item),
            g => g.Id,
            "A nova ordem deve trazer os ids de todos os grupos de " +
            "adicionais do item, sem repetir.");
        Renumber(ordered, (g, index) => g.SetSortOrder(index));
        await menus.SaveChangesAsync(cancellationToken);
        return ToResponse(item);
    }

    /// <summary>Cria opção no fim do grupo (teto de 50).</summary>
    public async Task<MenuItemOptionResponse> CreateOptionAsync(Guid ownerId,
        Guid parkingLotId, Guid itemId, Guid groupId,
        CreateMenuItemOptionRequest request,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedMenuLotAsync(ownerId, parkingLotId, cancellationToken);
        var categories = await menus.ListCategoriesAsync(lot.Id, cancellationToken);
        var (_, item) = FindItem(categories, itemId);
        var group = FindGroup(item, groupId);
        if (group.Options.Count >= MaxOptionsPerGroup)
            throw new ValidationException(
                $"Cada grupo comporta no máximo {MaxOptionsPerGroup} opções.");
        var option = MenuItemOption.Create(group.Id,
            ParseOptionName(request.Name, "da opção"),
            ParsePriceDelta(request.PriceDelta),
            request.IsAvailable ?? true,
            group.Options.Count, NowUtc());
        group.Options.Add(option);
        menus.AddOption(option);
        await menus.SaveChangesAsync(cancellationToken);
        return ToResponse(option);
    }

    /// <summary>Edita opção (omitido preserva; sortOrder reposiciona no grupo).</summary>
    public async Task<MenuItemOptionResponse> UpdateOptionAsync(Guid ownerId,
        Guid parkingLotId, Guid itemId, Guid groupId, Guid optionId,
        UpdateMenuItemOptionRequest request,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedMenuLotAsync(ownerId, parkingLotId, cancellationToken);
        var categories = await menus.ListCategoriesAsync(lot.Id, cancellationToken);
        var (_, item) = FindItem(categories, itemId);
        var group = FindGroup(item, groupId);
        var option = FindOption(group, optionId);
        if (request.SortOrder is < 0)
            throw new ValidationException(
                "Ordem da opção (sortOrder) não pode ser negativa.");
        option.Update(
            request.Name is null
                ? option.Name
                : ParseOptionName(request.Name, "da opção"),
            request.PriceDelta is { } delta
                ? ParsePriceDelta(delta)
                : option.PriceDelta,
            request.IsAvailable ?? option.IsAvailable,
            NowUtc());
        if (request.SortOrder is { } sortOrder)
        {
            var options = OrderedOptions(group);
            options.Remove(option);
            options.Insert(Math.Clamp(sortOrder, 0, options.Count), option);
            Renumber(options, (o, index) => o.SetSortOrder(index));
        }
        await menus.SaveChangesAsync(cancellationToken);
        return ToResponse(option);
    }

    /// <summary>Exclui a opção; renumera as restantes do grupo.</summary>
    public async Task DeleteOptionAsync(Guid ownerId, Guid parkingLotId,
        Guid itemId, Guid groupId, Guid optionId,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedMenuLotAsync(ownerId, parkingLotId, cancellationToken);
        var categories = await menus.ListCategoriesAsync(lot.Id, cancellationToken);
        var (_, item) = FindItem(categories, itemId);
        var group = FindGroup(item, groupId);
        var option = FindOption(group, optionId);
        group.Options.Remove(option);
        menus.RemoveOption(option);
        Renumber(OrderedOptions(group), (o, index) => o.SetSortOrder(index));
        await menus.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Reordena as opções do grupo: ids de TODAS, sem repetir. Devolve o grupo.</summary>
    public async Task<MenuItemOptionGroupResponse> ReorderOptionsAsync(
        Guid ownerId, Guid parkingLotId, Guid itemId, Guid groupId,
        ReorderMenuItemOptionsRequest request,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedMenuLotAsync(ownerId, parkingLotId, cancellationToken);
        var categories = await menus.ListCategoriesAsync(lot.Id, cancellationToken);
        var (_, item) = FindItem(categories, itemId);
        var group = FindGroup(item, groupId);
        var ordered = ValidateOrder(request.OptionIds, OrderedOptions(group),
            o => o.Id,
            "A nova ordem deve trazer os ids de todas as opções do " +
            "grupo, sem repetir.");
        Renumber(ordered, (o, index) => o.SetSortOrder(index));
        await menus.SaveChangesAsync(cancellationToken);
        return ToResponse(group);
    }

    private static MenuItemOptionGroup FindGroup(MenuItem item, Guid groupId) =>
        item.OptionGroups.FirstOrDefault(g => g.Id == groupId)
        ?? throw new NotFoundException("Grupo de adicionais não encontrado.");

    private static MenuItemOption FindOption(MenuItemOptionGroup group,
        Guid optionId) =>
        group.Options.FirstOrDefault(o => o.Id == optionId)
        ?? throw new NotFoundException("Opção não encontrada.");

    private static List<MenuItemOptionGroup> OrderedGroups(MenuItem item) =>
        item.OptionGroups.OrderBy(g => g.SortOrder).ThenBy(g => g.Id).ToList();

    private static List<MenuItemOption> OrderedOptions(
        MenuItemOptionGroup group) =>
        group.Options.OrderBy(o => o.SortOrder).ThenBy(o => o.Id).ToList();

    private static string ParseOptionName(string? name, string what)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Any(char.IsControl))
            throw new ValidationException(
                $"Nome {what} contém caracteres de controle não permitidos.");
        if (trimmed.Length is < MenuItemOption.MinNameLength
            or > MenuItemOption.MaxNameLength)
            throw new ValidationException(
                $"Nome {what} deve ter de {MenuItemOption.MinNameLength} " +
                $"a {MenuItemOption.MaxNameLength} caracteres.");
        return trimmed;
    }

    private static decimal ParsePriceDelta(decimal? priceDelta)
    {
        var value = priceDelta ?? throw new ValidationException(
            "Informe o valor adicional da opção (priceDelta). Use 0 " +
            "para opção inclusa no preço base (ex.: tamanho P).");
        if (value < 0 || value > MenuItemOption.MaxPriceDelta)
            throw new ValidationException(
                "O valor adicional da opção (priceDelta) deve estar " +
                "entre 0 e 9999,99 — adicional soma ao preço, nunca desconta.");
        if (decimal.Round(value, 2) != value)
            throw new ValidationException(
                "O valor adicional da opção (priceDelta) deve ter no " +
                "máximo 2 casas decimais (ex.: 6,00).");
        return value;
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
                "cafés, sorveterias, padarias, estúdios de beleza (lista de " +
                "serviços) e perfumarias (catálogo de produtos). " +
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
        IReadOnlyList<MenuCategory> categories, bool publicView) =>
        new(parkingLotId, categories
            .OrderBy(c => c.SortOrder)
            .Select(c => ToResponse(c, publicView))
            .ToList());

    private static MenuCategoryResponse ToResponse(MenuCategory category) =>
        ToResponse(category, publicView: false);

    private static MenuCategoryResponse ToResponse(MenuCategory category,
        bool publicView) =>
        new(category.Id, category.Name, category.SortOrder,
            OrderedItems(category)
                .Select(i => ToResponse(i, publicView)).ToList());

    private static MenuItemResponse ToResponse(MenuItem item) =>
        ToResponse(item, publicView: false);

    private static MenuItemResponse ToResponse(MenuItem item, bool publicView) =>
        new(item.Id, item.CategoryId, item.Name, item.Description, item.Price,
            item.IsAvailable, item.IsFeatured, item.SortOrder, item.PhotoUrl,
            item.DurationMinutes, item.StockQuantity, item.IsSoldOut,
            item.OptionGroups
                .OrderBy(g => g.SortOrder).ThenBy(g => g.Id)
                .Select(g => ToResponse(g, publicView))
                .ToList());

    internal static MenuItemOptionGroupResponse ToResponse(
        MenuItemOptionGroup group, bool publicView = false) =>
        new(group.Id, group.Name, group.Required, group.MinSelections,
            group.MaxSelections, group.SortOrder,
            group.Options
                // Público não vê opção esgotada; o dono vê todas.
                .Where(o => !publicView || o.IsAvailable)
                .OrderBy(o => o.SortOrder).ThenBy(o => o.Id)
                .Select(ToResponse)
                .ToList());

    internal static MenuItemOptionResponse ToResponse(MenuItemOption option) =>
        new(option.Id, option.Name, option.PriceDelta, option.IsAvailable,
            option.SortOrder);

    private static void ParseStockQuantity(int? stockQuantity)
    {
        if (stockQuantity is { } stock
            && stock is < 0 or > MenuItem.MaxStockQuantity)
            throw new ValidationException(
                $"O estoque do item (stockQuantity) deve ser de 0 a " +
                $"{MenuItem.MaxStockQuantity}, ou omitido para ilimitado.");
    }

    private DateTime NowUtc() => timeProvider.GetUtcNow().UtcDateTime;
}
