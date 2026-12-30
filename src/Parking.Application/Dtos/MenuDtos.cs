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
/// em vez de R$ 0,00. <paramref name="IsAvailable"/> false = esgotado
/// (continua visível). <paramref name="PhotoUrl"/> é a URL pública da
/// foto (relativa /uploads/... no Local, absoluta do bucket no S3);
/// null = sem foto. <paramref name="DurationMinutes"/> é a duração do
/// serviço (5–480, padrão 30) — no estúdio de beleza é o tempo que o
/// agendamento ocupa na agenda; nos demais tipos é só informação.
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
    int DurationMinutes);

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
/// durationMinutes omitido assume 30 (válido: 5–480).
/// O item entra no fim da categoria.
/// </summary>
public record CreateMenuItemRequest(
    string? Name,
    string? Description,
    decimal? Price,
    bool? IsAvailable,
    bool? IsFeatured,
    int? DurationMinutes = null);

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
/// </summary>
public record UpdateMenuItemRequest(
    Guid? CategoryId,
    string? Name,
    string? Description,
    decimal? Price,
    bool? IsAvailable,
    bool? IsFeatured,
    int? SortOrder,
    int? DurationMinutes = null);

/// <summary>
/// Nova ordem dos itens de uma categoria: ids de TODOS os itens dela,
/// na ordem desejada. Id faltando, repetido ou de outra categoria é 400.
/// </summary>
public record ReorderMenuItemsRequest(IReadOnlyList<Guid>? ItemIds);

/// <summary>Alternar disponibilidade (esgotou / voltou): isAvailable é obrigatório.</summary>
public record UpdateMenuItemAvailabilityRequest(bool? IsAvailable);

/// <summary>Alternar destaque: isFeatured é obrigatório.</summary>
public record UpdateMenuItemFeaturedRequest(bool? IsFeatured);
