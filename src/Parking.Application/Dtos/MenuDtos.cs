namespace Parking.Application.Dtos;

/// <summary>
/// Cardápio completo de um local (no estúdio, lista de serviços): categorias e itens
/// sempre ordenados por sortOrder (0, 1, 2..., sem buracos). É a mesma
/// forma na área do dono (GET /parking-lots/{id}/menu) e no público
/// (GET /public/parking-lots/{id}/menu). Local sem cardápio devolve
/// categories vazio — não é erro. Estacionamento não tem cardápio: na
/// área do dono é 400, no público é 404.
/// </summary>
public record MenuResponse(
    Guid ParkingLotId,
    IReadOnlyList<MenuCategoryResponse> Categories);

/// <summary>Categoria do cardápio (ex.: "Porções"), com os itens ordenados.</summary>
public record MenuCategoryResponse(
    Guid Id,
    string Name,
    int SortOrder,
    IReadOnlyList<MenuItemResponse> Items);

/// <summary>
/// Item do cardápio. <paramref name="Price"/> 0 significa "consultar"
/// (preço variável, ex.: peixe do dia por peso) — mostrar "consultar"
/// em vez de R$ 0,00. <paramref name="IsAvailable"/> é a chave do dono
/// (false = ele marcou esgotado); <paramref name="IsSoldOut"/> é o
/// esgotado de verdade para o cliente: dono desligou OU estoque
/// finito zerou. <paramref name="StockQuantity"/> null = estoque
/// ilimitado; número = quantos restam (a comanda baixa ao pedir).
/// <paramref name="OptionGroups"/> são os adicionais DO ITEM (tamanho
/// = grupo obrigatório com deltas; o preço base é o do menor tamanho)
/// — no cardápio público só vêm opções disponíveis; no do dono vêm
/// todas, com isAvailable de cada uma. <paramref name="PhotoUrl"/> é a
/// URL pública da foto (relativa /uploads/... no Local, absoluta do
/// bucket no S3); null = sem foto. <paramref name="DurationMinutes"/>
/// é a duração do serviço (5–480, padrão 30) — no estúdio de beleza é
/// o tempo que o agendamento ocupa na agenda; nos demais tipos é só
/// informação.
/// </summary>
public record MenuItemResponse(
    Guid Id,
    Guid CategoryId,
    string Name,
    string? Description,
    decimal Price,
    bool IsAvailable,
    bool IsFeatured,
    int SortOrder,
    string? PhotoUrl,
    int DurationMinutes,
    int? StockQuantity,
    bool IsSoldOut,
    IReadOnlyList<MenuItemOptionGroupResponse> OptionGroups);

/// <summary>
/// Grupo de adicionais de um item: required + minSelections/
/// maxSelections dizem quantas opções o cliente escolhe (tamanho:
/// required, min 1, max 1). options ordenadas por sortOrder.
/// </summary>
public record MenuItemOptionGroupResponse(
    Guid Id,
    string Name,
    bool Required,
    int MinSelections,
    int MaxSelections,
    int SortOrder,
    IReadOnlyList<MenuItemOptionResponse> Options);

/// <summary>
/// Opção de um grupo: priceDelta SOMA ao preço base do item (≥ 0).
/// isAvailable false = opção esgotada (no público ela nem aparece;
/// no editor do dono aparece para voltar depois).
/// </summary>
public record MenuItemOptionResponse(
    Guid Id,
    string Name,
    decimal PriceDelta,
    bool IsAvailable,
    int SortOrder);

/// <summary>
/// Criar grupo de adicionais num item (POST
/// /parking-lots/{id}/menu/items/{itemId}/option-groups): name de 1 a
/// 80; required omitido assume false; minSelections omitido assume 1
/// se required, senão 0; maxSelections omitido assume 1. Grupo
/// obrigatório exige minSelections ≥ 1; maxSelections ≥ minSelections.
/// Teto de 10 grupos por item. O grupo entra no fim.
/// </summary>
public record CreateMenuItemOptionGroupRequest(
    string? Name,
    bool? Required,
    int? MinSelections,
    int? MaxSelections);

/// <summary>
/// Editar grupo (PUT .../option-groups/{groupId}): omitido preserva;
/// sortOrder reposiciona entre os grupos do item (0 = primeiro).
/// Devolve o grupo atualizado, com as opções.
/// </summary>
public record UpdateMenuItemOptionGroupRequest(
    string? Name,
    bool? Required,
    int? MinSelections,
    int? MaxSelections,
    int? SortOrder);

/// <summary>
/// Nova ordem dos grupos de um item: groupIds com os ids de TODOS os
/// grupos dele, na ordem desejada. Devolve o item atualizado.
/// </summary>
public record ReorderMenuItemOptionGroupsRequest(
    IReadOnlyList<Guid>? GroupIds);

/// <summary>
/// Criar opção num grupo (POST .../option-groups/{groupId}/options):
/// name de 1 a 80; priceDelta obrigatório, ≥ 0, até 9999.99 com 2
/// casas (soma ao preço base; 0 = incluso, ex. tamanho P);
/// isAvailable omitido assume true. Teto de 50 opções por grupo. A
/// opção entra no fim do grupo.
/// </summary>
public record CreateMenuItemOptionRequest(
    string? Name,
    decimal? PriceDelta,
    bool? IsAvailable);

/// <summary>
/// Editar opção (PUT .../options/{optionId}): omitido preserva;
/// sortOrder reposiciona dentro do grupo (0 = primeira). Devolve a
/// opção atualizada.
/// </summary>
public record UpdateMenuItemOptionRequest(
    string? Name,
    decimal? PriceDelta,
    bool? IsAvailable,
    int? SortOrder);

/// <summary>
/// Nova ordem das opções de um grupo: optionIds com os ids de TODAS
/// as opções dele, na ordem desejada. Devolve o grupo atualizado.
/// </summary>
public record ReorderMenuItemOptionsRequest(
    IReadOnlyList<Guid>? OptionIds);

/// <summary>Criar/renomear categoria: nome de 2 a 80 caracteres (aparado).</summary>
public record UpsertMenuCategoryRequest(string? Name);

/// <summary>
/// Nova ordem das categorias: ids de TODAS as categorias do cardápio,
/// na ordem desejada. Id faltando, repetido ou de outro local é 400.
/// </summary>
public record ReorderMenuCategoriesRequest(IReadOnlyList<Guid>? CategoryIds);

/// <summary>
/// Criar item numa categoria. Nome de 2 a 80 caracteres; descrição
/// opcional até 300 (vazia vira null); price de 0 a 9999.99 com no
/// máximo 2 casas decimais — <b>0 = "consultar"</b> (preço variável).
/// isAvailable omitido assume true; isFeatured omitido assume false;
/// durationMinutes omitido assume 30 (válido: 5–480); stockQuantity
/// omitido/null = estoque ilimitado, número (0–100000) = estoque
/// finito da comanda (0 já nasce esgotado).
/// O item entra no fim da categoria.
/// </summary>
public record CreateMenuItemRequest(
    string? Name,
    string? Description,
    decimal? Price,
    bool? IsAvailable,
    bool? IsFeatured,
    int? DurationMinutes = null,
    int? StockQuantity = null);

/// <summary>
/// Editar item (PUT, substitui os campos). <paramref name="CategoryId"/>
/// pode ser outra categoria do mesmo local — é assim que o item muda de
/// categoria; omitido/null mantém a atual. Ao mudar de categoria sem
/// <paramref name="SortOrder"/>, o item vai para o <b>fim</b> da nova
/// categoria; com sortOrder, entra naquela posição (0 = primeiro,
/// empurrando os seguintes; acima do fim é preso ao fim). sortOrder
/// também reposiciona dentro da mesma categoria. price 0 = "consultar".
/// isAvailable omitido assume true; isFeatured omitido assume false —
/// para alternar só um dos dois, use os PATCH de availability/featured.
/// durationMinutes omitido PRESERVA a duração atual (válido: 5–480).
/// Estoque: stockQuantity omitido PRESERVA o atual; número
/// define/repõe (0–100000); clearStockQuantity true volta para
/// ilimitado (mandar os dois é 400).
/// </summary>
public record UpdateMenuItemRequest(
    Guid? CategoryId,
    string? Name,
    string? Description,
    decimal? Price,
    bool? IsAvailable,
    bool? IsFeatured,
    int? SortOrder,
    int? DurationMinutes = null,
    int? StockQuantity = null,
    bool? ClearStockQuantity = null);

/// <summary>
/// Nova ordem dos itens de uma categoria: ids de TODOS os itens dela,
/// na ordem desejada. Id faltando, repetido ou de outra categoria é 400.
/// </summary>
public record ReorderMenuItemsRequest(IReadOnlyList<Guid>? ItemIds);

/// <summary>Alternar disponibilidade (esgotou / voltou): isAvailable é obrigatório.</summary>
public record UpdateMenuItemAvailabilityRequest(bool? IsAvailable);

/// <summary>Alternar destaque: isFeatured é obrigatório.</summary>
public record UpdateMenuItemFeaturedRequest(bool? IsFeatured);
