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
/// 8–15) são as de quiosque/bar. Quais flags valem para cada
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
}
