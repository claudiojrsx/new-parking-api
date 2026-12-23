using Parking.Domain.Exceptions;

namespace Parking.Domain.Entities;

/// <summary>Estacionamento pertencente a um <see cref="User"/>.</summary>
public class ParkingLot
{
    private ParkingLot() { } // EF Core

    private ParkingLot(Guid ownerId, string name, string address, string? neighborhood,
        double latitude, double longitude, string? phone, string? whatsApp,
        string? openingHours)
    {
        Id = Guid.NewGuid();
        OwnerId = ownerId;
        Name = name;
        Address = address;
        Neighborhood = neighborhood;
        Latitude = latitude;
        Longitude = longitude;
        Phone = phone;
        WhatsApp = whatsApp;
        OpeningHours = openingHours;
        IsActive = true;
        CreatedAt = DateTime.UtcNow;
        UpdatedAt = CreatedAt;
    }

    public Guid Id { get; private set; }
    public Guid OwnerId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Address { get; private set; } = string.Empty;
    public string? Neighborhood { get; private set; }
    public double Latitude { get; private set; }
    public double Longitude { get; private set; }
    public string? Phone { get; private set; }
    public string? WhatsApp { get; private set; }
    public string? OpeningHours { get; private set; }
    public string? PhotoUrl { get; private set; }
    /// <summary>Comodidades oferecidas (flags); None = nenhuma informada.</summary>
    public Amenities Amenities { get; private set; }
    public bool IsActive { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    public User? Owner { get; private set; }
    public PriceTable? PriceTable { get; private set; }
    public Availability? Availability { get; private set; }

    /// <summary>
    /// Horário estruturado da semana (0 ou 7 registros, um por dia).
    /// Sem registros = horário não informado. O campo texto livre
    /// <see cref="OpeningHours"/> é legado e não alimenta o "aberto agora".
    /// </summary>
    public ICollection<OpeningHour> WeeklyHours { get; private set; } = new List<OpeningHour>();

    public static ParkingLot Create(Guid ownerId, string name, string address, string? neighborhood,
        double latitude, double longitude, string? phone, string? whatsApp,
        string? openingHours)
    {
        Validate(name, address, latitude, longitude);
        return new ParkingLot(ownerId, name.Trim(), address.Trim(), TrimOrNull(neighborhood),
            latitude, longitude, TrimOrNull(phone), TrimOrNull(whatsApp),
            TrimOrNull(openingHours));
    }

    public void Update(string name, string address, string? neighborhood,
        double latitude, double longitude, string? phone, string? whatsApp,
        string? openingHours)
    {
        Validate(name, address, latitude, longitude);
        Name = name.Trim();
        Address = address.Trim();
        Neighborhood = TrimOrNull(neighborhood);
        Latitude = latitude;
        Longitude = longitude;
        Phone = TrimOrNull(phone);
        WhatsApp = TrimOrNull(whatsApp);
        OpeningHours = TrimOrNull(openingHours);
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>Define a foto de capa (caminho relativo /uploads/... gerado pelo upload).</summary>
    public void SetPhoto(string photoUrl)
    {
        PhotoUrl = photoUrl;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>Substitui o conjunto de comodidades (None limpa todas).</summary>
    public void SetAmenities(Amenities amenities)
    {
        Amenities = amenities;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>Remove a foto de capa.</summary>
    public void ClearPhoto()
    {
        PhotoUrl = null;
        UpdatedAt = DateTime.UtcNow;
    }

    public void AttachPriceTable(PriceTable priceTable)
    {
        if (priceTable.ParkingLotId != Id)
            throw new DomainException("Tabela de preços pertence a outro estacionamento.");
        PriceTable = priceTable;
    }

    public void AttachAvailability(Availability availability)
    {
        if (availability.ParkingLotId != Id)
            throw new DomainException("Disponibilidade pertence a outro estacionamento.");
        Availability = availability;
    }

    /// <summary>
    /// Substitui o horário da semana inteiro. Lista vazia = horário não
    /// informado. Lista preenchida precisa ter os 7 dias, sem repetir.
    /// </summary>
    public void SetWeeklyHours(IReadOnlyCollection<OpeningHour> weeklyHours)
    {
        if (weeklyHours.Count > 0)
        {
            if (weeklyHours.Count != 7 ||
                weeklyHours.Select(h => h.DayOfWeek).Distinct().Count() != 7)
                throw new DomainException(
                    "Horário de funcionamento deve trazer os 7 dias da semana, sem repetir dia.");

            if (weeklyHours.Any(h => h.ParkingLotId != Id))
                throw new DomainException("Horário pertence a outro estacionamento.");
        }

        if (weeklyHours.Count == 0)
        {
            WeeklyHours.Clear();
        }
        else if (WeeklyHours.Count == 0)
        {
            foreach (var hour in weeklyHours)
                WeeklyHours.Add(hour);
        }
        else
        {
            // Atualiza os registros existentes no lugar: apagar e recriar os
            // mesmos dias no mesmo SaveChanges esbarra no índice único
            // (ParkingLotId, DayOfWeek) antes de os deletes serem aplicados.
            foreach (var hour in weeklyHours)
            {
                var existing = WeeklyHours.First(h => h.DayOfWeek == hour.DayOfWeek);
                existing.Update(hour.OpensAt, hour.ClosesAt, hour.IsClosed, hour.Is24Hours);
            }
        }
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>Exclusão lógica: o registro sai das listagens, mas o histórico fica.</summary>
    public void Deactivate()
    {
        IsActive = false;
        UpdatedAt = DateTime.UtcNow;
    }

    private static void Validate(string name, string address, double latitude, double longitude)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("Nome do estacionamento é obrigatório.");
        if (string.IsNullOrWhiteSpace(address))
            throw new DomainException("Endereço é obrigatório.");
        if (latitude is < -90 or > 90)
            throw new DomainException("Latitude deve estar entre -90 e 90.");
        if (longitude is < -180 or > 180)
            throw new DomainException("Longitude deve estar entre -180 e 180.");
    }

    private static string? TrimOrNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
