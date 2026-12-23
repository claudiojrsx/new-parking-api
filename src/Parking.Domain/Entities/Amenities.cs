namespace Parking.Domain.Entities;

/// <summary>
/// Comodidades de um estacionamento (lista fechada). Enum de flags gravado
/// como int na tabela ParkingLots: simples de filtrar (bitwise AND) e sem
/// tabela de junção para uma lista pequena e estável. Os códigos da API
/// ("covered", "pix"...) são mapeados na Application — o Domain não conhece
/// o formato do JSON.
/// </summary>
[Flags]
public enum Amenities
{
    None = 0,
    Covered = 1 << 0,
    Cameras = 1 << 1,
    Valet = 1 << 2,
    Motorcycles = 1 << 3,
    EvCharging = 1 << 4,
    Accessible = 1 << 5,
    Pix = 1 << 6,
    CreditCard = 1 << 7,
}
