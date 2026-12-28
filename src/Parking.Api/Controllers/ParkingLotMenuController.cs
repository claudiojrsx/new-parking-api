using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Parking.Application.Common;
using Parking.Application.Dtos;
using Parking.Application.Services;

namespace Parking.Api.Controllers;

/// <summary>
/// Cardápio do quiosque de praia ou bar do dono autenticado: categorias
/// ordenadas com itens (preço 0 = "consultar", disponibilidade, destaque
/// e foto). Estacionamento não tem cardápio: qualquer rota daqui num
/// local parking retorna 400; local de outro dono, 404; sem login, 401.
/// A leitura pública (sem login) é GET /public/parking-lots/{id}/menu.
/// </summary>
[ApiController]
[Authorize]
[Route("parking-lots/{id:guid}/menu")]
public class ParkingLotMenuController(MenuService menuService) : ControllerBase
{
    private Guid OwnerId => Guid.Parse(User.FindFirstValue(JwtRegisteredClaimNames.Sub)!);

    /// <summary>
    /// Cardápio completo do local: { parkingLotId, categories[] } com
    /// categorias e itens ordenados por sortOrder. Sem cardápio montado,
    /// categories vem vazio. Estacionamento: 400. Outro dono: 404.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(MenuResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuResponse>> GetMenu(Guid id,
        CancellationToken cancellationToken) =>
        Ok(await menuService.GetMineAsync(OwnerId, id, cancellationToken));

    /// <summary>
    /// Cria uma categoria no fim do cardápio (nome de 2 a 80 caracteres;
    /// máximo de 20 categorias). Retorna a categoria criada, com items
    /// vazio.
    /// </summary>
    [HttpPost("categories")]
    [ProducesResponseType(typeof(MenuCategoryResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuCategoryResponse>> CreateCategory(Guid id,
        UpsertMenuCategoryRequest request, CancellationToken cancellationToken)
    {
        var response = await menuService.CreateCategoryAsync(OwnerId, id, request,
            cancellationToken);
        return Created($"/parking-lots/{id}/menu", response);
    }

    /// <summary>Renomeia uma categoria (nome de 2 a 80 caracteres).</summary>
    [HttpPut("categories/{categoryId:guid}")]
    [ProducesResponseType(typeof(MenuCategoryResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuCategoryResponse>> UpdateCategory(Guid id,
        Guid categoryId, UpsertMenuCategoryRequest request,
        CancellationToken cancellationToken) =>
        Ok(await menuService.UpdateCategoryAsync(OwnerId, id, categoryId, request,
            cancellationToken));

    /// <summary>
    /// Exclui a categoria e os itens dela em cascata, apagando também os
    /// arquivos de foto dos itens. As categorias restantes são
    /// renumeradas.
    /// </summary>
    [HttpDelete("categories/{categoryId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteCategory(Guid id, Guid categoryId,
        CancellationToken cancellationToken)
    {
        await menuService.DeleteCategoryAsync(OwnerId, id, categoryId, cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Reordena as categorias: categoryIds com os ids de TODAS as
    /// categorias do cardápio, na ordem desejada. Id faltando, repetido
    /// ou de outro local: 400. Retorna o cardápio inteiro.
    /// </summary>
    [HttpPut("categories/order")]
    [ProducesResponseType(typeof(MenuResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuResponse>> ReorderCategories(Guid id,
        ReorderMenuCategoriesRequest request, CancellationToken cancellationToken) =>
        Ok(await menuService.ReorderCategoriesAsync(OwnerId, id, request,
            cancellationToken));

    /// <summary>
    /// Cria um item no fim da categoria. Nome de 2 a 80 caracteres,
    /// descrição opcional até 300, price de 0 a 9999.99 com no máximo 2
    /// casas decimais — <b>0 = "consultar"</b> (preço variável).
    /// isAvailable omitido assume true; isFeatured omitido assume false.
    /// Máximo de 200 itens por cardápio.
    /// </summary>
    [HttpPost("categories/{categoryId:guid}/items")]
    [ProducesResponseType(typeof(MenuItemResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuItemResponse>> CreateItem(Guid id, Guid categoryId,
        CreateMenuItemRequest request, CancellationToken cancellationToken)
    {
        var response = await menuService.CreateItemAsync(OwnerId, id, categoryId, request,
            cancellationToken);
        return Created($"/parking-lots/{id}/menu", response);
    }

    /// <summary>
    /// Edita um item (substitui os campos). categoryId de outra
    /// categoria do mesmo local move o item: sem sortOrder ele vai para
    /// o <b>fim</b> da nova categoria; com sortOrder, entra naquela
    /// posição (0 = primeiro). sortOrder também reposiciona dentro da
    /// mesma categoria. price 0 = "consultar". isAvailable omitido
    /// assume true; isFeatured omitido assume false.
    /// </summary>
    [HttpPut("items/{itemId:guid}")]
    [ProducesResponseType(typeof(MenuItemResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuItemResponse>> UpdateItem(Guid id, Guid itemId,
        UpdateMenuItemRequest request, CancellationToken cancellationToken) =>
        Ok(await menuService.UpdateItemAsync(OwnerId, id, itemId, request,
            cancellationToken));

    /// <summary>Exclui o item e apaga o arquivo da foto dele.</summary>
    [HttpDelete("items/{itemId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteItem(Guid id, Guid itemId,
        CancellationToken cancellationToken)
    {
        await menuService.DeleteItemAsync(OwnerId, id, itemId, cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Reordena os itens de uma categoria: itemIds com os ids de TODOS
    /// os itens dela, na ordem desejada. Id faltando, repetido ou de
    /// outra categoria: 400. Retorna o cardápio inteiro.
    /// </summary>
    [HttpPut("categories/{categoryId:guid}/items/order")]
    [ProducesResponseType(typeof(MenuResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuResponse>> ReorderItems(Guid id, Guid categoryId,
        ReorderMenuItemsRequest request, CancellationToken cancellationToken) =>
        Ok(await menuService.ReorderItemsAsync(OwnerId, id, categoryId, request,
            cancellationToken));

    /// <summary>
    /// Alterna a disponibilidade do item: { "isAvailable": false } marca
    /// esgotado (continua visível no cardápio); true volta a vender.
    /// </summary>
    [HttpPatch("items/{itemId:guid}/availability")]
    [ProducesResponseType(typeof(MenuItemResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuItemResponse>> UpdateItemAvailability(Guid id,
        Guid itemId, UpdateMenuItemAvailabilityRequest request,
        CancellationToken cancellationToken) =>
        Ok(await menuService.UpdateItemAvailabilityAsync(OwnerId, id, itemId, request,
            cancellationToken));

    /// <summary>Alterna o destaque do item: { "isFeatured": true | false }.</summary>
    [HttpPatch("items/{itemId:guid}/featured")]
    [ProducesResponseType(typeof(MenuItemResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuItemResponse>> UpdateItemFeatured(Guid id,
        Guid itemId, UpdateMenuItemFeaturedRequest request,
        CancellationToken cancellationToken) =>
        Ok(await menuService.UpdateItemFeaturedAsync(OwnerId, id, itemId, request,
            cancellationToken));

    /// <summary>
    /// Envia ou substitui a foto do item (multipart/form-data, campo
    /// "file"): JPEG, PNG ou WebP de até 5 MB, mesma validação da
    /// galeria. Retorna o item atualizado, com photoUrl relativo
    /// (/uploads/... no Local, absoluta do bucket no S3).
    /// </summary>
    [HttpPost("items/{itemId:guid}/photo")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    [ProducesResponseType(typeof(MenuItemResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuItemResponse>> UploadItemPhoto(Guid id, Guid itemId,
        IFormFile? file, CancellationToken cancellationToken)
    {
        if (file is null)
            throw new ValidationException("Selecione uma foto para enviar (campo \"file\").");

        await using var content = file.OpenReadStream();
        return Ok(await menuService.UploadItemPhotoAsync(OwnerId, id, itemId, content,
            file.FileName, file.ContentType, file.Length, cancellationToken));
    }

    /// <summary>Remove a foto do item (registro e arquivo). Sem foto, é no-op.</summary>
    [HttpDelete("items/{itemId:guid}/photo")]
    [ProducesResponseType(typeof(MenuItemResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuItemResponse>> RemoveItemPhoto(Guid id, Guid itemId,
        CancellationToken cancellationToken) =>
        Ok(await menuService.RemoveItemPhotoAsync(OwnerId, id, itemId, cancellationToken));
}
