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
/// ordenadas com itens (preço 0 = "consultar", disponibilidade, destaque,
/// foto, estoque finito opcional e grupos de adicionais por item —
/// tamanho obrigatório com deltas, adicionais opcionais). Sem trava de
/// plano, como o cardápio sempre foi. Estacionamento não tem cardápio:
/// qualquer rota daqui num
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
    /// isAvailable omitido assume true; isFeatured omitido assume false;
    /// stockQuantity omitido/null = estoque ilimitado, número = finito.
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
    /// assume true; isFeatured omitido assume false. Estoque:
    /// stockQuantity omitido preserva, número define/repõe,
    /// clearStockQuantity true volta para ilimitado.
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
    /// Cria grupo de adicionais no item: { name, required?,
    /// minSelections?, maxSelections? } (omitidos: required false,
    /// min 1 se obrigatório senão 0, max 1). Teto de 10 grupos/item.
    /// Devolve o grupo criado, com options vazio.
    /// </summary>
    [HttpPost("items/{itemId:guid}/option-groups")]
    [ProducesResponseType(typeof(MenuItemOptionGroupResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuItemOptionGroupResponse>> CreateOptionGroup(
        Guid id, Guid itemId, CreateMenuItemOptionGroupRequest request,
        CancellationToken cancellationToken)
    {
        var response = await menuService.CreateOptionGroupAsync(
            OwnerId, id, itemId, request, cancellationToken);
        return Created($"/parking-lots/{id}/menu/items/{itemId}/option-groups/{response.Id}",
            response);
    }

    /// <summary>
    /// Edita grupo: { name?, required?, minSelections?, maxSelections?,
    /// sortOrder? } (omitido preserva). Grupo de outro item: 404.
    /// </summary>
    [HttpPut("items/{itemId:guid}/option-groups/{groupId:guid}")]
    [ProducesResponseType(typeof(MenuItemOptionGroupResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuItemOptionGroupResponse>> UpdateOptionGroup(
        Guid id, Guid itemId, Guid groupId,
        UpdateMenuItemOptionGroupRequest request,
        CancellationToken cancellationToken) =>
        Ok(await menuService.UpdateOptionGroupAsync(
            OwnerId, id, itemId, groupId, request, cancellationToken));

    /// <summary>Exclui o grupo e as opções dele. Renumera os restantes.</summary>
    [HttpDelete("items/{itemId:guid}/option-groups/{groupId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteOptionGroup(
        Guid id, Guid itemId, Guid groupId, CancellationToken cancellationToken)
    {
        await menuService.DeleteOptionGroupAsync(
            OwnerId, id, itemId, groupId, cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Reordena os grupos do item: { groupIds } com TODOS os grupos.
    /// Devolve o item atualizado.
    /// </summary>
    [HttpPut("items/{itemId:guid}/option-groups/order")]
    [ProducesResponseType(typeof(MenuItemResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuItemResponse>> ReorderOptionGroups(
        Guid id, Guid itemId, ReorderMenuItemOptionGroupsRequest request,
        CancellationToken cancellationToken) =>
        Ok(await menuService.ReorderOptionGroupsAsync(
            OwnerId, id, itemId, request, cancellationToken));

    /// <summary>
    /// Cria opção no grupo: { name, priceDelta (≥ 0, soma ao preço
    /// base; 0 = incluso), isAvailable? }. Teto de 50 opções/grupo.
    /// </summary>
    [HttpPost("items/{itemId:guid}/option-groups/{groupId:guid}/options")]
    [ProducesResponseType(typeof(MenuItemOptionResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuItemOptionResponse>> CreateOption(
        Guid id, Guid itemId, Guid groupId, CreateMenuItemOptionRequest request,
        CancellationToken cancellationToken)
    {
        var response = await menuService.CreateOptionAsync(
            OwnerId, id, itemId, groupId, request, cancellationToken);
        return Created(
            $"/parking-lots/{id}/menu/items/{itemId}/option-groups/{groupId}/options/{response.Id}",
            response);
    }

    /// <summary>
    /// Edita opção: { name?, priceDelta?, isAvailable?, sortOrder? }
    /// (omitido preserva). isAvailable false = opção esgotada (some do
    /// público). Opção de outro grupo: 404.
    /// </summary>
    [HttpPut("items/{itemId:guid}/option-groups/{groupId:guid}/options/{optionId:guid}")]
    [ProducesResponseType(typeof(MenuItemOptionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuItemOptionResponse>> UpdateOption(
        Guid id, Guid itemId, Guid groupId, Guid optionId,
        UpdateMenuItemOptionRequest request, CancellationToken cancellationToken) =>
        Ok(await menuService.UpdateOptionAsync(
            OwnerId, id, itemId, groupId, optionId, request, cancellationToken));

    /// <summary>Exclui a opção. Renumera as restantes do grupo.</summary>
    [HttpDelete("items/{itemId:guid}/option-groups/{groupId:guid}/options/{optionId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteOption(
        Guid id, Guid itemId, Guid groupId, Guid optionId,
        CancellationToken cancellationToken)
    {
        await menuService.DeleteOptionAsync(
            OwnerId, id, itemId, groupId, optionId, cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Reordena as opções do grupo: { optionIds } com TODAS as opções.
    /// Devolve o grupo atualizado.
    /// </summary>
    [HttpPut("items/{itemId:guid}/option-groups/{groupId:guid}/options/order")]
    [ProducesResponseType(typeof(MenuItemOptionGroupResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuItemOptionGroupResponse>> ReorderOptions(
        Guid id, Guid itemId, Guid groupId, ReorderMenuItemOptionsRequest request,
        CancellationToken cancellationToken) =>
        Ok(await menuService.ReorderOptionsAsync(
            OwnerId, id, itemId, groupId, request, cancellationToken));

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
