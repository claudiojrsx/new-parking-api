namespace Parking.Application.Dtos;

/// <summary>Registro público de um evento (clique, detalhe aberto...). Sem login, sem dado pessoal.</summary>
public record RecordParkingLotEventRequest(string? Type);

/// <summary>
/// Registro em lote (impressões da busca): vários estacionamentos de uma
/// vez, todos do mesmo tipo. Ids inexistentes ou inativos são ignorados.
/// </summary>
public record RecordParkingLotEventsBatchRequest(
    IReadOnlyList<Guid>? ParkingLotIds, string? Type);

/// <summary>Totais por tipo de evento num período.</summary>
public record MetricsTotalsResponse(
    int SearchImpressions,
    int DetailViews,
    int DirectionsClicks,
    int WhatsAppClicks,
    int CallClicks,
    int ShareClicks,
    int FavoriteClicks,
    /// <summary>Cardápio aberto (quiosque/bar).</summary>
    int MenuViews,
    /// <summary>Câmera pública assistida.</summary>
    int CameraViews,
    /// <summary>Cupons pegos pelos visitantes (registrado pelo servidor no claim).</summary>
    int CouponClaims,
    /// <summary>Cupons resgatados no balcão (registrado pelo servidor na validação).</summary>
    int CouponRedeems,
    /// <summary>Agenda de eventos do local aberta (eventView).</summary>
    int EventViews,
    /// <summary>Pedidos de reserva feitos (registrado pelo servidor no pedido).</summary>
    int ReservationRequests,
    /// <summary>Pedidos da comanda digital feitos (registrado pelo servidor no pedido).</summary>
    int MenuOrders)
{
    /// <summary>Cliques de intenção: como chegar + WhatsApp + ligar.</summary>
    public int ContactClicks => DirectionsClicks + WhatsAppClicks + CallClicks;
}

/// <summary>
/// Variação percentual vs. período anterior equivalente, por tipo.
/// null = período anterior zerado e atual maior que zero (sem base de
/// comparação); 0 = os dois zerados.
/// </summary>
public record MetricsVariationResponse(
    double? SearchImpressions,
    double? DetailViews,
    double? DirectionsClicks,
    double? WhatsAppClicks,
    double? CallClicks,
    double? ShareClicks,
    double? FavoriteClicks,
    double? MenuViews,
    double? CameraViews,
    double? CouponClaims,
    double? CouponRedeems,
    double? EventViews,
    double? ReservationRequests,
    double? MenuOrders);

/// <summary>Um dia da série diária (dia no fuso America/Sao_Paulo).</summary>
public record MetricsDailyResponse(string Date, MetricsTotalsResponse Totals);

/// <summary>Métricas de um estacionamento do dono num período (7 ou 30 dias).</summary>
public record ParkingLotMetricsResponse(
    Guid ParkingLotId,
    string Name,
    int Days,
    string FromDate,
    string ToDate,
    MetricsTotalsResponse Totals,
    MetricsTotalsResponse PreviousTotals,
    MetricsVariationResponse VariationPercent,
    /// <summary>(como chegar + WhatsApp + ligar) / visualizações do detalhe; null sem visualizações.</summary>
    double? ConversionRate,
    IReadOnlyList<MetricsDailyResponse> Daily);

/// <summary>Resumo de um lote dentro do resumo geral do dono.</summary>
public record ParkingLotMetricsSummaryItemResponse(
    Guid ParkingLotId,
    string Name,
    MetricsTotalsResponse Totals,
    MetricsTotalsResponse PreviousTotals,
    MetricsVariationResponse VariationPercent,
    double? ConversionRate);

/// <summary>
/// Métricas de todos os estacionamentos do dono: totais somados, série
/// diária somada e o recorte por lote (para o seletor do painel).
/// </summary>
public record OwnerMetricsSummaryResponse(
    int Days,
    string FromDate,
    string ToDate,
    MetricsTotalsResponse Totals,
    MetricsTotalsResponse PreviousTotals,
    MetricsVariationResponse VariationPercent,
    double? ConversionRate,
    IReadOnlyList<MetricsDailyResponse> Daily,
    IReadOnlyList<ParkingLotMetricsSummaryItemResponse> Lots);
