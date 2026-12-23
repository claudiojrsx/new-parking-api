using Microsoft.EntityFrameworkCore;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;

namespace Parking.Infrastructure.Data.Seed;

/// <summary>Resumo de uma execução do seed de demonstração.</summary>
public record DemoSeedResult(bool UserCreated, int LotsCreated, int LotsAlreadyExisted,
    int AmenitiesFilled);

/// <summary>
/// Seed de demonstração: usuário dono demo + 12 estacionamentos fictícios
/// espalhados por Santos, para exercitar busca, mapa, fotos e "aberto agora"
/// com volume de verdade.
///
/// Só roda quando chamado explicitamente (<c>--seed</c>, ver Program.cs) e
/// só em Development. É <b>idempotente</b>: o usuário demo é localizado pelo
/// e-mail e cada estacionamento por nome + bairro dentro da conta demo.
/// Rodar de novo não duplica nada e <b>não sobrescreve</b> edições feitas nos
/// exemplos (vagas, fotos, horários) — apenas completa o que estiver faltando.
/// </summary>
public class DemoDataSeeder(ParkingDbContext db, IPasswordHasher passwordHasher)
{
    public const string DemoName = "Estacionamentos de Exemplo";
    public const string DemoEmail = "demo@parking.local";
    public const string DemoPassword = "Parking123!";

    public async Task<DemoSeedResult> SeedAsync(CancellationToken cancellationToken = default)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == DemoEmail, cancellationToken);
        var userCreated = user is null;
        if (user is null)
        {
            user = User.Create(DemoName, DemoEmail, passwordHasher.Hash(DemoPassword));
            db.Users.Add(user);
        }

        // Chave de idempotência dos exemplos: nome + bairro, dentro da conta demo.
        var existingByKey = (await db.ParkingLots
                .Where(p => p.OwnerId == user.Id)
                .ToListAsync(cancellationToken))
            .ToDictionary(p => Key(p.Name, p.Neighborhood));

        var created = 0;
        var alreadyExisted = 0;
        var amenitiesFilled = 0;
        foreach (var spec in DemoLots)
        {
            if (existingByKey.TryGetValue(Key(spec.Name, spec.Neighborhood), out var existing))
            {
                alreadyExisted++;
                // Exemplo criado antes das comodidades existir: preenche as
                // do seed só se estiver sem nenhuma. Se já tiver alguma
                // (edição do dono), não mexe.
                if (existing.Amenities == Amenities.None && spec.Amenities != Amenities.None)
                {
                    existing.SetAmenities(spec.Amenities);
                    amenitiesFilled++;
                }
                continue;
            }

            var lot = ParkingLot.Create(user.Id, spec.Name, spec.Address, spec.Neighborhood,
                spec.Latitude, spec.Longitude, phone: null, whatsApp: null, openingHours: null);
            lot.AttachPriceTable(PriceTable.Create(lot.Id, spec.FirstHour, spec.AdditionalHour,
                spec.DailyRate, spec.MonthlyRate));
            lot.AttachAvailability(Availability.Create(lot.Id, spec.TotalSpots, spec.AvailableSpots));
            lot.SetAmenities(spec.Amenities);
            if (spec.Hours is not null)
                lot.SetWeeklyHours(spec.Hours(lot.Id));

            // Grafo novo inteiro (dono já rastreado ou novo): Add marca tudo
            // como Added, inclusive preços, vagas e horários.
            db.ParkingLots.Add(lot);
            created++;
        }

        await db.SaveChangesAsync(cancellationToken);
        return new DemoSeedResult(userCreated, created, alreadyExisted, amenitiesFilled);
    }

    private static string Key(string name, string? neighborhood) =>
        $"{name.Trim().ToLowerInvariant()}|{neighborhood?.Trim().ToLowerInvariant()}";

    // ----- Horários de exemplo -----

    private static OpeningHour Day(Guid lotId, DayOfWeek day, string opens, string closes) =>
        OpeningHour.Create(lotId, day, TimeOnly.Parse(opens), TimeOnly.Parse(closes),
            isClosed: false, is24Hours: false);

    private static OpeningHour Closed(Guid lotId, DayOfWeek day) =>
        OpeningHour.Create(lotId, day, null, null, isClosed: true, is24Hours: false);

    private static OpeningHour AllDay(Guid lotId, DayOfWeek day) =>
        OpeningHour.Create(lotId, day, null, null, isClosed: false, is24Hours: true);

    /// <summary>Segunda a sexta num horário, sábado em outro (ou fechado), domingo fechado ou em horário próprio.</summary>
    private static Func<Guid, List<OpeningHour>> Commercial(
        string weekdayOpens, string weekdayCloses,
        (string Opens, string Closes)? saturday,
        (string Opens, string Closes)? sunday = null) =>
        lotId =>
        [
            sunday is { } sun ? Day(lotId, DayOfWeek.Sunday, sun.Opens, sun.Closes) : Closed(lotId, DayOfWeek.Sunday),
            Day(lotId, DayOfWeek.Monday, weekdayOpens, weekdayCloses),
            Day(lotId, DayOfWeek.Tuesday, weekdayOpens, weekdayCloses),
            Day(lotId, DayOfWeek.Wednesday, weekdayOpens, weekdayCloses),
            Day(lotId, DayOfWeek.Thursday, weekdayOpens, weekdayCloses),
            Day(lotId, DayOfWeek.Friday, weekdayOpens, weekdayCloses),
            saturday is { } sat ? Day(lotId, DayOfWeek.Saturday, sat.Opens, sat.Closes) : Closed(lotId, DayOfWeek.Saturday),
        ];

    /// <summary>Mesmo horário todos os dias (inclusive virada de madrugada, ex.: 16:00–02:00).</summary>
    private static Func<Guid, List<OpeningHour>> EveryDay(string opens, string closes) =>
        lotId => Enum.GetValues<DayOfWeek>().Select(day => Day(lotId, day, opens, closes)).ToList();

    private static Func<Guid, List<OpeningHour>> Open24Hours() =>
        lotId => Enum.GetValues<DayOfWeek>().Select(day => AllDay(lotId, day)).ToList();

    // ----- Os 12 exemplos (nomes, números e vagas fictícios) -----

    private record DemoLot(
        string Name, string Address, string Neighborhood,
        double Latitude, double Longitude,
        decimal FirstHour, decimal AdditionalHour, decimal? DailyRate, decimal? MonthlyRate,
        int TotalSpots, int AvailableSpots,
        Func<Guid, List<OpeningHour>>? Hours,
        Amenities Amenities);

    private static readonly DemoLot[] DemoLots =
    [
        new("Estacionamento Maré Alta", "Av. Ana Costa, 412 - Gonzaga, Santos/SP", "Gonzaga",
            -23.9678, -46.3312, 16m, 8m, 65m, 380m, 42, 18,
            Commercial("07:00", "22:00", ("08:00", "20:00"), ("08:00", "14:00")),
            Amenities.Covered | Amenities.Cameras | Amenities.Accessible | Amenities.Pix | Amenities.CreditCard),
        new("Estacionamento Praia Center Exemplo", "Av. Marechal Floriano Peixoto, 188 - Gonzaga, Santos/SP", "Gonzaga",
            -23.9665, -46.3348, 18m, 9m, 75m, null, 60, 0,
            Open24Hours(),
            Amenities.Covered | Amenities.Cameras | Amenities.Valet | Amenities.EvCharging | Amenities.Pix | Amenities.CreditCard),
        new("Estacionamento Boqueirão Sul", "Av. Epitácio Pessoa, 640 - Boqueirão, Santos/SP", "Boqueirão",
            -23.9752, -46.3225, 14m, 7m, 55m, 320m, 35, 3,
            Commercial("07:00", "23:00", ("07:00", "23:00")),
            Amenities.Cameras | Amenities.Motorcycles | Amenities.Pix),
        new("Estacionamento Praça Mauá Exemplo", "Praça Mauá, 25 - Centro, Santos/SP", "Centro",
            -23.9352, -46.3283, 12m, 6m, 45m, 280m, 80, 37,
            Commercial("06:30", "20:00", ("07:00", "14:00")),
            Amenities.Covered | Amenities.Cameras | Amenities.Pix | Amenities.CreditCard),
        new("Estacionamento Quinze Exemplo", "Rua XV de Novembro, 310 - Centro, Santos/SP", "Centro",
            -23.9364, -46.3301, 10m, 5m, null, 240m, 25, 0,
            Commercial("07:00", "19:00", null),
            Amenities.Pix),
        new("Estacionamento Vila Mathias 24h", "Av. Senador Feijó, 520 - Vila Mathias, Santos/SP", "Vila Mathias",
            -23.9528, -46.3331, 13m, 6m, 50m, 300m, 50, 22,
            Open24Hours(),
            Amenities.Covered | Amenities.Cameras | Amenities.Motorcycles | Amenities.EvCharging | Amenities.Pix | Amenities.CreditCard),
        new("Estacionamento Encruzilhada Exemplo", "Av. Conselheiro Nébias, 705 - Encruzilhada, Santos/SP", "Encruzilhada",
            -23.9458, -46.3204, 11m, 5m, 42m, null, 30, 11,
            Commercial("07:30", "21:30", ("07:30", "21:30"), ("08:00", "13:00")),
            Amenities.Cameras | Amenities.Pix | Amenities.CreditCard),
        new("Estacionamento Ponta da Praia Exemplo", "Av. Rei Alberto I, 290 - Ponta da Praia, Santos/SP", "Ponta da Praia",
            -23.9861, -46.2982, 15m, 7m, 60m, 350m, 45, 29,
            EveryDay("06:00", "23:00"),
            Amenities.Covered | Amenities.Valet | Amenities.Accessible | Amenities.Pix | Amenities.CreditCard),
        new("Estacionamento Noite Aparecida", "Av. Pedro Lessa, 1.150 - Aparecida, Santos/SP", "Aparecida",
            -23.9784, -46.3113, 17m, 8m, null, null, 28, 9,
            EveryDay("16:00", "02:00"),
            Amenities.Cameras | Amenities.Valet | Amenities.Pix),
        new("Estacionamento Embaré Exemplo", "Av. Epitácio Pessoa, 210 - Embaré, Santos/SP", "Embaré",
            -23.9736, -46.3178, 14m, 7m, 52m, 310m, 20, 14,
            Hours: null,
            Amenities.Motorcycles | Amenities.Pix),
        new("Estacionamento José Menino Exemplo", "Av. Presidente Wilson, 1.420 - José Menino, Santos/SP", "José Menino",
            -23.9632, -46.3524, 12m, 6m, 48m, 270m, 38, 2,
            Commercial("07:00", "21:00", ("08:00", "18:00")),
            Amenities.Covered | Amenities.Pix),
        new("Estacionamento Campo Grande Exemplo", "Av. Bernardino de Campos, 480 - Campo Grande, Santos/SP", "Campo Grande",
            -23.9571, -46.3402, 11m, 5m, 44m, null, 55, 41,
            Commercial("07:00", "22:00", ("07:00", "22:00"), ("08:00", "14:00")),
            Amenities.Covered | Amenities.Cameras | Amenities.Motorcycles | Amenities.Accessible | Amenities.Pix | Amenities.CreditCard),
    ];
}
