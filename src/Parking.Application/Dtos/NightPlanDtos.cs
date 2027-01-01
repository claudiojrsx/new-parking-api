namespace Parking.Application.Dtos;

/// <summary>
/// "Noite completa" de um destino (bar, quiosque, pizzaria, café,
/// estúdio de beleza, sorveteria, padaria, perfumaria ou churrascaria)
/// (GET /public/parking-lots/{id}/night-plan, sem login): o destino e os
/// estacionamentos perto dele, ranqueados para a noite (aberto agora e
/// com vaga conhecida primeiro, distância pesando forte, cupom/reserva
/// como empurrão — ver <see cref="Services.NightPlanService"/>).
/// <paramref name="Destination"/> e o <c>place</c> de cada sugestão são o
/// DTO público de sempre (<see cref="PublicParkingLotResponse"/>, sem
/// OwnerId nem dado pessoal); no destino, <c>distanceKm</c> vem null e
/// nas sugestões vem a distância até o destino, igual ao
/// <c>distanceKm</c> da sugestão. <paramref name="GeneratedAtUtc"/> é o
/// instante em que o plano foi montado (UTC) — aberto agora, vagas e
/// cupom são o retrato desse instante. <paramref name="RadiusKm"/> é o
/// raio efetivamente usado (padrão 2, válido de 0.2 a 10).
/// </summary>
public record PublicNightPlanResponse(
    PublicParkingLotResponse Destination,
    DateTime GeneratedAtUtc,
    double RadiusKm,
    IReadOnlyList<PublicNightPlanSuggestionResponse> Suggestions);

/// <summary>
/// Um estacionamento sugerido na Noite completa.
/// <paramref name="DistanceKm"/> é a distância em linha reta
/// (haversine) até o destino, em km com 3 casas, igual ao
/// <c>distanceKm</c> dentro de <paramref name="Place"/>.
/// <paramref name="WalkingMinutes"/> é só uma estimativa de caminhada
/// (linha reta × 1,3 de trajeto real, a 5 km/h, arredondado para cima,
/// mínimo 1) — a UI rotula como estimativa, não é rota calculada.
/// <paramref name="Reasons"/> traz só os códigos aplicáveis, sempre
/// nesta ordem: "nearby" (sempre — está dentro do raio),
/// "spotsAvailable" (disponibilidade conhecida: totalSpots &gt; 0 e
/// availableSpots &gt; 0), "openNow" (isOpenNow true pelo horário
/// cadastrado, fuso America/Sao_Paulo), "coupon" (hasCoupon: cupom
/// pegável agora) e "reservation" (reservationsEnabled). Fechado, sem
/// vaga ou sem dado não ganha o código correspondente, mas continua
/// aparecendo na lista com o estado honesto no DTO — só ranqueia pior.
/// </summary>
public record PublicNightPlanSuggestionResponse(
    PublicParkingLotResponse Place,
    double DistanceKm,
    int WalkingMinutes,
    IReadOnlyList<string> Reasons);
