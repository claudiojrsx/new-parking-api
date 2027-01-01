using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Parking.Application.Common;
using Parking.Application.Dtos;
using Parking.Application.Services;

namespace Parking.Api.Controllers;

/// <summary>
/// CRUD dos locais do dono autenticado: estacionamentos, quiosques de
/// praia, bares, pizzarias, cafés, estúdios de beleza, sorveterias,
/// padarias, perfumarias e churrascarias. A
/// rota mantém o
/// nome histórico /parking-lots para todos os tipos; quem distingue é o
/// campo type do payload/resposta.
/// </summary>
[ApiController]
[Authorize]
[Route("parking-lots")]
public class ParkingLotsController(ParkingLotService parkingLotService,
    MetricsService metricsService,
    ReviewService reviewService) : ControllerBase
{
    private Guid OwnerId => Guid.Parse(User.FindFirstValue(JwtRegisteredClaimNames.Sub)!);

    /// <summary>
    /// Cria um local. type: "parking" (padrão quando omitido),
    /// "beachKiosk", "bar", "pizzeria", "cafe", "beautyStudio",
    /// "iceCreamShop", "bakery", "perfumery" ou "steakhouse" —
    /// imutável depois. Estacionamento exige
    /// priceTable e usa totalSpots/availableSpots (priceLevel/liveStatus
    /// são normalizados para null/"unknown"); os demais tipos usam priceLevel
    /// (1–4) e liveStatus ("unknown"/"quiet"/"moderate"/"busy") e dispensa
    /// tabela/vagas (omitidas ou enviadas, são ignoradas). description até
    /// 600 caracteres; tags até 8 (2–30 caracteres cada, sem duplicatas de
    /// caixa/acento). amenities só aceita os códigos do tipo (parking:
    /// covered, cameras, valet, motorcycles, evCharging, accessible, pix,
    /// creditCard; beachKiosk: beachService, showers, wifi, liveMusic,
    /// outdoorArea, petFriendly, kidsArea, accessible, pix, creditCard;
    /// bar: wifi, liveMusic, outdoorArea, petFriendly, kidsArea, tvSports,
    /// accessible, pix, creditCard; pizzeria: delivery, allYouCanEat,
    /// woodFiredOven, wifi, outdoorArea, petFriendly, kidsArea, accessible,
    /// pix, creditCard; cafe: wifi, remoteWork, petFriendly, outdoorArea,
    /// kidsArea, accessible, pix, creditCard; beautyStudio: onlineBooking,
    /// onSiteParking, accessible, wifi, pix, creditCard; iceCreamShop:
    /// selfService, acai, delivery, outdoorArea, petFriendly, kidsArea,
    /// accessible, wifi, pix, creditCard; bakery: breakfast, customOrders,
    /// delivery, wifi, outdoorArea, petFriendly, kidsArea, accessible, pix,
    /// creditCard; perfumery: samples, giftWrap, customOrders, accessible,
    /// wifi, pix, creditCard; steakhouse: allYouCanEat, saladBar,
    /// airConditioning, outdoorArea, onSiteParking, accessible, wifi,
    /// liveMusic, petFriendly, kidsArea, pix, creditCard) — código
    /// incompatível é 400 nomeando.
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(ParkingLotResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ParkingLotResponse>> Create(UpsertParkingLotRequest request,
        CancellationToken cancellationToken)
    {
        var response = await parkingLotService.CreateAsync(OwnerId, request, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = response.Id }, response);
    }

    /// <summary>Lista os locais ativos do dono (todos os tipos).</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ParkingLotResponse>>> List(CancellationToken cancellationToken) =>
        Ok(await parkingLotService.ListMineAsync(OwnerId, cancellationToken));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ParkingLotResponse>> GetById(Guid id, CancellationToken cancellationToken) =>
        Ok(await parkingLotService.GetMineAsync(OwnerId, id, cancellationToken));

    /// <summary>
    /// Edita um local. type diferente do salvo é 400 (tipo imutável);
    /// omitido/igual é ok. description/priceLevel/liveStatus/tags
    /// omitidos ou null preservam o salvo; description "" limpa, tags []
    /// limpa, priceLevel 0 limpa e liveStatus "unknown" limpa o movimento
    /// e o carimbo liveStatusUpdatedAt (mudar o movimento atualiza o
    /// carimbo). amenities omitido preserva, [] limpa, lista substitui
    /// (validada contra o tipo). Os demais tipos ignoram priceTable/vagas.
    /// </summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(ParkingLotResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ParkingLotResponse>> Update(Guid id, UpsertParkingLotRequest request,
        CancellationToken cancellationToken) =>
        Ok(await parkingLotService.UpdateAsync(OwnerId, id, request, cancellationToken));

    /// <summary>
    /// Transfere o local para outra conta dona existente, pelo
    /// e-mail ({ email, confirmEmail } iguais). Sai da sua conta na
    /// hora; status de aprovação e dados do local não mudam, e o
    /// novo dono recebe aviso. Local de outro dono: 404; e-mail sem
    /// conta, sem acesso de dono aprovado ou confirmação diferente:
    /// 400 em português.
    /// </summary>
    [HttpPost("{id:guid}/transfer")]
    [ProducesResponseType(typeof(TransferPlaceResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TransferPlaceResponse>> Transfer(Guid id,
        TransferPlaceRequest request, CancellationToken cancellationToken) =>
        Ok(await parkingLotService.TransferMineAsync(
            OwnerId, id, request, cancellationToken));

    /// <summary>Exclusão lógica: marca IsActive = false.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        await parkingLotService.DeleteAsync(OwnerId, id, cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Reenvia o local recusado para análise da administração (volta a
    /// "pending"). Local novo já nasce aguardando aprovação e invisível
    /// no público até ser aprovado; edição de aprovado não volta à fila.
    /// </summary>
    [HttpPost("{id:guid}/submit-review")]
    [ProducesResponseType(typeof(ParkingLotResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ParkingLotResponse>> SubmitReview(Guid id,
        CancellationToken cancellationToken) =>
        Ok(await parkingLotService.SubmitForReviewAsync(OwnerId, id, cancellationToken));

    /// <summary>
    /// Adiciona fotos ao fim da galeria (multipart/form-data, campo "files",
    /// um ou vários arquivos). Até 8 fotos por local, cada uma
    /// JPEG, PNG ou WebP de até 5 MB. A primeira da galeria é a capa
    /// (photoUrl sincronizado). Retorna o estacionamento atualizado, com
    /// photos[] ordenadas; URL relativa /uploads/... no storage Local
    /// ou absoluta do bucket no storage S3 (Storage:Provider).
    /// </summary>
    [HttpPost("{id:guid}/photos")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(42 * 1024 * 1024)]
    [ProducesResponseType(typeof(ParkingLotResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ParkingLotResponse>> UploadPhotos(Guid id,
        List<IFormFile>? files, CancellationToken cancellationToken)
    {
        if (files is null || files.Count == 0)
            throw new ValidationException("Selecione ao menos uma foto para enviar (campo \"files\").");

        var uploads = new List<ParkingLotService.PhotoUpload>();
        var streams = new List<Stream>();
        try
        {
            foreach (var file in files)
            {
                var stream = file.OpenReadStream();
                streams.Add(stream);
                uploads.Add(new ParkingLotService.PhotoUpload(
                    stream, file.FileName, file.ContentType, file.Length));
            }
            return Ok(await parkingLotService.UploadPhotosAsync(OwnerId, id, uploads,
                cancellationToken));
        }
        finally
        {
            foreach (var stream in streams)
                await stream.DisposeAsync();
        }
    }

    /// <summary>
    /// Remove uma foto da galeria (registro e arquivo), renumera a ordem e
    /// sincroniza a capa — se era a capa, a próxima assume. Outro dono ou
    /// foto de outro local: 404.
    /// </summary>
    [HttpDelete("{id:guid}/photos/{photoId:guid}")]
    [ProducesResponseType(typeof(ParkingLotResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ParkingLotResponse>> DeletePhoto(Guid id, Guid photoId,
        CancellationToken cancellationToken) =>
        Ok(await parkingLotService.DeletePhotoAsync(OwnerId, id, photoId, cancellationToken));

    /// <summary>
    /// Reordena a galeria: photoIds com os ids de TODAS as fotos, na ordem
    /// desejada (a primeira vira a capa — é assim que se define a capa).
    /// Id faltando, repetido ou de outro estacionamento: 400.
    /// </summary>
    [HttpPut("{id:guid}/photos/order")]
    [ProducesResponseType(typeof(ParkingLotResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ParkingLotResponse>> ReorderPhotos(Guid id,
        ReorderPhotosRequest request, CancellationToken cancellationToken) =>
        Ok(await parkingLotService.ReorderPhotosAsync(OwnerId, id,
            request.PhotoIds ?? [], cancellationToken));

    /// <summary>
    /// Atalho legado: envia ou substitui só a foto de capa
    /// (multipart/form-data, campo "file"), mantendo o restante da galeria.
    /// Só JPEG, PNG ou WebP de até 5 MB. Retorna o estacionamento atualizado.
    /// </summary>
    [HttpPost("{id:guid}/photo")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    [ProducesResponseType(typeof(ParkingLotResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ParkingLotResponse>> UploadPhoto(Guid id, IFormFile? file,
        CancellationToken cancellationToken)
    {
        if (file is null)
            throw new ValidationException("Selecione uma foto para enviar (campo \"file\").");

        await using var content = file.OpenReadStream();
        return Ok(await parkingLotService.UploadPhotoAsync(OwnerId, id, content,
            file.FileName, file.ContentType, file.Length, cancellationToken));
    }

    /// <summary>
    /// Atalho legado: remove a foto de capa (registro e arquivo); a próxima
    /// da galeria assume como capa.
    /// </summary>
    [HttpDelete("{id:guid}/photo")]
    [ProducesResponseType(typeof(ParkingLotResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ParkingLotResponse>> RemovePhoto(Guid id,
        CancellationToken cancellationToken) =>
        Ok(await parkingLotService.RemovePhotoAsync(OwnerId, id, cancellationToken));

    /// <summary>
    /// Métricas do local nos últimos days dias (7 ou 30, dia no
    /// fuso America/Sao_Paulo): totais por tipo, série diária, conversão
    /// (cliques de contato/direções sobre visualizações do detalhe) e
    /// variação vs. período anterior equivalente. Só o dono; outro dono
    /// recebe 404.
    /// </summary>
    [HttpGet("{id:guid}/metrics")]
    [ProducesResponseType(typeof(ParkingLotMetricsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ParkingLotMetricsResponse>> GetMetrics(
        Guid id, [FromQuery] int days = 7, CancellationToken cancellationToken = default) =>
        Ok(await metricsService.GetLotMetricsAsync(OwnerId, id, days, cancellationToken));

    /// <summary>
    /// Resumo de métricas de todos os locais do dono (totais,
    /// série diária somada e recorte por lote) nos últimos days dias.
    /// </summary>
    [HttpGet("metrics/summary")]
    [ProducesResponseType(typeof(OwnerMetricsSummaryResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<OwnerMetricsSummaryResponse>> GetMetricsSummary(
        [FromQuery] int days = 7, CancellationToken cancellationToken = default) =>
        Ok(await metricsService.GetSummaryAsync(OwnerId, days, cancellationToken));

    /// <summary>
    /// Avaliações do local do dono, incluindo as ocultas pela
    /// moderação (isHidden). Média, contagem e distribuição são só das
    /// visíveis; hiddenCount diz quantas estão ocultas. Outro dono: 404.
    /// </summary>
    [HttpGet("{id:guid}/reviews")]
    [ProducesResponseType(typeof(ParkingLotReviewsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ParkingLotReviewsResponse>> ListReviews(
        Guid id, [FromQuery] int page = 1, [FromQuery] int pageSize = 10,
        CancellationToken cancellationToken = default) =>
        Ok(await reviewService.ListForOwnerAsync(OwnerId, id, page, pageSize, cancellationToken));

    /// <summary>
    /// Moderação do dono: ocultar/reexibir (isHidden) e/ou responder
    /// (ownerResponse até 500 caracteres; vazio limpa a resposta). Campo
    /// omitido não mexe. O dono NÃO edita nota/comentário do visitante nem
    /// apaga a avaliação — oculta some do público e da média, mas continua
    /// existindo. Outro dono: 404.
    /// </summary>
    [HttpPatch("{id:guid}/reviews/{reviewId:guid}")]
    [ProducesResponseType(typeof(ReviewResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReviewResponse>> ModerateReview(
        Guid id, Guid reviewId, ModerateReviewRequest request,
        CancellationToken cancellationToken) =>
        Ok(await reviewService.ModerateAsync(OwnerId, id, reviewId, request, cancellationToken));

    /// <summary>
    /// Atualiza as vagas livres (o botão +/- do admin). Só estacionamento:
    /// outro tipo retorna 400 (ele informa o movimento ao vivo). Outro
    /// dono: 404.
    /// </summary>
    [HttpPatch("{id:guid}/availability")]
    [ProducesResponseType(typeof(AvailabilityResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AvailabilityResponse>> UpdateAvailability(Guid id,
        UpdateAvailabilityRequest request, CancellationToken cancellationToken) =>
        Ok(await parkingLotService.UpdateAvailabilityAsync(OwnerId, id, request, cancellationToken));

    /// <summary>
    /// Informa o movimento ao vivo de um local que não é estacionamento (botão rápido do
    /// dono): { "liveStatus": "quiet" | "moderate" | "busy" | "unknown" }.
    /// Atualiza liveStatusUpdatedAt (UTC) quando o valor muda; "unknown"
    /// limpa movimento e carimbo. Estacionamento retorna 400; outro dono,
    /// 404. Devolve o local atualizado (DTO da área do dono).
    /// </summary>
    [HttpPatch("{id:guid}/live-status")]
    [ProducesResponseType(typeof(ParkingLotResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ParkingLotResponse>> UpdateLiveStatus(Guid id,
        UpdateLiveStatusRequest request, CancellationToken cancellationToken) =>
        Ok(await parkingLotService.UpdateLiveStatusAsync(OwnerId, id, request, cancellationToken));
}
