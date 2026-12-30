using Parking.Application.Common;
using Parking.Application.Dtos;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;

namespace Parking.Application.Services;

/// <summary>
/// Métricas do painel do dono: registro público de eventos (busca,
/// detalhe, cliques) e leitura agregada para o dono autenticado.
///
/// Privacidade: nenhum evento guarda IP, user-agent, cookie ou
/// identificador de visitante — só estacionamento, tipo e instante.
/// É métrica de produto, não auditoria: os números podem ser inflados
/// por robôs, e o limite por IP (no controller) só contém abuso óbvio.
/// </summary>
public class MetricsService(
    IParkingLotRepository parkingLots,
    IParkingLotEventRepository events,
    PlanGate planGate,
    TimeProvider timeProvider)
{
    /// <summary>Máximo de locais por chamada em lote (impressões).</summary>
    public const int MaxBatchSize = 100;

    private static readonly TimeZoneInfo SaoPauloTimeZone =
        TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    // Códigos da API <-> enum do Domain (o Domain não conhece JSON).
    // couponClaim/couponRedeem/reservationRequest/menuOrder NÃO estão
    // aqui de propósito: são registrados só pelo servidor
    // (CouponService, no claim/resgate de verdade; ReservationService,
    // no pedido de reserva de verdade; MenuOrderService, no pedido da
    // comanda de verdade), e o endpoint público de eventos recusa esses
    // tipos com 400 — senão qualquer um inflaria o painel na mão.
    private static readonly IReadOnlyDictionary<string, ParkingLotEventType> TypeByCode =
        new Dictionary<string, ParkingLotEventType>(StringComparer.OrdinalIgnoreCase)
        {
            ["searchImpression"] = ParkingLotEventType.SearchImpression,
            ["detailView"] = ParkingLotEventType.DetailView,
            ["directionsClick"] = ParkingLotEventType.DirectionsClick,
            ["whatsAppClick"] = ParkingLotEventType.WhatsAppClick,
            ["callClick"] = ParkingLotEventType.CallClick,
            ["shareClick"] = ParkingLotEventType.ShareClick,
            ["favoriteClick"] = ParkingLotEventType.FavoriteClick,
            ["menuView"] = ParkingLotEventType.MenuView,
            ["cameraView"] = ParkingLotEventType.CameraView,
            ["eventView"] = ParkingLotEventType.EventView,
        };

    // ----- registro público (sem login) -----

    /// <summary>
    /// Registra um evento de um estacionamento ativo. Lote inexistente ou
    /// inativo é ignorado em silêncio (não revela o que existe); tipo
    /// inválido é 400.
    /// </summary>
    public async Task RecordAsync(Guid parkingLotId, string? typeCode,
        CancellationToken cancellationToken = default)
    {
        var type = ParseType(typeCode);
        var activeIds = await events.ListActiveIdsAsync([parkingLotId], cancellationToken);
        if (activeIds.Count == 0)
            return;

        await events.AddRangeAsync(
            [ParkingLotEvent.Create(parkingLotId, type, NowUtc())], cancellationToken);
        await events.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Registra o mesmo tipo de evento para vários estacionamentos
    /// (impressões da busca). Ids repetidos contam uma vez; inexistentes
    /// ou inativos são ignorados.
    /// </summary>
    public async Task RecordBatchAsync(IReadOnlyList<Guid>? parkingLotIds, string? typeCode,
        CancellationToken cancellationToken = default)
    {
        var type = ParseType(typeCode);
        if (parkingLotIds is null || parkingLotIds.Count == 0)
            throw new ValidationException("Informe ao menos um local (parkingLotIds).");
        if (parkingLotIds.Count > MaxBatchSize)
            throw new ValidationException(
                $"No máximo {MaxBatchSize} locais por chamada.");

        var distinctIds = parkingLotIds.Where(id => id != Guid.Empty).Distinct().ToList();
        var activeIds = await events.ListActiveIdsAsync(distinctIds, cancellationToken);
        if (activeIds.Count == 0)
            return;

        var now = NowUtc();
        await events.AddRangeAsync(
            activeIds.Select(id => ParkingLotEvent.Create(id, type, now)), cancellationToken);
        await events.SaveChangesAsync(cancellationToken);
    }

    // ----- leitura do dono (autenticado) -----

    /// <summary>Métricas de um estacionamento do dono. Outro dono recebe 404.</summary>
    public async Task<ParkingLotMetricsResponse> GetLotMetricsAsync(
        Guid ownerId, Guid parkingLotId, int days, CancellationToken cancellationToken = default)
    {
        ValidateDays(days);
        var lot = await parkingLots.GetByIdAsync(parkingLotId, cancellationToken);
        if (lot is null || lot.OwnerId != ownerId)
            throw new NotFoundException("Local não encontrado.");
        // Trava de plano: métricas do dono são Pro/Multi. O registro
        // público de eventos continua acontecendo sem plano — o que
        // trava é ACESSAR o painel; ao assinar, o histórico está lá.
        await planGate.RequireAsync(ownerId, PlanFeature.Metrics,
            cancellationToken);

        var period = Period(days);
        var rows = await events.ListByLotsAsync(
            [lot.Id], period.PreviousFromUtc, period.ToUtc, cancellationToken);
        var (current, previous, daily) = Aggregate(rows, period);

        return new ParkingLotMetricsResponse(
            lot.Id, lot.Name, days,
            period.FromDate.ToString("yyyy-MM-dd"), period.ToDate.ToString("yyyy-MM-dd"),
            current, previous, Variation(current, previous), Conversion(current), daily);
    }

    /// <summary>Resumo de todos os estacionamentos ativos do dono, com recorte por lote.</summary>
    public async Task<OwnerMetricsSummaryResponse> GetSummaryAsync(
        Guid ownerId, int days, CancellationToken cancellationToken = default)
    {
        ValidateDays(days);
        await planGate.RequireAsync(ownerId, PlanFeature.Metrics,
            cancellationToken);
        var lots = await parkingLots.ListByOwnerAsync(ownerId, cancellationToken);
        var period = Period(days);
        var rows = lots.Count == 0
            ? []
            : await events.ListByLotsAsync(
                lots.Select(l => l.Id).ToList(), period.PreviousFromUtc, period.ToUtc,
                cancellationToken);

        var (current, previous, daily) = Aggregate(rows, period);
        var items = lots.Select(lot =>
        {
            var (lotCurrent, lotPrevious, _) = Aggregate(
                rows.Where(r => r.ParkingLotId == lot.Id).ToList(), period);
            return new ParkingLotMetricsSummaryItemResponse(
                lot.Id, lot.Name, lotCurrent, lotPrevious,
                Variation(lotCurrent, lotPrevious), Conversion(lotCurrent));
        }).ToList();

        return new OwnerMetricsSummaryResponse(
            days,
            period.FromDate.ToString("yyyy-MM-dd"), period.ToDate.ToString("yyyy-MM-dd"),
            current, previous, Variation(current, previous), Conversion(current),
            daily, items);
    }

    // ----- agregação -----

    private record MetricsPeriod(
        DateOnly FromDate, DateOnly ToDate,
        DateTime FromUtc, DateTime ToUtc, DateTime PreviousFromUtc);

    /// <summary>
    /// Período = últimos N dias incluindo hoje, com o dia cortado no fuso
    /// America/Sao_Paulo. O período anterior é a janela equivalente logo
    /// antes, para a variação.
    /// </summary>
    private MetricsPeriod Period(int days)
    {
        var todaySp = DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), SaoPauloTimeZone).DateTime);
        var fromDate = todaySp.AddDays(-(days - 1));
        var previousFromDate = fromDate.AddDays(-days);
        return new MetricsPeriod(
            fromDate, todaySp,
            StartOfDayUtc(fromDate), StartOfDayUtc(todaySp.AddDays(1)),
            StartOfDayUtc(previousFromDate));
    }

    private static DateTime StartOfDayUtc(DateOnly dateSp)
    {
        var midnightSp = dateSp.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(midnightSp, SaoPauloTimeZone);
    }

    private (MetricsTotalsResponse Current, MetricsTotalsResponse Previous,
        IReadOnlyList<MetricsDailyResponse> Daily) Aggregate(
        IReadOnlyList<ParkingLotEvent> rows, MetricsPeriod period)
    {
        var currentRows = rows.Where(r => r.OccurredAtUtc >= period.FromUtc).ToList();
        var previousRows = rows.Where(r => r.OccurredAtUtc < period.FromUtc).ToList();

        var daily = new List<MetricsDailyResponse>();
        for (var date = period.FromDate; date <= period.ToDate; date = date.AddDays(1))
        {
            var dayRows = currentRows
                .Where(r => DateInSaoPaulo(r.OccurredAtUtc) == date)
                .ToList();
            daily.Add(new MetricsDailyResponse(
                date.ToString("yyyy-MM-dd"), Totals(dayRows)));
        }

        return (Totals(currentRows), Totals(previousRows), daily);
    }

    private static DateOnly DateInSaoPaulo(DateTime utc) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.SpecifyKind(utc, DateTimeKind.Utc), SaoPauloTimeZone));

    private static MetricsTotalsResponse Totals(IReadOnlyCollection<ParkingLotEvent> rows) => new(
        rows.Count(r => r.Type == ParkingLotEventType.SearchImpression),
        rows.Count(r => r.Type == ParkingLotEventType.DetailView),
        rows.Count(r => r.Type == ParkingLotEventType.DirectionsClick),
        rows.Count(r => r.Type == ParkingLotEventType.WhatsAppClick),
        rows.Count(r => r.Type == ParkingLotEventType.CallClick),
        rows.Count(r => r.Type == ParkingLotEventType.ShareClick),
        rows.Count(r => r.Type == ParkingLotEventType.FavoriteClick),
        rows.Count(r => r.Type == ParkingLotEventType.MenuView),
        rows.Count(r => r.Type == ParkingLotEventType.CameraView),
        rows.Count(r => r.Type == ParkingLotEventType.CouponClaim),
        rows.Count(r => r.Type == ParkingLotEventType.CouponRedeem),
        rows.Count(r => r.Type == ParkingLotEventType.EventView),
        rows.Count(r => r.Type == ParkingLotEventType.ReservationRequest),
        rows.Count(r => r.Type == ParkingLotEventType.MenuOrder));

    private static MetricsVariationResponse Variation(
        MetricsTotalsResponse current, MetricsTotalsResponse previous) => new(
        Percent(current.SearchImpressions, previous.SearchImpressions),
        Percent(current.DetailViews, previous.DetailViews),
        Percent(current.DirectionsClicks, previous.DirectionsClicks),
        Percent(current.WhatsAppClicks, previous.WhatsAppClicks),
        Percent(current.CallClicks, previous.CallClicks),
        Percent(current.ShareClicks, previous.ShareClicks),
        Percent(current.FavoriteClicks, previous.FavoriteClicks),
        Percent(current.MenuViews, previous.MenuViews),
        Percent(current.CameraViews, previous.CameraViews),
        Percent(current.CouponClaims, previous.CouponClaims),
        Percent(current.CouponRedeems, previous.CouponRedeems),
        Percent(current.EventViews, previous.EventViews),
        Percent(current.ReservationRequests, previous.ReservationRequests),
        Percent(current.MenuOrders, previous.MenuOrders));

    private static double? Percent(int current, int previous)
    {
        if (previous == 0)
            return current == 0 ? 0 : null;
        return Math.Round((current - previous) * 100.0 / previous, 1);
    }

    private static double? Conversion(MetricsTotalsResponse totals) =>
        totals.DetailViews == 0
            ? null
            : Math.Round((double)totals.ContactClicks / totals.DetailViews, 4);

    private static ParkingLotEventType ParseType(string? typeCode)
    {
        if (!string.IsNullOrWhiteSpace(typeCode)
            && TypeByCode.TryGetValue(typeCode.Trim(), out var type))
            return type;
        throw new ValidationException(
            "Tipo de evento inválido. Use searchImpression, detailView, directionsClick, " +
            "whatsAppClick, callClick, shareClick, favoriteClick, menuView, " +
            "cameraView ou eventView. (couponClaim, couponRedeem, " +
            "reservationRequest e menuOrder são registrados só pelo servidor.)");
    }

    private static void ValidateDays(int days)
    {
        if (days is not (7 or 30))
            throw new ValidationException("O período (days) deve ser 7 ou 30.");
    }

    private DateTime NowUtc() => timeProvider.GetUtcNow().UtcDateTime;
}
