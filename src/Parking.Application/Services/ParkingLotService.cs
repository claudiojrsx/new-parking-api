using System.Globalization;
using System.Text;
using Parking.Application.Common;
using Parking.Application.Dtos;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;

namespace Parking.Application.Services;

public class ParkingLotService(IParkingLotRepository parkingLots, IPhotoStorage photoStorage,
    TimeProvider timeProvider)
{
    /// <summary>Fuso do "aberto agora": o horário é o de Santos, não o da máquina que hospeda a API.</summary>
    private static readonly TimeZoneInfo SaoPauloTimeZone =
        TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    /// <summary>Agora no fuso de America/Sao_Paulo, a partir do relógio injetado.</summary>
    private DateTime NowInSaoPaulo() =>
        TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), SaoPauloTimeZone).DateTime;

    public async Task<ParkingLotResponse> CreateAsync(Guid ownerId, UpsertParkingLotRequest request,
        CancellationToken cancellationToken = default)
    {
        var parkingLot = ParkingLot.Create(ownerId, request.Name, request.Address, request.Neighborhood,
            request.Latitude, request.Longitude, request.Phone, request.WhatsApp,
            request.OpeningHours);

        var priceTable = PriceTable.Create(parkingLot.Id, request.PriceTable.FirstHour,
            request.PriceTable.AdditionalHour, request.PriceTable.DailyRate, request.PriceTable.MonthlyRate);

        var availability = Availability.Create(parkingLot.Id, request.TotalSpots,
            request.AvailableSpots ?? request.TotalSpots);

        // EF Core grava os registros a partir das navegações.
        parkingLot.AttachPriceTable(priceTable);
        parkingLot.AttachAvailability(availability);
        ApplyWeeklyHours(parkingLot, request.WeeklyHours);
        if (request.Amenities is not null)
            parkingLot.SetAmenities(ParseAmenities(request.Amenities));

        await parkingLots.AddAsync(parkingLot, cancellationToken);
        await parkingLots.SaveChangesAsync(cancellationToken);

        return ToResponse(parkingLot);
    }

    public async Task<IReadOnlyList<ParkingLotResponse>> ListMineAsync(Guid ownerId,
        CancellationToken cancellationToken = default)
    {
        var lots = await parkingLots.ListByOwnerAsync(ownerId, cancellationToken);
        return lots.Select(ToResponse).ToList();
    }

    public async Task<ParkingLotResponse> GetMineAsync(Guid ownerId, Guid id,
        CancellationToken cancellationToken = default) =>
        ToResponse(await GetOwnedOrThrowAsync(ownerId, id, cancellationToken));

    public async Task<ParkingLotResponse> UpdateAsync(Guid ownerId, Guid id, UpsertParkingLotRequest request,
        CancellationToken cancellationToken = default)
    {
        var parkingLot = await GetOwnedOrThrowAsync(ownerId, id, cancellationToken);

        parkingLot.Update(request.Name, request.Address, request.Neighborhood,
            request.Latitude, request.Longitude, request.Phone, request.WhatsApp,
            // Texto livre legado: omitir/null na edição preserva o atual
            // (o front novo não edita mais esse campo).
            request.OpeningHours ?? parkingLot.OpeningHours);

        ApplyWeeklyHours(parkingLot, request.WeeklyHours);

        // Comodidades: omitir/null preserva o conjunto atual; lista
        // (mesmo vazia) substitui — vazia limpa todas.
        if (request.Amenities is not null)
            parkingLot.SetAmenities(ParseAmenities(request.Amenities));

        parkingLot.PriceTable!.Update(request.PriceTable.FirstHour, request.PriceTable.AdditionalHour,
            request.PriceTable.DailyRate, request.PriceTable.MonthlyRate);

        parkingLot.Availability!.UpdateTotalSpots(request.TotalSpots);
        if (request.AvailableSpots is { } availableSpots)
            parkingLot.Availability.UpdateAvailableSpots(availableSpots);

        await parkingLots.SaveChangesAsync(cancellationToken);
        return ToResponse(parkingLot);
    }

    /// <summary>Exclusão lógica (IsActive = false).</summary>
    public async Task DeleteAsync(Guid ownerId, Guid id, CancellationToken cancellationToken = default)
    {
        var parkingLot = await GetOwnedOrThrowAsync(ownerId, id, cancellationToken);
        parkingLot.Deactivate();
        await parkingLots.SaveChangesAsync(cancellationToken);
    }

    public async Task<AvailabilityResponse> UpdateAvailabilityAsync(Guid ownerId, Guid id,
        UpdateAvailabilityRequest request, CancellationToken cancellationToken = default)
    {
        var parkingLot = await GetOwnedOrThrowAsync(ownerId, id, cancellationToken);
        parkingLot.Availability!.UpdateAvailableSpots(request.AvailableSpots);
        await parkingLots.SaveChangesAsync(cancellationToken);

        var availability = parkingLot.Availability;
        return new AvailabilityResponse(availability.TotalSpots, availability.AvailableSpots, availability.UpdatedAt);
    }


    // ----- Foto de capa (upload do dono) -----

    /// <summary>Tamanho máximo da foto de capa: 5 MB.</summary>
    public const long MaxPhotoBytes = 5 * 1024 * 1024;

    /// <summary>
    /// Envia (ou substitui) a foto de capa. Aceita só JPEG, PNG ou WebP de
    /// até 5 MB — conferidos por extensão, content-type e assinatura do
    /// arquivo (magic bytes), para um .txt renomeado não passar. Ao
    /// substituir, o arquivo antigo é apagado do disco.
    /// </summary>
    public async Task<ParkingLotResponse> UploadPhotoAsync(Guid ownerId, Guid id,
        Stream content, string? fileName, string? contentType, long length,
        CancellationToken cancellationToken = default)
    {
        var parkingLot = await GetOwnedOrThrowAsync(ownerId, id, cancellationToken);

        if (length <= 0)
            throw new ValidationException("Selecione uma foto para enviar.");
        if (length > MaxPhotoBytes)
            throw new ValidationException("A foto deve ter no máximo 5 MB.");

        // Lê a assinatura sem perder o começo do arquivo para a gravação.
        var header = new byte[12];
        var headerLength = await ReadUpToAsync(content, header, cancellationToken);
        var detected = DetectImage(header.AsSpan(0, headerLength));
        var extension = Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant();

        if (detected is null
            || !detected.Value.Extensions.Contains(extension)
            || !string.Equals(contentType, detected.Value.ContentType, StringComparison.OrdinalIgnoreCase))
        {
            throw new ValidationException("Formato de foto não aceito. Envie uma imagem JPEG, PNG ou WebP.");
        }

        using var buffered = new MemoryStream();
        await buffered.WriteAsync(header.AsMemory(0, headerLength), cancellationToken);
        await content.CopyToAsync(buffered, cancellationToken);
        buffered.Position = 0;

        var previousPhotoUrl = parkingLot.PhotoUrl;
        var photoUrl = await photoStorage.SaveAsync(parkingLot.Id, buffered,
            detected.Value.CanonicalExtension, cancellationToken);

        parkingLot.SetPhoto(photoUrl);
        await parkingLots.SaveChangesAsync(cancellationToken);

        // Só depois de gravar a nova: apaga o arquivo antigo (se era upload nosso).
        if (!string.Equals(previousPhotoUrl, photoUrl, StringComparison.Ordinal))
            photoStorage.Delete(previousPhotoUrl);

        return ToResponse(parkingLot);
    }

    /// <summary>Remove a foto de capa (limpa o PhotoUrl e apaga o arquivo).</summary>
    public async Task<ParkingLotResponse> RemovePhotoAsync(Guid ownerId, Guid id,
        CancellationToken cancellationToken = default)
    {
        var parkingLot = await GetOwnedOrThrowAsync(ownerId, id, cancellationToken);

        var previousPhotoUrl = parkingLot.PhotoUrl;
        parkingLot.ClearPhoto();
        await parkingLots.SaveChangesAsync(cancellationToken);
        photoStorage.Delete(previousPhotoUrl);

        return ToResponse(parkingLot);
    }

    private readonly record struct DetectedImage(
        string CanonicalExtension, string ContentType, string[] Extensions);

    /// <summary>Reconhece JPEG/PNG/WebP pela assinatura (magic bytes) do arquivo.</summary>
    private static DetectedImage? DetectImage(ReadOnlySpan<byte> header)
    {
        // JPEG: FF D8 FF
        if (header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
            return new DetectedImage(".jpg", "image/jpeg", [".jpg", ".jpeg"]);

        // PNG: 89 50 4E 47 0D 0A 1A 0A
        if (header.Length >= 8
            && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47
            && header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A)
            return new DetectedImage(".png", "image/png", [".png"]);

        // WebP: "RIFF" + 4 bytes de tamanho + "WEBP"
        if (header.Length >= 12
            && header[0] == (byte)'R' && header[1] == (byte)'I'
            && header[2] == (byte)'F' && header[3] == (byte)'F'
            && header[8] == (byte)'W' && header[9] == (byte)'E'
            && header[10] == (byte)'B' && header[11] == (byte)'P')
            return new DetectedImage(".webp", "image/webp", [".webp"]);

        return null;
    }

    private static async Task<int> ReadUpToAsync(Stream stream, byte[] buffer,
        CancellationToken cancellationToken)
    {
        var total = 0;
        while (total < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(total), cancellationToken);
            if (read == 0) break;
            total += read;
        }
        return total;
    }

    // ----- Busca pública (motorista, sem login) -----

    /// <summary>
    /// Busca pública de estacionamentos ativos. Texto e bairro casam sem
    /// diferenciar maiúsculas nem acentos. Com latitude+longitude, calcula a
    /// distância (haversine), ordena da menor para a maior e aplica o raio;
    /// sem coordenadas, ordena por nome e distanceKm vem null.
    /// </summary>
    public async Task<IReadOnlyList<PublicParkingLotResponse>> SearchPublicAsync(
        string? search, string? neighborhood, double? latitude, double? longitude,
        double? radiusKm, bool onlyAvailable, bool onlyOpenNow = false,
        string? amenities = null, string? sort = null,
        CancellationToken cancellationToken = default)
    {
        var requiredAmenities = ParseAmenitiesFilter(amenities);
        var sortMode = ParseSort(sort);
        ValidateReferencePoint(latitude, longitude);
        if (radiusKm is { } radius)
        {
            if (latitude is null || longitude is null)
                throw new ValidationException("Informe latitude e longitude para filtrar por raio (radiusKm).");
            if (!double.IsFinite(radius) || radius <= 0 || radius > 100)
                throw new ValidationException("radiusKm deve ser maior que 0 e no máximo 100.");
        }

        var lots = await parkingLots.ListActiveAsync(onlyAvailable, cancellationToken);

        if (requiredAmenities != Amenities.None)
            lots = lots.Where(lot =>
                (lot.Amenities & requiredAmenities) == requiredAmenities).ToList();

        if (onlyOpenNow)
        {
            // Sem horário cadastrado não entra: não dá para afirmar que está aberto.
            var now = NowInSaoPaulo();
            lots = lots.Where(lot =>
                OpeningHoursCalculator.Evaluate(lot.WeeklyHours.ToList(), now).IsOpenNow == true)
                .ToList();
        }

        var term = Normalize(search);
        if (term.Length > 0)
            lots = lots.Where(lot =>
                Normalize(lot.Name).Contains(term) ||
                Normalize(lot.Address).Contains(term) ||
                Normalize(lot.Neighborhood).Contains(term)).ToList();

        var neighborhoodTerm = Normalize(neighborhood);
        if (neighborhoodTerm.Length > 0)
            lots = lots.Where(lot => Normalize(lot.Neighborhood).Contains(neighborhoodTerm)).ToList();

        var results = lots.Select(lot => new
        {
            Lot = lot,
            DistanceKm = latitude is { } lat && longitude is { } lng
                ? HaversineKm(lat, lng, lot.Latitude, lot.Longitude)
                : (double?)null
        });

        if (radiusKm is { } maxRadius)
            results = results.Where(r => r.DistanceKm is { } d && d <= maxRadius);

        // Sem sort: padrão de sempre (distância com coordenadas, nome sem).
        // Com sort: preço é a primeira hora; empates caem para distância/nome.
        var ordered = sortMode switch
        {
            SortMode.PriceAsc => results
                .OrderBy(r => r.Lot.PriceTable!.FirstHour)
                .ThenBy(r => r.DistanceKm ?? double.MaxValue)
                .ThenBy(r => r.Lot.Name, StringComparer.CurrentCultureIgnoreCase),
            SortMode.PriceDesc => results
                .OrderByDescending(r => r.Lot.PriceTable!.FirstHour)
                .ThenBy(r => r.DistanceKm ?? double.MaxValue)
                .ThenBy(r => r.Lot.Name, StringComparer.CurrentCultureIgnoreCase),
            SortMode.Name => results
                .OrderBy(r => r.Lot.Name, StringComparer.CurrentCultureIgnoreCase),
            SortMode.Distance => results
                .OrderBy(r => r.DistanceKm ?? double.MaxValue)
                .ThenBy(r => r.Lot.Name, StringComparer.CurrentCultureIgnoreCase),
            _ => latitude is not null
                ? results.OrderBy(r => r.DistanceKm)
                    .ThenBy(r => r.Lot.Name, StringComparer.CurrentCultureIgnoreCase)
                : results.OrderBy(r => r.Lot.Name, StringComparer.CurrentCultureIgnoreCase),
        };

        return ordered.Select(r => ToPublicResponse(r.Lot, r.DistanceKm)).ToList();
    }

    /// <summary>Detalhe público de um estacionamento ativo; 404 se não existir ou estiver inativo.</summary>
    public async Task<PublicParkingLotResponse> GetPublicAsync(Guid id,
        double? latitude, double? longitude, CancellationToken cancellationToken = default)
    {
        ValidateReferencePoint(latitude, longitude);

        var lot = await parkingLots.GetActiveByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException("Estacionamento não encontrado.");

        var distanceKm = latitude is { } lat && longitude is { } lng
            ? HaversineKm(lat, lng, lot.Latitude, lot.Longitude)
            : (double?)null;

        return ToPublicResponse(lot, distanceKm);
    }

    private static void ValidateReferencePoint(double? latitude, double? longitude)
    {
        if (latitude.HasValue != longitude.HasValue)
            throw new ValidationException("Informe latitude e longitude juntas, ou nenhuma das duas.");
        if (latitude is { } lat && (!double.IsFinite(lat) || lat is < -90 or > 90))
            throw new ValidationException("latitude deve estar entre -90 e 90.");
        if (longitude is { } lng && (!double.IsFinite(lng) || lng is < -180 or > 180))
            throw new ValidationException("longitude deve estar entre -180 e 180.");
    }

    /// <summary>Distância em km entre dois pontos (fórmula de haversine).</summary>
    private static double HaversineKm(double lat1, double lng1, double lat2, double lng2)
    {
        const double earthRadiusKm = 6371.0;
        var dLat = DegreesToRadians(lat2 - lat1);
        var dLng = DegreesToRadians(lng2 - lng1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(DegreesToRadians(lat1)) * Math.Cos(DegreesToRadians(lat2)) *
                Math.Sin(dLng / 2) * Math.Sin(dLng / 2);
        return earthRadiusKm * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }

    private static double DegreesToRadians(double degrees) => degrees * Math.PI / 180.0;

    /// <summary>Minúsculas sem acentos, para a busca casar "sao" com "São", "gonzaga" com "Gonzaga" etc.</summary>
    private static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;

        var decomposed = value.Trim().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                builder.Append(c);
        }
        return builder.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();
    }

    private PublicParkingLotResponse ToPublicResponse(ParkingLot lot, double? distanceKm)
    {
        var status = OpeningHoursCalculator.Evaluate(lot.WeeklyHours.ToList(), NowInSaoPaulo());
        return new PublicParkingLotResponse(
            lot.Id, lot.Name, lot.Address, lot.Neighborhood,
            lot.Latitude, lot.Longitude, lot.Phone, lot.WhatsApp, lot.OpeningHours, lot.PhotoUrl,
            AmenityCodes(lot.Amenities),
            new PriceTableResponse(lot.PriceTable!.FirstHour, lot.PriceTable.AdditionalHour,
                lot.PriceTable.DailyRate, lot.PriceTable.MonthlyRate),
            new AvailabilityResponse(lot.Availability!.TotalSpots, lot.Availability.AvailableSpots,
                lot.Availability.UpdatedAt),
            ToWeeklyHoursResponse(lot),
            status.IsOpenNow, status.Label, status.TodayLabel,
            distanceKm is { } d ? Math.Round(d, 3) : null);
    }

    private async Task<ParkingLot> GetOwnedOrThrowAsync(Guid ownerId, Guid id, CancellationToken cancellationToken)
    {
        var parkingLot = await parkingLots.GetByIdAsync(id, cancellationToken);

        // 404 também quando é de outro dono: não confirma a existência do registro.
        if (parkingLot is null || !parkingLot.IsActive || parkingLot.OwnerId != ownerId)
            throw new NotFoundException("Estacionamento não encontrado.");

        return parkingLot;
    }

    private ParkingLotResponse ToResponse(ParkingLot lot)
    {
        var status = OpeningHoursCalculator.Evaluate(lot.WeeklyHours.ToList(), NowInSaoPaulo());
        return new ParkingLotResponse(
            lot.Id, lot.OwnerId, lot.Name, lot.Address, lot.Neighborhood,
            lot.Latitude, lot.Longitude, lot.Phone, lot.WhatsApp, lot.OpeningHours, lot.PhotoUrl,
            AmenityCodes(lot.Amenities),
            lot.IsActive,
            new PriceTableResponse(lot.PriceTable!.FirstHour, lot.PriceTable.AdditionalHour,
                lot.PriceTable.DailyRate, lot.PriceTable.MonthlyRate),
            new AvailabilityResponse(lot.Availability!.TotalSpots, lot.Availability.AvailableSpots,
                lot.Availability.UpdatedAt),
            ToWeeklyHoursResponse(lot),
            status.IsOpenNow, status.Label, status.TodayLabel,
            lot.CreatedAt, lot.UpdatedAt);
    }

    /// <summary>Horários ordenados de segunda a domingo, como a tela mostra.</summary>
    private static IReadOnlyList<OpeningHourResponse> ToWeeklyHoursResponse(ParkingLot lot) =>
        lot.WeeklyHours
            .OrderBy(h => ((int)h.DayOfWeek + 6) % 7)
            .Select(h => new OpeningHourResponse(
                (int)h.DayOfWeek,
                h.OpensAt is { } opens ? OpeningHoursCalculator.Format(opens) : null,
                h.ClosesAt is { } closes ? OpeningHoursCalculator.Format(closes) : null,
                h.IsClosed, h.Is24Hours))
            .ToList();

    /// <summary>
    /// Aplica o horário estruturado do payload: null não mexe, lista vazia
    /// remove, lista com os 7 dias substitui a semana. Horários inválidos
    /// viram 400 { "error": "..." } em português (DomainException).
    /// </summary>
    private void ApplyWeeklyHours(ParkingLot parkingLot,
        List<OpeningHourRequest>? weeklyHours)
    {
        if (weeklyHours is null)
            return;

        var entries = weeklyHours.Select(request => OpeningHour.Create(
            parkingLot.Id,
            (DayOfWeek)request.DayOfWeek,
            ParseTime(request.OpensAt, request.DayOfWeek, "abertura"),
            ParseTime(request.ClosesAt, request.DayOfWeek, "fechamento"),
            request.IsClosed,
            request.Is24Hours)).ToList();

        // Coleção vazia = os registros são novos: sem o AddRange explícito,
        // o EF Core os descobre pela navegação com a chave já preenchida,
        // marca como Modified e gera UPDATE em vez de INSERT
        // (DbUpdateConcurrencyException na primeira gravação de horários).
        var wasEmpty = parkingLot.WeeklyHours.Count == 0;
        parkingLot.SetWeeklyHours(entries);
        if (wasEmpty && entries.Count > 0)
            parkingLots.AddOpeningHours(entries);
    }

    private static TimeOnly? ParseTime(string? value, int dayOfWeek, string label)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        if (!TimeOnly.TryParseExact(value.Trim(), "HH:mm", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var time))
            throw new ValidationException(
                $"Horário de {OpeningHour.DayName((DayOfWeek)dayOfWeek)}: " +
                $"horário de {label} inválido (use o formato HH:mm, ex.: 08:00).");

        return time;
    }

    // ----- Comodidades (códigos da API <-> flags do domínio) -----

    /// <summary>Códigos aceitos, na ordem em que as respostas os devolvem.</summary>
    private static readonly (string Code, Amenities Flag)[] AmenityCatalog =
    [
        ("covered", Amenities.Covered),
        ("cameras", Amenities.Cameras),
        ("valet", Amenities.Valet),
        ("motorcycles", Amenities.Motorcycles),
        ("evCharging", Amenities.EvCharging),
        ("accessible", Amenities.Accessible),
        ("pix", Amenities.Pix),
        ("creditCard", Amenities.CreditCard),
    ];

    private static string ValidAmenityCodes() =>
        string.Join(", ", AmenityCatalog.Select(a => a.Code));

    /// <summary>Converte os códigos do payload em flags; desconhecido é 400 em português.</summary>
    private static Amenities ParseAmenities(IEnumerable<string> codes)
    {
        var result = Amenities.None;
        foreach (var raw in codes)
        {
            var code = raw?.Trim() ?? string.Empty;
            var match = AmenityCatalog.FirstOrDefault(a =>
                string.Equals(a.Code, code, StringComparison.OrdinalIgnoreCase));
            if (match.Code is null)
                throw new ValidationException(
                    $"Comodidade desconhecida: \"{code}\". Códigos válidos: {ValidAmenityCodes()}.");
            result |= match.Flag;
        }
        return result;
    }

    /// <summary>Filtro da busca: "covered,pix" exige as duas (lógica E).</summary>
    private static Amenities ParseAmenitiesFilter(string? amenities)
    {
        if (string.IsNullOrWhiteSpace(amenities))
            return Amenities.None;
        return ParseAmenities(amenities.Split(',',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    /// <summary>Flags de volta para códigos, na ordem do catálogo.</summary>
    private static IReadOnlyList<string> AmenityCodes(Amenities amenities) =>
        AmenityCatalog.Where(a => amenities.HasFlag(a.Flag)).Select(a => a.Code).ToList();

    // ----- Ordenação da busca pública -----

    private enum SortMode { Default, Distance, PriceAsc, PriceDesc, Name }

    private static SortMode ParseSort(string? sort)
    {
        if (string.IsNullOrWhiteSpace(sort))
            return SortMode.Default;
        return sort.Trim() switch
        {
            "distance" => SortMode.Distance,
            "priceAsc" => SortMode.PriceAsc,
            "priceDesc" => SortMode.PriceDesc,
            "name" => SortMode.Name,
            _ => throw new ValidationException(
                $"Ordenação desconhecida: \"{sort.Trim()}\". " +
                "Valores válidos: distance, priceAsc, priceDesc, name."),
        };
    }
}
