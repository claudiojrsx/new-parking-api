namespace Parking.Domain.Entities;

/// <summary>
/// Comodidades de um local (lista fechada). Enum de flags gravado como int
/// na tabela ParkingLots: simples de filtrar (bitwise AND) e sem tabela de
/// junção para uma lista pequena e estável. Os códigos da API ("covered",
/// "pix"...) são mapeados na Application — o Domain não conhece o formato
/// do JSON.
///
/// As 8 primeiras flags são as históricas do estacionamento (bits 0–7,
/// intocados para não invalidar dados já gravados); as 8 seguintes (bits
/// 8–15) são as de quiosque/bar, as 6 seguintes (bits 16–21) as de
/// pizzaria/café/estúdio de beleza, as 2 seguintes (bits 22–23) as de
/// sorveteria, as 2 seguintes (bits 24–25) as de padaria, as 2
/// seguintes (bits 26–27) as de perfumaria e as 2 últimas (bits
/// 28–29) as de churrascaria — bits novos só no fim, nunca
/// renumerando os existentes. Quais flags valem para cada
/// <see cref="PlaceType"/> é regra da Application (código incompatível com
/// o tipo retorna 400 nomeando o código).
/// </summary>
[Flags]
public enum Amenities
{
    None = 0,
    // Estacionamento (históricas).
    Covered = 1 << 0,
    Cameras = 1 << 1,
    Valet = 1 << 2,
    Motorcycles = 1 << 3,
    EvCharging = 1 << 4,
    Accessible = 1 << 5,
    Pix = 1 << 6,
    CreditCard = 1 << 7,
    // Quiosque de praia / bar.
    BeachService = 1 << 8,
    Showers = 1 << 9,
    Wifi = 1 << 10,
    LiveMusic = 1 << 11,
    OutdoorArea = 1 << 12,
    PetFriendly = 1 << 13,
    KidsArea = 1 << 14,
    TvSports = 1 << 15,
    // Pizzaria / café / estúdio de beleza.
    /// <summary>Entrega em domicílio (pizzaria).</summary>
    Delivery = 1 << 16,
    /// <summary>Rodízio (pizzaria e churrascaria).</summary>
    AllYouCanEat = 1 << 17,
    /// <summary>Forno a lenha (pizzaria).</summary>
    WoodFiredOven = 1 << 18,
    /// <summary>Espaço para trabalho remoto, com tomada/mesa (café).</summary>
    RemoteWork = 1 << 19,
    /// <summary>Agendamento online (estúdio de beleza).</summary>
    OnlineBooking = 1 << 20,
    /// <summary>Estacionamento no local (estúdio de beleza e churrascaria).</summary>
    OnSiteParking = 1 << 21,
    // Sorveteria.
    /// <summary>Self-service de sorvete por peso (sorveteria).</summary>
    SelfService = 1 << 22,
    /// <summary>Açaí no cardápio (sorveteria).</summary>
    Acai = 1 << 23,
    // Padaria.
    /// <summary>Café da manhã servido no local (padaria).</summary>
    Breakfast = 1 << 24,
    /// <summary>Encomendas (padaria: bolos/pães para festas; perfumaria: produto sob encomenda).</summary>
    CustomOrders = 1 << 25,
    // Perfumaria.
    /// <summary>Amostras/tester para experimentar na loja (perfumaria).</summary>
    Samples = 1 << 26,
    /// <summary>Embalagem para presente (perfumaria).</summary>
    GiftWrap = 1 << 27,
    // Churrascaria.
    /// <summary>Buffet de saladas (churrascaria).</summary>
    SaladBar = 1 << 28,
    /// <summary>Ar-condicionado no salão (churrascaria).</summary>
    AirConditioning = 1 << 29,
}
