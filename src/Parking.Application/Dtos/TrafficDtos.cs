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
/// mais a geometria para desenhar no mapa da própria Maré.
/// <paramref name="Points"/> é a linha da rota como pares
/// [latitude, longitude] (no máximo ~1.500 pontos, amostrados da
/// geometria da fonte mantendo início/fim). Origem/destino arredondados
/// a 3 casas e cache de ~5 min por grade, igual ao tempo de carro.
/// Sem voz nem passo a passo nesta versão — é a linha no mapa com
/// tempo/distância; a UI exibe a atribuição "Rota: TomTom".
/// </summary>
public record PublicRouteResponse(
    double Minutes,
    double? DelayMinutes,
    double DistanceKm,
    IReadOnlyList<double[]> Points);
