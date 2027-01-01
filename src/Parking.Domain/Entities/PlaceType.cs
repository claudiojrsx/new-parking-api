namespace Parking.Domain.Entities;

/// <summary>
/// Tipo do local cadastrado na plataforma. O Parking nasceu só com
/// estacionamentos, mas a base (busca/mapa, galeria, avaliações, métricas,
/// favoritos, horário/aberto agora) é a mesma para todos os tipos — muda o
/// que faz sentido para cada um:
///
/// - <see cref="Parking"/>: vagas e tabela de preços (primeira hora etc.);
/// - os demais (<see cref="BeachKiosk"/>, <see cref="Bar"/>,
///   <see cref="Pizzeria"/>, <see cref="Cafe"/>,
///   <see cref="BeautyStudio"/>, <see cref="IceCreamShop"/>,
///   <see cref="Bakery"/>, <see cref="Perfumery"/> e
///   <see cref="Steakhouse"/>): faixa de preço
///   (<see cref="ParkingLot.PriceLevel"/>, 1–4), movimento ao vivo
///   (<see cref="ParkingLot.LiveStatus"/>), cardápio/lista de serviços,
///   sem vagas nem tabela de preços.
///
/// O tipo é <b>imutável</b> depois da criação (a Application recusa edição
/// com tipo diferente) e é gravado como texto na coluna <c>Type</c> de
/// <c>ParkingLots</c> ("parking"/"beachKiosk"/"bar"/"pizzeria"/"cafe"/
/// "beautyStudio"/"iceCreamShop"/"bakery"/"perfumery"/"steakhouse" — os
/// mesmos códigos da
/// API; o mapeamento fica na configuração do EF, na Infrastructure).
/// Registros anteriores a esta etapa nascem como <see cref="Parking"/>
/// pelo default da coluna. As rotas e tabelas mantêm os nomes históricos
/// (<c>/parking-lots</c>, <c>ParkingLots</c>) por compatibilidade.
/// </summary>
public enum PlaceType
{
    Parking = 0,
    BeachKiosk = 1,
    Bar = 2,
    Pizzeria = 3,
    Cafe = 4,
    BeautyStudio = 5,
    IceCreamShop = 6,
    Bakery = 7,
    Perfumery = 8,
    Steakhouse = 9,
}

/// <summary>
/// Movimento ao vivo de um local que não é estacionamento, informado pelo dono
/// (não é sensor nem contagem automática). <see cref="Unknown"/> = não
/// informado (também é o estado permanente de um estacionamento, que usa
/// vagas em vez de movimento). Gravado como texto na coluna
/// <c>LiveStatus</c> ("unknown"/"quiet"/"moderate"/"busy", os códigos da
/// API); <see cref="ParkingLot.LiveStatusUpdatedAt"/> diz quando o dono
/// informou pela última vez.
/// </summary>
public enum LiveStatus
{
    Unknown = 0,
    Quiet = 1,
    Moderate = 2,
    Busy = 3,
}
