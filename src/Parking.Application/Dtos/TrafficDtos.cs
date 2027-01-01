namespace Parking.Application.Dtos;

/// <summary>
/// Configuração pública do trânsito (GET /public/traffic/config, sem
/// login): só diz se a camada está ligada no servidor (chave TomTom
/// configurada). A chave nunca sai daqui — tiles e tempo de carro são
/// pedidos à própria API, que faz proxy com a chave guardada no
/// servidor. <paramref name="Enabled"/> false = front esconde a camada
/// de trânsito e o tempo de carro, sem erro.
/// </summary>
public record PublicTrafficConfigResponse(bool Enabled);

/// <summary>
/// Tempo de carro com trânsito entre dois pontos
/// (GET /public/traffic/drive-time, sem login), via TomTom Routing
/// (traffic=true, rota mais rápida de carro). <paramref name="Minutes"/>
/// é o tempo estimado já com o trânsito atual (1 casa decimal);
/// <paramref name="DelayMinutes"/> é quanto desse tempo é atraso de
/// trânsito (null se a fonte não trouxer); <paramref name="DistanceKm"/>
/// é a distância da rota (2 casas). Origem/destino são arredondados a
/// 3 casas (~110 m) antes de sair do servidor e a resposta é cacheada
/// por essa grade por ~5 min — é estimativa para decidir, não promessa
/// de chegada. A UI exibe a atribuição "Trânsito: TomTom".
/// </summary>
public record PublicDriveTimeResponse(
    double Minutes,
    double? DelayMinutes,
    double DistanceKm);

/// <summary>
/// Rota de carro com trânsito entre dois pontos
/// (GET /public/traffic/route, sem login), via TomTom Routing
/// (traffic=true, rota mais rápida): mesmo resumo do tempo de carro
/// mais a geometria para desenhar no mapa da própria Maré e o passo a
/// passo das manobras em pt-BR.
/// <paramref name="Points"/> é a linha da rota como pares
/// [latitude, longitude] (no máximo ~1.500 pontos, amostrados da
/// geometria da fonte mantendo início/fim). Origem/destino arredondados
/// a 3 casas e cache de ~5 min por grade, igual ao tempo de carro.
/// <paramref name="Steps"/> é o passo a passo (campo novo, opcional
/// para o front antigo, que só lê minutes/delayMinutes/distanceKm/
/// points): null = a fonte não trouxe instruções para esta rota (a
/// linha continua válida; o front esconde a lista), lista vazia nunca
/// é devolvida. A UI exibe a atribuição "Rota: TomTom".
/// </summary>
public record PublicRouteResponse(
    double Minutes,
    double? DelayMinutes,
    double DistanceKm,
    IReadOnlyList<double[]> Points,
    IReadOnlyList<PublicRouteStepResponse>? Steps = null);

/// <summary>
/// Uma manobra do passo a passo da rota (item de
/// <see cref="PublicRouteResponse.Steps"/>, na ordem do trajeto),
/// traduzida da instrução de guidance da TomTom pedida com
/// instructionsType=text e language=pt-BR.
/// <paramref name="Instruction"/> é o texto pronto em pt-BR (ex.:
/// "Vire à direita na Avenida Ana Costa"); se a fonte não trouxer
/// texto, o servidor monta um texto curto em pt-BR a partir do código
/// da manobra — nunca vem vazio.
/// <paramref name="Maneuver"/> é o código da manobra da TomTom, como
/// veio (DEPART, STRAIGHT, KEEP_RIGHT, BEAR_RIGHT, TURN_RIGHT,
/// SHARP_RIGHT, KEEP_LEFT, BEAR_LEFT, TURN_LEFT, SHARP_LEFT,
/// MAKE_UTURN, ENTER_MOTORWAY, TAKE_EXIT, MOTORWAY_EXIT_LEFT/RIGHT,
/// ROUNDABOUT_CROSS/RIGHT/LEFT/BACK, FOLLOW, ARRIVE, ARRIVE_LEFT,
/// ARRIVE_RIGHT etc.) — o front mapeia para ícone/seta e trata código
/// desconhecido como "seguir em frente" (a TomTom pode criar códigos
/// novos). <paramref name="InstructionType"/> é o tipo da instrução
/// (TURN, ROAD_CHANGE, LOCATION_DEPARTURE, LOCATION_ARRIVAL,
/// DIRECTION_INFO, LOCATION_WAYPOINT) ou null.
/// <paramref name="Street"/> é a rua/via depois da manobra (ou a que
/// deve ser seguida), null se a fonte não nomear;
/// <paramref name="RoadNumbers"/> são os números da via (ex.:
/// ["SP-160"]), vazio sem número; <paramref name="SignpostText"/> é o
/// texto da placa de sinalização relevante, null sem placa;
/// <paramref name="ExitNumber"/> é o número da saída (rodovia) e
/// <paramref name="RoundaboutExitNumber"/> a saída da rotatória,
/// null quando não se aplica.
/// Distâncias em metros inteiros:
/// <paramref name="DistanceFromStartMeters"/> é quanto já se andou da
/// origem até esta manobra; <paramref name="DistanceFromPreviousMeters"/>
/// é a distância da manobra anterior até esta ("em 300 m, vire...";
/// 0 na primeira); <paramref name="DistanceToNextMeters"/> é quanto
/// falta desta até a próxima (null na última, a chegada).
/// <paramref name="TravelTimeFromStartSeconds"/> é o tempo estimado da
/// origem até a manobra, null se a fonte não trouxer.
/// <paramref name="Latitude"/>/<paramref name="Longitude"/> são o ponto
/// da manobra (para centrar o mapa/destacar no trajeto), null se a
/// fonte não trouxer ponto válido.
/// </summary>
public record PublicRouteStepResponse(
    string Instruction,
    string? Maneuver,
    string? InstructionType,
    string? Street,
    IReadOnlyList<string> RoadNumbers,
    string? SignpostText,
    string? ExitNumber,
    int? RoundaboutExitNumber,
    int DistanceFromStartMeters,
    int DistanceFromPreviousMeters,
    int? DistanceToNextMeters,
    int? TravelTimeFromStartSeconds,
    double? Latitude,
    double? Longitude);

/// <summary>
/// Uma faixa do raio de alcance (isócrona) de carro: o polígono do que
/// dá para alcançar em até <paramref name="Minutes"/> minutos de carro
/// com o trânsito atual. <paramref name="Boundary"/> é o contorno como
/// pares [latitude, longitude], em ordem (sentido anti-horário da
/// fonte), fechado (o último ponto repete o primeiro) e amostrado
/// para no máximo ~1.000 pontos. É aproximação da fonte: pode incluir
/// trecho inalcançável e deixar de fora trecho alcançável — a UI
/// apresenta como "alcance aproximado", nunca como garantia.
/// </summary>
public record PublicReachableRangeBandResponse(
    int Minutes,
    IReadOnlyList<double[]> Boundary);

/// <summary>
/// Raio de alcance de carro (GET /public/traffic/reachable-range, sem
/// login), via TomTom calculateReachableRange (traffic=true,
/// travelMode=car, routeType=fastest, orçamento de tempo): uma faixa
/// por tempo pedido (só 5, 10 e/ou 15 minutos — outro valor é 400).
/// <paramref name="Mode"/> é sempre "car": a TomTom proíbe
/// travelMode=pedestrian/bicycle no calculateReachableRange, então
/// raio a pé NÃO existe neste endpoint (mode=pedestrian é 400
/// explicando isso; a pé o front desenha círculo honesto rotulado
/// como estimativa, sem fingir isócrona).
/// <paramref name="Center"/> é o centro do polígono como
/// [latitude, longitude] (origem encaixada na via pela fonte; a
/// origem pedida é arredondada a 3 casas antes de sair do servidor,
/// igual à rota). <paramref name="Ranges"/> vem ordenado por minutos
/// crescente e pode vir parcial: se uma faixa falhar na fonte e outra
/// der certo, só as que deram certo voltam (todas falhando = 503).
/// Cache de ~5 min por grade+faixa no servidor. A UI exibe a
/// atribuição "Alcance: TomTom".
/// </summary>
public record PublicReachableRangeResponse(
    string Mode,
    double[] Center,
    IReadOnlyList<PublicReachableRangeBandResponse> Ranges);
