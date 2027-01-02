using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Parking.Application.Dtos;
using Parking.Application.Services;

namespace Parking.Api.Controllers;

/// <summary>
/// Busca pública de locais (sem login): estacionamentos, quiosques de
/// praia, bares, pizzarias, cafés, estúdios de beleza, sorveterias,
/// padarias, perfumarias e churrascarias. Só
/// ativos, sem
/// dados do dono. A rota mantém o nome histórico /public/parking-lots
/// para todos os tipos.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("public/parking-lots")]
public class PublicParkingLotsController(
    ParkingLotService parkingLotService,
    MetricsService metricsService,
    ReviewService reviewService,
    MenuService menuService,
    CouponService couponService,
    PlaceEventService placeEventService,
    PlaceWeatherService placeWeatherService,
    NightPlanService nightPlanService,
    IMemoryCache cache) : ControllerBase
{
    // Limite anti-abuso dos eventos: no máximo 300 eventos por minuto por
    // IP (contagem só em memória — o IP nunca é gravado no banco). É
    // contenção de abuso óbvio, não antifraude: métrica de produto pode
    // ser inflada por robô, e o painel é lido com esse desconto.
    private const int MaxEventsPerMinutePerIp = 300;

    // Limite anti-abuso do mapa de calor: retrato leve e cacheado por
    // ~1 min, mas sem freio viraria varredura de recortes queimando
    // banco; 60/min por IP (só memória) é folga para abrir/atualizar
    // a camada no mapa.
    private const int MaxHeatmapPerMinutePerIp = 60;

    private bool TryConsumeHeatmapBudget()
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "desconhecido";
        var key = $"heatmap:{ip}";
        var used = cache.GetOrCreate(key, entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(1);
            return 0;
        });
        if (used + 1 > MaxHeatmapPerMinutePerIp)
            return false;
        cache.Set(key, used + 1, TimeSpan.FromMinutes(1));
        return true;
    }

    private bool TryConsumeEventBudget(int eventCount)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "desconhecido";
        var key = $"metrics-events:{ip}";
        var used = cache.GetOrCreate(key, entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(1);
            return 0;
        });
        if (used + eventCount > MaxEventsPerMinutePerIp)
            return false;
        cache.Set(key, used + eventCount, TimeSpan.FromMinutes(1));
        return true;
    }

    private IActionResult TooManyEvents() => StatusCode(
        StatusCodes.Status429TooManyRequests,
        new { error = "Muitos eventos registrados. Aguarde um minuto e tente de novo." });

    // Limite anti-abuso das avaliações: no máximo 30 escritas (publicar/
    // editar/apagar) por minuto por IP, contagem só em memória — o IP
    // nunca é gravado. Sem conta de usuário, é contenção de abuso óbvio,
    // não antifraude: a moderação do dono é a segunda linha.
    private const int MaxReviewWritesPerMinutePerIp = 30;

    private bool TryConsumeReviewBudget()
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "desconhecido";
        var key = $"reviews:{ip}";
        var used = cache.GetOrCreate(key, entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(1);
            return 0;
        });
        if (used + 1 > MaxReviewWritesPerMinutePerIp)
            return false;
        cache.Set(key, used + 1, TimeSpan.FromMinutes(1));
        return true;
    }

    private ActionResult TooManyReviews() => StatusCode(
        StatusCodes.Status429TooManyRequests,
        new { error = "Muitas avaliações enviadas. Aguarde um minuto e tente de novo." });

    // Limite anti-abuso dos cupons: no máximo 30 chamadas (pegar cupom +
    // status em lote, mesma chave do PublicCouponsController) por minuto
    // por IP, contagem só em memória — o IP nunca é gravado. Sem conta de
    // usuário, é contenção de abuso óbvio (enumeração de códigos e claim
    // em massa), não antifraude: um cupom por aparelho por campanha e o
    // limite da campanha são as outras linhas.
    private const int MaxCouponCallsPerMinutePerIp = 30;

    private bool TryConsumeCouponBudget()
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "desconhecido";
        var key = $"coupons:{ip}";
        var used = cache.GetOrCreate(key, entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(1);
            return 0;
        });
        if (used + 1 > MaxCouponCallsPerMinutePerIp)
            return false;
        cache.Set(key, used + 1, TimeSpan.FromMinutes(1));
        return true;
    }

    private ActionResult TooManyCoupons() => StatusCode(
        StatusCodes.Status429TooManyRequests,
        new { error = "Muitas consultas de cupom. Aguarde um minuto e tente de novo." });

    /// <summary>
    /// Lista locais ativos de todos os tipos. Todos os parâmetros são
    /// opcionais: type (parking, beachKiosk, bar, pizzeria, cafe,
    /// beautyStudio, iceCreamShop, bakery, perfumery ou steakhouse; omitido, vazio ou all = todos; ou
    /// lista separada por vírgula com lógica OU entre tipos, ex.:
    /// type=bar,pizzeria,cafe,iceCreamShop,bakery,steakhouse — item inválido/vazio é 400,
    /// duplicados são deduplicados), search (nome/endereço/bairro/descrição/
    /// etiquetas, sem diferenciar acentos), neighborhood,
    /// latitude+longitude (juntas; ordena por distância e preenche
    /// distanceKm), radiusKm (exige coordenadas), onlyAvailable (só
    /// estacionamento com vagas livres — os demais tipos ficam fora),
    /// onlyOpenNow (só abertos agora pelo horário cadastrado, fuso
    /// America/Sao_Paulo; sem horário cadastrado fica fora), amenities
    /// (códigos separados por vírgula — covered, cameras, valet,
    /// motorcycles, evCharging, accessible, pix, creditCard, beachService,
    /// showers, wifi, liveMusic, outdoorArea, petFriendly, kidsArea,
    /// tvSports, delivery, allYouCanEat, woodFiredOven, remoteWork,
    /// onlineBooking, onSiteParking, selfService, acai, breakfast,
    /// customOrders, samples, giftWrap — lógica E:
    /// precisa ter todas as
    /// pedidas), sort (distance,
    /// priceAsc, priceDesc, name ou rating = melhor avaliados, sem
    /// avaliação por último; onlyWithCoupon (só locais com cupom pegável
    /// agora — campanha ativa, na janela e não esgotada),
    /// onlyHappeningToday (só locais com evento da agenda hoje, fuso
    /// America/Sao_Paulo — inclui o de ontem ainda rolando por virada de
    /// madrugada; combinável com os demais filtros); preço = primeira
    /// hora no estacionamento e
    /// faixa priceLevel nos demais tipos, sem faixa por último — na busca
    /// de todos os tipos agrupa estacionamentos, quiosques, bares,
    /// pizzarias, cafés, estúdios de beleza, sorveterias, padarias e
    /// perfumarias nessa ordem e ordena pelo preço dentro do grupo; limit (1 a 100,
    /// fora disso 400) corta o resultado já ordenado — a vitrine inicial da
    /// home pede os 24 mais próximos sem baixar a cidade inteira; omitido mantém o
    /// padrão: distância com coordenadas, nome sem) e minRating (média
    /// mínima das avaliações visíveis, de 1 a 5; sem avaliação fica fora).
    /// type, código de comodidade, sort ou minRating inválido retorna 400.
    /// Cada item traz hasEvents, eventCount (eventos ativos) e
    /// todayEvent (primeiro evento de hoje, ou null), além de type,
    /// description, priceLevel, liveStatus,
    /// liveStatusUpdatedAt, tags, isOpenNow (null = horário não
    /// informado), openingStatusLabel, todayHoursLabel, weeklyHours,
    /// amenities, averageRating (null sem avaliações) e reviewCount.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<PublicParkingLotResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<PublicParkingLotResponse>>> Search(
        [FromQuery] string? search,
        [FromQuery] string? neighborhood,
        [FromQuery] double? latitude,
        [FromQuery] double? longitude,
        [FromQuery] double? radiusKm,
        [FromQuery] bool onlyAvailable = false,
        [FromQuery] bool onlyOpenNow = false,
        [FromQuery] string? amenities = null,
        [FromQuery] string? sort = null,
        [FromQuery] double? minRating = null,
        [FromQuery] string? type = null,
        [FromQuery] bool onlyWithCoupon = false,
        [FromQuery] bool onlyHappeningToday = false,
        [FromQuery] string? city = null,
        [FromQuery] int? limit = null,
        CancellationToken cancellationToken = default)
    {
        // Cache curto da busca (90 s): a home dispara a mesma busca
        // para todo visitante e cada miss varre o catálogo inteiro no
        // Neon (transferência). Coordenadas arredondadas a ~100 m na
        // chave — distância exibida varia no máximo isso dentro da
        // janela. Parâmetro inválido nunca entra (o serviço lança
        // 400 antes de gravar).
        var cacheKey = FormattableString.Invariant(
            $"public-search:{search?.Trim().ToLowerInvariant()}:{neighborhood?.Trim().ToLowerInvariant()}:{latitude:F3}:{longitude:F3}:{radiusKm}:{onlyAvailable}:{onlyOpenNow}:{amenities?.Trim().ToLowerInvariant()}:{sort?.Trim().ToLowerInvariant()}:{minRating}:{type?.Trim().ToLowerInvariant()}:{onlyWithCoupon}:{onlyHappeningToday}:{city?.Trim().ToLowerInvariant()}:{limit}");
        if (!cache.TryGetValue(cacheKey, out IReadOnlyList<PublicParkingLotResponse>? result)
            || result is null)
        {
            result = await parkingLotService.SearchPublicAsync(
                search, neighborhood, latitude, longitude, radiusKm, onlyAvailable,
                onlyOpenNow, amenities, sort, minRating, type, onlyWithCoupon,
                onlyHappeningToday, city, limit, cancellationToken);
            cache.Set(cacheKey, result, TimeSpan.FromSeconds(90));
        }
        Response.Headers.CacheControl = "public, max-age=60";
        return Ok(result);
    }

    /// <summary>
    /// Cidades com locais ativos e aprovados (seletor principal da
    /// busca): nome, UF, slug (?cidade=), contagem e centro do mapa.
    /// A cidade é derivada do endereço cadastrado.
    /// </summary>
    [HttpGet("cities")]
    [ProducesResponseType(typeof(IReadOnlyList<PublicCityResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<PublicCityResponse>>> Cities(
        CancellationToken cancellationToken = default)
    {
        // Cidades mudam devagar (aprovação de local): 10 min de cache
        // poupa varrer o catálogo no Neon a cada abertura da home.
        const string cacheKey = "public-cities";
        if (!cache.TryGetValue(cacheKey, out IReadOnlyList<PublicCityResponse>? result)
            || result is null)
        {
            result = await parkingLotService.ListPublicCitiesAsync(cancellationToken);
            cache.Set(cacheKey, result, TimeSpan.FromMinutes(10));
        }
        Response.Headers.CacheControl = "public, max-age=600";
        return Ok(result);
    }

    /// <summary>
    /// Faixa "Ao vivo na cidade" da home: contagens reais agregadas
    /// (abertos agora, eventos hoje, música ao vivo abertos, cupons
    /// pegáveis, movimento recente) do recorte — city (slug de
    /// ?cidade=) ou latitude+longitude (raio de 10 km). Cacheada
    /// ~1 min no servidor e no navegador: é retrato leve, não dado
    /// pessoal nem do dono.
    /// </summary>
    [HttpGet("live")]
    [ProducesResponseType(typeof(PublicLiveSummaryResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PublicLiveSummaryResponse>> Live(
        [FromQuery] string? city,
        [FromQuery] double? latitude,
        [FromQuery] double? longitude,
        CancellationToken cancellationToken = default)
    {
        var cacheKey = FormattableString.Invariant(
            $"live-summary:{city?.Trim().ToLowerInvariant()}:{latitude:F3}:{longitude:F3}");
        if (!cache.TryGetValue(cacheKey, out PublicLiveSummaryResponse? result)
            || result is null)
        {
            result = await parkingLotService.GetPublicLiveSummaryAsync(
                city, latitude, longitude, cancellationToken);
            cache.Set(cacheKey, result, TimeSpan.FromMinutes(5));
        }
        Response.Headers.CacheControl = "public, max-age=300";
        return Ok(result);
    }

    /// <summary>
    /// Mapa de calor de movimento (camada do mapa): pontos leves
    /// { id, type, latitude, longitude, intensity (0–1), source
    /// ("liveStatus"|"parkingOccupancy"), liveStatus, updatedAt }
    /// dos locais ativos e aprovados com movimento informado
    /// recentemente (quiet 0,35, moderate 0,65, busy 1,0) ou ocupação
    /// de vagas conhecida no estacionamento. Parâmetros opcionais:
    /// maxAgeHours (janela de frescor, padrão 24, de 1 a 168) e
    /// recorte minLat/maxLat/minLng/maxLng (os quatro juntos).
    /// Resposta { generatedAt, maxAgeHours, totalPoints, points },
    /// cacheada ~1 min no servidor e no navegador; lista vazia é
    /// normal (sem movimento recente informado). Sem dado pessoal nem
    /// do dono — só coordenada pública do local e intensidade.
    /// </summary>
    [HttpGet("heatmap")]
    [ProducesResponseType(typeof(PublicHeatmapResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<PublicHeatmapResponse>> Heatmap(
        [FromQuery] int? maxAgeHours,
        [FromQuery] double? minLat,
        [FromQuery] double? maxLat,
        [FromQuery] double? minLng,
        [FromQuery] double? maxLng,
        CancellationToken cancellationToken = default)
    {
        if (!TryConsumeHeatmapBudget())
            return StatusCode(StatusCodes.Status429TooManyRequests,
                new { error = "Muitos pedidos do mapa de calor. Aguarde um minuto e tente de novo." });

        // Cache curto por janela+recorte (grade de 3 casas no recorte,
        // igual ao resto do mapa): movimento muda devagar e a camada
        // pode ser aberta por muita gente ao mesmo tempo. Parâmetro
        // inválido nunca entra no cache (o serviço lança 400 antes).
        var cacheKey = FormattableString.Invariant(
            $"heatmap-response:{maxAgeHours?.ToString() ?? "padrao"}:{minLat:F3}:{maxLat:F3}:{minLng:F3}:{maxLng:F3}");
        if (!cache.TryGetValue(cacheKey, out PublicHeatmapResponse? result)
            || result is null)
        {
            result = await parkingLotService.GetPublicHeatmapAsync(
                maxAgeHours, minLat, maxLat, minLng, maxLng, cancellationToken);
            cache.Set(cacheKey, result, TimeSpan.FromMinutes(5));
        }
        Response.Headers.CacheControl = "public, max-age=300";
        return Ok(result);
    }

    /// <summary>
    /// Locais ativos de uma lista de ids (favoritos do aparelho):
    /// GET /public/parking-lots/by-ids?ids=id1,id2,... — máximo de 100 ids,
    /// mesmo DTO público da busca (sem dados do dono), na ordem pedida.
    /// Ids inexistentes ou inativos são omitidos; id malformado é 400.
    /// </summary>
    [HttpGet("by-ids")]
    [ProducesResponseType(typeof(IReadOnlyList<PublicParkingLotResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<PublicParkingLotResponse>>> GetByIds(
        [FromQuery] string? ids, CancellationToken cancellationToken = default) =>
        Ok(await parkingLotService.GetPublicByIdsAsync(ids, cancellationToken));

    /// <summary>Detalhe público de um estacionamento ativo. latitude+longitude opcionais preenchem distanceKm.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(PublicParkingLotResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PublicParkingLotResponse>> GetById(Guid id,
        [FromQuery] double? latitude,
        [FromQuery] double? longitude,
        CancellationToken cancellationToken = default) =>
        Ok(await parkingLotService.GetPublicAsync(id, latitude, longitude, cancellationToken));

    /// <summary>
    /// Cardápio público (sem login; no estúdio de beleza, a lista de
    /// serviços; na perfumaria, o catálogo de produtos): categorias e itens
    /// ordenados por sortOrder, price 0 = "consultar", isAvailable false
    /// = esgotado. Local inexistente, inativo ou estacionamento (não tem
    /// cardápio): 404. Local sem cardápio montado devolve
    /// categories vazio. Os DTOs da busca/detalhe trazem hasMenu e
    /// menuItemCount para decidir se mostra o botão do cardápio.
    /// </summary>
    [HttpGet("{id:guid}/menu")]
    [ProducesResponseType(typeof(MenuResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuResponse>> GetMenu(Guid id,
        CancellationToken cancellationToken = default) =>
        Ok(await menuService.GetPublicAsync(id, cancellationToken));

    /// <summary>
    /// Clima e condição do mar do quiosque de praia (sem login), da
    /// Open-Meteo (Forecast + Marine, com cache de ~30 min por grade de
    /// coordenadas — observedAtUtc é o instante da observação, em UTC).
    /// Só quiosque ativo e aprovado: inexistente, pendente/recusado/
    /// suspenso e qualquer outro tipo são o mesmo 404 genérico, sem
    /// vazar existência nem tipo. weather/marine pode vir null (fonte
    /// fora do ar ou sem dado na coordenada) e campos individuais
    /// também; as duas fontes sem dado = 503. A UI exibe a atribuição
    /// "Dados: Open-Meteo" (CC BY 4.0). Ver seção "Clima e condição do
    /// mar no quiosque" do README.
    /// </summary>
    [HttpGet("{id:guid}/weather")]
    [ProducesResponseType(typeof(PublicWeatherResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<PublicWeatherResponse>> GetWeather(Guid id,
        CancellationToken cancellationToken = default) =>
        Ok(await placeWeatherService.GetPublicAsync(id, cancellationToken));

    /// <summary>
    /// "Noite completa" do destino (bar, quiosque, pizzaria, café,
    /// estúdio de beleza, sorveteria, padaria, perfumaria ou churrascaria; sem login): o destino e os
    /// estacionamentos ativos/aprovados perto dele, ranqueados para a
    /// noite (aberto agora conhecido e com vaga conhecida primeiro,
    /// distância pesando forte, cupom pegável/reserva como empurrão —
    /// fechado, lotado ou sem dado aparece com o estado honesto no
    /// DTO, só ranqueia pior). radiusKm: padrão 2, válido de 0.2 a 10;
    /// limit: padrão 5, válido de 1 a 10; fora disso, 400 em
    /// português. Cada sugestão traz place (DTO público de sempre, com
    /// distanceKm até o destino), distanceKm (linha reta, haversine),
    /// walkingMinutes (estimativa: reta × 1,3 a 5 km/h, mínimo 1 — a
    /// UI rotula como estimativa) e reasons só com os códigos
    /// aplicáveis, nesta ordem: nearby (sempre), spotsAvailable
    /// (vaga conhecida livre), openNow, coupon, reservation. Destino
    /// inexistente, inativo ou não aprovado é o mesmo 404 genérico do
    /// detalhe público; destino estacionamento ativo/aprovado é 400
    /// (a Noite completa não parte de estacionamento). Ver seção "Noite
    /// completa" do README.
    /// </summary>
    [HttpGet("{id:guid}/night-plan")]
    [ProducesResponseType(typeof(PublicNightPlanResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PublicNightPlanResponse>> GetNightPlan(Guid id,
        [FromQuery] string? radiusKm,
        [FromQuery] string? limit,
        CancellationToken cancellationToken = default) =>
        Ok(await nightPlanService.GetPublicAsync(id, radiusKm, limit,
            cancellationToken));

    /// <summary>
    /// Cupons do local (sem login): campanhas ativas dentro da janela, com
    /// remainingCount (null = sem limite) e status active — ou exhausted
    /// quando o limite de cupons pegos já bateu (aparece marcada, para a
    /// tela mostrar o estado). Pausada, futura e expirada ficam fora.
    /// Local inexistente ou inativo: 404. Os DTOs da busca/detalhe trazem
    /// hasCoupon e couponCount (só campanhas pegáveis) para o selo no card.
    /// </summary>
    [HttpGet("{id:guid}/coupons")]
    [ProducesResponseType(typeof(IReadOnlyList<PublicCouponCampaignResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<PublicCouponCampaignResponse>>> GetCoupons(
        Guid id, CancellationToken cancellationToken) =>
        Ok(await couponService.ListPublicAsync(id, cancellationToken));

    /// <summary>
    /// Pega um cupom da campanha (login opcional), pelo header X-Device-Token —
    /// o token aleatório que o aplicativo guarda no aparelho; o servidor
    /// grava só o hash SHA-256 dele (nunca o token, IP ou user-agent). Um
    /// cupom por aparelho por campanha: pegar de novo devolve o mesmo
    /// código com alreadyClaimed=true (mesmo já usado/expirado, com o
    /// status correspondente). Cupom novo só com campanha ativa, na janela
    /// e abaixo do limite de pegos — fora disso, 409 em português
    /// (pausada/ainda não começou/vencida/esgotada). Campanha de outro
    /// local ou local inativo: 404. O código é legível (MARE-XXXX-XXXX)
    /// para mostrar no balcão, onde o dono valida. Com JWT válido, o
    /// cupom vincula na conta (um por conta por campanha, de qualquer
    /// aparelho; já tendo pelo aparelho, vincula o mesmo) e o header é
    /// dispensável; sem login ou com token inválido, segue anônimo como
    /// sempre. Ver seção "Conta do visitante" do README. Campanha-
    /// recompensa (pointsCost preenchido) é a exceção: anônimo é 401
    /// orientando entrar na conta, logado sem saldo é 400 dizendo
    /// quantos faltam e logado com saldo debita os pontos ao pegar —
    /// ver seção "Pontos e fidelidade" do README.
    /// </summary>
    [HttpPost("{id:guid}/coupons/{campaignId:guid}/claim")]
    [ProducesResponseType(typeof(CouponClaimResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<CouponClaimResponse>> ClaimCoupon(Guid id,
        Guid campaignId,
        [FromHeader(Name = "X-Device-Token")] string? deviceToken,
        CancellationToken cancellationToken)
    {
        if (!TryConsumeCouponBudget())
            return TooManyCoupons();
        return Ok(await couponService.ClaimAsync(id, campaignId, deviceToken,
            User.GetOptionalUserId(), cancellationToken));
    }

    /// <summary>
    /// Agenda pública de eventos do local (sem login): ocorrências dos
    /// eventos ativos com início de hoje até hoje + 13 dias (14 dias a
    /// partir de hoje, fuso America/Sao_Paulo), mais a ocorrência de
    /// ontem que virou a madrugada e ainda está rolando (data de ontem,
    /// isToday e isOngoing true). Ordenadas por data/hora de início.
    /// category: "liveMusic", "happyHour", "feijoada", "sportsTv",
    /// "party", "promotion" ou "other". Local inexistente, inativo ou
    /// não aprovado: 404. Os DTOs da busca/detalhe trazem hasEvents,
    /// eventCount e todayEvent para o selo no card. (O POST nesta mesma
    /// rota é o registro de métrica — outra coisa.)
    /// </summary>
    [HttpGet("{id:guid}/events")]
    [ProducesResponseType(typeof(PublicPlaceEventsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PublicPlaceEventsResponse>> GetEvents(Guid id,
        CancellationToken cancellationToken) =>
        Ok(await placeEventService.ListPublicAsync(id, cancellationToken));

    /// <summary>
    /// Avaliações visíveis do local (mais recentes primeiro),
    /// com média, contagem e distribuição por nota (só visíveis).
    /// page começa em 1; pageSize de 1 a 50 (padrão 10).
    /// </summary>
    [HttpGet("{id:guid}/reviews")]
    [ProducesResponseType(typeof(ParkingLotReviewsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ParkingLotReviewsResponse>> ListReviews(Guid id,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken cancellationToken = default) =>
        Ok(await reviewService.ListPublicAsync(id, page, pageSize, cancellationToken));

    /// <summary>
    /// Publica a avaliação do visitante (login opcional): nota de 1 a 5, nome de
    /// exibição (2–40), comentário opcional (até 500) e reviewerToken — o
    /// token aleatório que o aplicativo guarda no aparelho. O servidor
    /// grava só o hash SHA-256 do token (nunca o token, IP ou user-agent).
    /// Uma avaliação por aparelho por local: reenviar com o mesmo
    /// token atualiza a própria (200) em vez de duplicar; a primeira vez
    /// retorna 201. Com JWT válido, vincula na conta (uma por conta por
    /// local, de qualquer aparelho), o nome é opcional (padrão: nome da
    /// conta) e o reviewerToken também; sem login ou com token inválido,
    /// segue anônimo como sempre.
    /// </summary>
    [HttpPost("{id:guid}/reviews")]
    [ProducesResponseType(typeof(ReviewResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ReviewResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<ReviewResponse>> UpsertReview(Guid id,
        UpsertReviewRequest request, CancellationToken cancellationToken)
    {
        if (!TryConsumeReviewBudget())
            return TooManyReviews();
        var result = await reviewService.UpsertAsync(id, request,
            User.GetOptionalUserId(), cancellationToken);
        return result.Created
            ? StatusCode(StatusCodes.Status201Created, result.Review)
            : Ok(result.Review);
    }

    /// <summary>
    /// A avaliação do próprio aparelho, pelo header X-Reviewer-Token (o
    /// mesmo token enviado ao publicar); logado, a da conta tem
    /// preferência e o header é dispensável. 404 se ainda não avaliou o
    /// local — é o que alimenta o "você já avaliou".
    /// </summary>
    [HttpGet("{id:guid}/reviews/mine")]
    [ProducesResponseType(typeof(ReviewResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReviewResponse>> GetMyReview(Guid id,
        [FromHeader(Name = "X-Reviewer-Token")] string? reviewerToken,
        CancellationToken cancellationToken) =>
        Ok(await reviewService.GetMineAsync(id, reviewerToken,
            User.GetOptionalUserId(), cancellationToken));

    /// <summary>
    /// Apaga a avaliação do próprio aparelho (header X-Reviewer-Token);
    /// logado, apaga a da conta. Só o visitante apaga a dele — o dono,
    /// na moderação, só oculta.
    /// </summary>
    [HttpDelete("{id:guid}/reviews/mine")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> DeleteMyReview(Guid id,
        [FromHeader(Name = "X-Reviewer-Token")] string? reviewerToken,
        CancellationToken cancellationToken)
    {
        if (!TryConsumeReviewBudget())
            return TooManyReviews();
        await reviewService.DeleteMineAsync(id, reviewerToken,
            User.GetOptionalUserId(), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Registra um evento de métrica do local (detailView,
    /// directionsClick, whatsAppClick, callClick, shareClick, favoriteClick,
    /// menuView — cardápio aberto —, cameraView — câmera pública assistida —,
    /// eventView — agenda de eventos aberta —
    /// ou searchImpression), sem login e sem
    /// dado pessoal — só o tipo e o
    /// instante ficam gravados. Local inexistente ou inativo é
    /// ignorado em silêncio (204 do mesmo jeito); tipo inválido é 400.
    /// couponClaim/couponRedeem/reservationRequest são recusados aqui
    /// (400): cupom pego/resgatado e pedido de reserva são registrados
    /// só pelo servidor, no claim/validação/pedido de verdade, para
    /// ninguém inflar o painel na mão.
    /// </summary>
    [HttpPost("{id:guid}/events")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> RecordEvent(Guid id, RecordParkingLotEventRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryConsumeEventBudget(1))
            return TooManyEvents();
        await metricsService.RecordAsync(id, request.Type, cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Registra o mesmo evento para vários locais de uma vez
    /// (impressões da busca pública: type=searchImpression). Máximo de
    /// 100 ids por chamada; repetidos contam uma vez e inexistentes ou
    /// inativos são ignorados.
    /// </summary>
    [HttpPost("events/batch")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> RecordEventsBatch(
        RecordParkingLotEventsBatchRequest request, CancellationToken cancellationToken)
    {
        if (!TryConsumeEventBudget(request.ParkingLotIds?.Count ?? 1))
            return TooManyEvents();
        await metricsService.RecordBatchAsync(
            request.ParkingLotIds, request.Type, cancellationToken);
        return NoContent();
    }
}
