using System.Globalization;
using Parking.Application.Common;
using Parking.Application.Dtos;

namespace Parking.Application.Services;

/// <summary>
/// "Noite completa" (GET /public/parking-lots/{id}/night-plan, sem
/// login): a partir de um destino que não é estacionamento (bar,
/// quiosque de praia, pizzaria, café, estúdio de beleza, sorveteria,
/// padaria, perfumaria ou churrascaria),
/// sugere os
/// estacionamentos perto dele para a pessoa deixar o carro e ir a pé.
///
/// Serviço fino, sem regra de negócio nova: compõe o que já existe —
/// <see cref="ParkingLotService.GetPublicAsync"/> para o destino (só
/// ativo e aprovado; inexistente/inativo/pendente é o mesmo 404
/// genérico do detalhe público, sem vazar existência nem estado) e
/// <see cref="ParkingLotService.SearchPublicAsync"/> com
/// <c>type=parking</c> e as coordenadas do destino para as sugestões
/// (só estacionamentos ativos e aprovados, distância haversine,
/// <c>isOpenNow</c> em America/Sao_Paulo, <c>hasCoupon</c> só com cupom
/// pegável agora e a disponibilidade como cadastrada pelo dono). Sem
/// migration, sem configuração nova e sem dado pessoal/OwnerId — os
/// DTOs são os públicos de sempre.
///
/// Destino estacionamento (ativo e aprovado) é 400, decisão de
/// produto: a Noite completa parte de um destino e sugere onde
/// estacionar; partir de um estacionamento não faz sentido no fluxo.
/// Estacionamento inativo/pendente continua 404 genérico, como
/// qualquer local fora do ar.
///
/// Ranking (pontuação, maior primeiro; empate cai para menor
/// distância, cupom, reserva, nome e id, para a ordem ser estável):
/// aberto agora conhecido vale 40 (horário não informado, 15; fechado
/// conhecido, 0) e vaga conhecida vale 40 (totalSpots &gt; 0 e
/// availableSpots &gt; 0; sem dado — totalSpots 0 — vale 15; lotado
/// conhecido, 0). Cupom pegável soma 4 e reserva ligada soma 3: é
/// empurrão/desempate, capaz de passar um estacionamento no mesmo
/// estado até ~270 m mais perto, não de esconder um muito mais perto.
/// A distância desconta 15 pontos por km, então ela pesa forte: entre
/// iguais, o mais perto ganha sempre, e um aberto com vaga a 2 km
/// (50 pontos) ainda passa um sem nenhum dado colado no destino
/// (30 pontos) — mas não passa um aberto com vaga mais perto.
/// Fechado, lotado ou sem dado nunca é escondido: aparece com o
/// estado honesto no DTO (<c>isOpenNow</c>/<c>availability</c>), só
/// ranqueia pior. Disponibilidade nunca é inventada: sem dado
/// (totalSpots 0), não há código "spotsAvailable".
/// </summary>
public class NightPlanService(ParkingLotService parkingLotService,
    TimeProvider timeProvider)
{
    /// <summary>Raio padrão da busca de estacionamentos, em km.</summary>
    public const double DefaultRadiusKm = 2;

    /// <summary>Menor raio aceito, em km.</summary>
    public const double MinRadiusKm = 0.2;

    /// <summary>Maior raio aceito, em km.</summary>
    public const double MaxRadiusKm = 10;

    /// <summary>Quantidade padrão de sugestões.</summary>
    public const int DefaultLimit = 5;

    /// <summary>Máximo de sugestões por chamada.</summary>
    public const int MaxLimit = 10;

    /// <summary>
    /// Plano da noite do destino: destino ativo e aprovado, ou
    /// 404 genérico (inexistente/inativo/não aprovado) / 400
    /// (estacionamento, radiusKm fora de 0.2–10 ou limit fora de
    /// 1–10). Os parâmetros chegam como texto e são convertidos aqui
    /// para valor malformado (radiusKm=abc, limit=2.5) também ser o
    /// 400 em português de sempre, e não o erro padrão do framework.
    /// Parâmetro inválido é recusado antes de olhar o destino.
    /// </summary>
    public async Task<PublicNightPlanResponse> GetPublicAsync(Guid destinationId,
        string? radiusKm, string? limit,
        CancellationToken cancellationToken = default)
    {
        var effectiveRadiusKm = DefaultRadiusKm;
        if (!string.IsNullOrWhiteSpace(radiusKm)
            && (!double.TryParse(radiusKm.Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out effectiveRadiusKm)
                || !double.IsFinite(effectiveRadiusKm)
                || effectiveRadiusKm < MinRadiusKm
                || effectiveRadiusKm > MaxRadiusKm))
            throw new ValidationException(
                "radiusKm deve estar entre 0.2 e 10 (ex.: 2).");

        var effectiveLimit = DefaultLimit;
        if (!string.IsNullOrWhiteSpace(limit)
            && (!int.TryParse(limit.Trim(), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out effectiveLimit)
                || effectiveLimit < 1 || effectiveLimit > MaxLimit))
            throw new ValidationException(
                "limit deve ser um inteiro entre 1 e 10 (ex.: 5).");

        // Mesmo recorte do detalhe público: só ativo e aprovado existe
        // aqui; o resto é o 404 genérico de sempre.
        var destination = await parkingLotService.GetPublicAsync(
            destinationId, latitude: null, longitude: null, cancellationToken);
        if (destination.Type == "parking")
            throw new ValidationException(
                "A Noite completa parte de um bar, quiosque de praia, " +
                "pizzaria, café, estúdio de beleza, sorveteria, padaria ou " +
                "perfumaria: escolha um deles " +
                "como destino para ver os estacionamentos perto dele.");

        // Busca pública de sempre, recortada: só estacionamentos, a
        // partir das coordenadas do destino, dentro do raio. É ela quem
        // garante ativo/aprovado, haversine, aberto agora, cupom
        // pegável e disponibilidade — nada disso é recalculado aqui.
        var candidates = await parkingLotService.SearchPublicAsync(
            search: null, neighborhood: null,
            latitude: destination.Latitude, longitude: destination.Longitude,
            radiusKm: effectiveRadiusKm, onlyAvailable: false,
            type: "parking", cancellationToken: cancellationToken);

        var suggestions = candidates
            // O destino não é estacionamento e a busca é só de
            // estacionamentos, então ele já não vem; a exclusão fica
            // explícita para a regra não depender disso.
            .Where(place => place.Id != destination.Id)
            .Select(place => new
            {
                Place = place,
                DistanceKm = place.DistanceKm ?? 0,
                Score = Score(place, place.DistanceKm ?? 0),
            })
            .OrderByDescending(candidate => candidate.Score)
            .ThenBy(candidate => candidate.DistanceKm)
            .ThenByDescending(candidate => candidate.Place.HasCoupon)
            .ThenByDescending(candidate => candidate.Place.ReservationsEnabled)
            .ThenBy(candidate => candidate.Place.Name,
                StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(candidate => candidate.Place.Id)
            .Take(effectiveLimit)
            .Select(candidate => new PublicNightPlanSuggestionResponse(
                candidate.Place,
                candidate.DistanceKm,
                WalkingMinutes(candidate.DistanceKm),
                Reasons(candidate.Place)))
            .ToList();

        return new PublicNightPlanResponse(
            destination,
            timeProvider.GetUtcNow().UtcDateTime,
            effectiveRadiusKm,
            suggestions);
    }

    /// <summary>
    /// Pontuação do ranking (ver o resumo da classe): aberto agora e
    /// vaga conhecida mandam, distância desconta forte, cupom/reserva
    /// é empurrão pequeno. Estado desconhecido fica no meio — nem
    /// premiado como confirmado, nem punido como fechado/lotado.
    /// </summary>
    private static double Score(PublicParkingLotResponse place, double distanceKm)
    {
        var score = place.IsOpenNow switch
        {
            true => 40,
            null => 15,
            false => 0,
        };
        score += HasKnownSpots(place) ? 40
            : place.Availability.TotalSpots > 0 ? 0 // lotado conhecido
            : 15; // sem dado de vagas
        if (place.HasCoupon)
            score += 4;
        if (place.ReservationsEnabled)
            score += 3;
        return score - 15 * distanceKm;
    }

    /// <summary>
    /// Vaga conhecida e livre: total cadastrado e alguma vaga livre.
    /// totalSpots 0 é "sem dado" (o dono não informou), não lotação —
    /// availableSpots é forçado a 0 nesse caso, então ele sozinho não
    /// distingue lotado de desconhecido.
    /// </summary>
    private static bool HasKnownSpots(PublicParkingLotResponse place) =>
        place.Availability.TotalSpots > 0
        && place.Availability.AvailableSpots > 0;

    /// <summary>
    /// Códigos aplicáveis, sempre nesta ordem: nearby (sempre — está
    /// dentro do raio), spotsAvailable, openNow, coupon, reservation.
    /// </summary>
    private static IReadOnlyList<string> Reasons(PublicParkingLotResponse place)
    {
        var reasons = new List<string> { "nearby" };
        if (HasKnownSpots(place))
            reasons.Add("spotsAvailable");
        if (place.IsOpenNow == true)
            reasons.Add("openNow");
        if (place.HasCoupon)
            reasons.Add("coupon");
        if (place.ReservationsEnabled)
            reasons.Add("reservation");
        return reasons;
    }

    /// <summary>
    /// Estimativa de caminhada em minutos: distância em linha reta
    /// × 1,3 (o trajeto real pela rua é mais longo que a reta), a
    /// 5 km/h, arredondado para cima e no mínimo 1. É estimativa para
    /// rotular como tal na UI, não rota calculada.
    /// </summary>
    private static int WalkingMinutes(double distanceKm) =>
        Math.Max(1, (int)Math.Ceiling(distanceKm * 1.3 / 5 * 60));
}
