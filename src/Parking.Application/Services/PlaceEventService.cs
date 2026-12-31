using System.Globalization;
using Parking.Application.Common;
using Parking.Application.Dtos;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;

namespace Parking.Application.Services;

/// <summary>
/// Agenda de eventos e happy hour do local (estacionamento, quiosque ou
/// bar — qualquer tipo, até <see cref="MaxEventsPerLot"/> por local
/// contando ativos e pausados): o dono cadastra eventos únicos (uma
/// data) ou semanais (toda semana no mesmo dia/horário) e o público vê
/// as próximas ocorrências.
///
/// Janela pública: ocorrências com início de hoje até hoje + 13 dias
/// (14 dias a partir de hoje) no fuso America/Sao_Paulo, mais a
/// ocorrência de ontem que virou a madrugada e ainda está rolando (ela
/// entra com a data de ontem, isToday/isOngoing true). Início inclusivo,
/// fim exclusivo — às 02:00 em ponto o evento 22:00–02:00 já acabou.
/// Evento pausado, único vencido e local não aprovado/inativo ficam fora
/// do público (local assim é 404 na agenda pública).
///
/// Decisões de validação (400 em português, antes de gravar):
/// - campo incompatível com a recorrência é NORMALIZADO para null
///   (weekday em evento único e eventDate em semanal são ignorados, não
///   é erro) — o front pode mandar o formulário inteiro sem limpar o
///   campo do outro modo;
/// - evento único com data no passado é ACEITO (não aparece no público):
///   o dono corrige a data depois sem a edição travar;
/// - category/recurrence aceitam qualquer caixa ("HappyHour" vira
///   "happyHour"), como os outros códigos da API.
/// </summary>
public class PlaceEventService(IParkingLotRepository parkingLots,
    IPlaceEventRepository events, NotificationService notificationService,
    PlanGate planGate, IPhotoStorage photoStorage, TimeProvider timeProvider)
{
    /// <summary>Máximo de eventos por local (ativos + pausados).</summary>
    public const int MaxEventsPerLot = 30;

    /// <summary>Dias da janela pública a partir de hoje (hoje + 13).</summary>
    public const int PublicWindowDays = 14;

    private static readonly TimeZoneInfo SaoPauloTimeZone =
        TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    // ----- dono (autenticado) -----

    /// <summary>
    /// Eventos do local do dono: ativos primeiro; dentro de cada grupo,
    /// semanais por weekday/horário e depois únicos por data/horário.
    /// Outro dono: 404.
    /// </summary>
    public async Task<IReadOnlyList<PlaceEventResponse>> ListMineAsync(Guid ownerId,
        Guid parkingLotId, CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedLotAsync(ownerId, parkingLotId, cancellationToken);
        var list = await events.ListByLotAsync(lot.Id, cancellationToken);
        return SortForOwner(list).Select(ToResponse).ToList();
    }

    /// <summary>
    /// Cria o evento (teto de <see cref="MaxEventsPerLot"/> por local).
    /// isActive omitido assume true. Evento que nasce ativo em local
    /// aprovado avisa quem favoritou (dedupe por evento).
    /// </summary>
    public async Task<PlaceEventResponse> CreateAsync(Guid ownerId, Guid parkingLotId,
        UpsertPlaceEventRequest request, CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedLotAsync(ownerId, parkingLotId, cancellationToken);
        var fields = ParseFields(request, isActiveDefault: true);
        // Trava de plano: agenda de eventos é Plus ou acima. Evento
        // já existente continua público (grandfather) e excluir é
        // sempre permitido.
        await planGate.RequireAsync(ownerId, PlanFeature.Events,
            cancellationToken);

        var existing = await events.ListByLotAsync(lot.Id, cancellationToken);
        if (existing.Count >= MaxEventsPerLot)
            throw new ValidationException(
                $"Cada local comporta no máximo {MaxEventsPerLot} eventos na agenda " +
                "(ativos e pausados). Exclua um evento para cadastrar outro.");

        var placeEvent = PlaceEvent.Create(lot.Id, fields.Title, fields.Category,
            fields.Description, fields.Recurrence, fields.EventDate, fields.Weekday,
            fields.StartTime, fields.EndTime, fields.IsActive, NowUtc());
        // Via DbSet, não só pela navegação: evento novo com Id já
        // preenchido adicionado a um lote rastreado viraria Modified
        // (UPDATE em vez de INSERT) — a lição dos horários da semana.
        events.Add(placeEvent);
        await events.SaveChangesAsync(cancellationToken);
        // Central de alertas: evento que nasce ativo em local aprovado
        // avisa quem favoritou (dedupe por evento no NotificationService).
        if (placeEvent.IsActive)
            await notificationService.NotifyPlaceEventActivatedAsync(
                lot, placeEvent, cancellationToken);
        return ToResponse(placeEvent);
    }

    /// <summary>
    /// Edita o evento (substitui os campos; isActive omitido preserva o
    /// estado). Reativar um pausado (false → true) em local aprovado
    /// avisa quem favoritou e ainda não tinha o aviso deste evento;
    /// editar sem reativar não gera aviso. Evento de outro local/dono:
    /// 404.
    /// </summary>
    public async Task<PlaceEventResponse> UpdateAsync(Guid ownerId, Guid parkingLotId,
        Guid eventId, UpsertPlaceEventRequest request,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedLotAsync(ownerId, parkingLotId, cancellationToken);
        var existing = await events.ListByLotAsync(lot.Id, cancellationToken);
        var placeEvent = FindEvent(existing, eventId);
        var fields = ParseFields(request, isActiveDefault: placeEvent.IsActive);
        // Editar (inclusive reativar pausado) também é Plus ou acima.
        await planGate.RequireAsync(ownerId, PlanFeature.Events,
            cancellationToken);
        var wasActive = placeEvent.IsActive;

        placeEvent.Update(fields.Title, fields.Category, fields.Description,
            fields.Recurrence, fields.EventDate, fields.Weekday,
            fields.StartTime, fields.EndTime, fields.IsActive, NowUtc());
        await events.SaveChangesAsync(cancellationToken);
        if (!wasActive && placeEvent.IsActive)
            await notificationService.NotifyPlaceEventActivatedAsync(
                lot, placeEvent, cancellationToken);
        return ToResponse(placeEvent);
    }

    /// <summary>
    /// Exclui o evento da agenda (o banner, se houver, sai do storage
    /// best-effort depois de gravar). Outro dono/local: 404.
    /// </summary>
    public async Task DeleteAsync(Guid ownerId, Guid parkingLotId, Guid eventId,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedLotAsync(ownerId, parkingLotId, cancellationToken);
        var existing = await events.ListByLotAsync(lot.Id, cancellationToken);
        var placeEvent = FindEvent(existing, eventId);
        var imageUrl = placeEvent.ImageUrl;
        events.Remove(placeEvent);
        await events.SaveChangesAsync(cancellationToken);
        await DeleteImageBestEffortAsync(imageUrl, cancellationToken);
    }

    /// <summary>
    /// Envia/troca o banner do evento (POST .../events/{eventId}/image,
    /// multipart campo "file"): JPEG, PNG ou WebP de até 5 MB, mesma
    /// validação real da galeria/avatar (PhotoValidation — arquivo
    /// renomeado não passa; inválido é 400 em português e o banner
    /// atual fica). Banner é parte da agenda: mesma trava de plano
    /// (Plus ou acima) de criar/editar evento; remover é sempre
    /// permitido. Salva em chave própria events/{eventId}/... e só
    /// então apaga o anterior, best-effort. Devolve o evento
    /// atualizado (PlaceEventResponse, com imageUrl). Outro
    /// dono/local/evento: 404.
    /// </summary>
    public async Task<PlaceEventResponse> UploadImageAsync(Guid ownerId,
        Guid parkingLotId, Guid eventId, Stream content, string? fileName,
        string? contentType, long length,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedLotAsync(ownerId, parkingLotId, cancellationToken);
        var existing = await events.ListByLotAsync(lot.Id, cancellationToken);
        var placeEvent = FindEvent(existing, eventId);
        await planGate.RequireAsync(ownerId, PlanFeature.Events,
            cancellationToken);
        var (buffered, extension) = await PhotoValidation.ValidateAsync(
            new PhotoValidation.PhotoUpload(content, fileName, contentType, length),
            cancellationToken);
        await using var _ = buffered;

        var previousImageUrl = placeEvent.ImageUrl;
        var imageUrl = await photoStorage.SaveEventImageAsync(
            placeEvent.Id, buffered, extension, cancellationToken);
        try
        {
            placeEvent.SetImage(imageUrl, NowUtc());
            await events.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await DeleteImageBestEffortAsync(imageUrl, cancellationToken);
            throw;
        }

        if (!string.Equals(previousImageUrl, imageUrl, StringComparison.Ordinal))
            await DeleteImageBestEffortAsync(previousImageUrl, cancellationToken);
        return ToResponse(placeEvent);
    }

    /// <summary>
    /// Remove o banner do evento (DELETE .../events/{eventId}/image):
    /// imageUrl volta a null e o arquivo sai do storage best-effort
    /// depois de gravar. Idempotente e sem trava de plano (remover é
    /// sempre permitido, como excluir evento). Devolve o evento
    /// atualizado.
    /// </summary>
    public async Task<PlaceEventResponse> RemoveImageAsync(Guid ownerId,
        Guid parkingLotId, Guid eventId,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedLotAsync(ownerId, parkingLotId, cancellationToken);
        var existing = await events.ListByLotAsync(lot.Id, cancellationToken);
        var placeEvent = FindEvent(existing, eventId);
        var previousImageUrl = placeEvent.ImageUrl;
        if (previousImageUrl is not null)
        {
            placeEvent.ClearImage(NowUtc());
            await events.SaveChangesAsync(cancellationToken);
            await DeleteImageBestEffortAsync(previousImageUrl, cancellationToken);
        }
        return ToResponse(placeEvent);
    }

    private async Task DeleteImageBestEffortAsync(string? imageUrl,
        CancellationToken cancellationToken)
    {
        try
        {
            await photoStorage.DeleteAsync(imageUrl, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Best-effort: o banner já saiu do banco.
        }
    }

    // ----- público (sem login) -----

    /// <summary>
    /// Agenda pública do local: ocorrências dos eventos ativos na janela
    /// de 14 dias (ver resumo da classe), ordenadas por data/hora de
    /// início. Local inexistente, inativo ou não aprovado: 404.
    /// </summary>
    public async Task<PublicPlaceEventsResponse> ListPublicAsync(Guid parkingLotId,
        CancellationToken cancellationToken = default)
    {
        var lot = await parkingLots.GetActiveByIdAsync(parkingLotId, cancellationToken)
            ?? throw new NotFoundException("Local não encontrado.");
        var active = (await events.ListByLotsAsync(
                [lot.Id], onlyActive: true, cancellationToken))
            .GetValueOrDefault(lot.Id) ?? [];
        return new PublicPlaceEventsResponse(
            Occurrences(active, NowInSaoPaulo()).Select(ToOccurrenceResponse).ToList());
    }

    // ----- ocorrências e resumo dos cards (funções puras, relógio fora) -----

    /// <summary>Uma ocorrência concreta já calculada (data de início local).</summary>
    internal record Occurrence(PlaceEvent Event, DateOnly Date,
        bool IsToday, bool IsOngoing);

    /// <summary>
    /// Ocorrências dos eventos ATIVOS dados na janela pública, a partir
    /// do instante local (America/Sao_Paulo) informado: início de hoje
    /// até hoje + 13, mais a de ontem ainda rolando por virada de
    /// madrugada. Ordenadas por data/hora de início (empate por título).
    /// Quem chama já filtra só ativos; pausado que escapar é ignorado
    /// aqui também, por segurança.
    /// </summary>
    internal static IReadOnlyList<Occurrence> Occurrences(
        IReadOnlyCollection<PlaceEvent> activeEvents, DateTime nowSp)
    {
        var today = DateOnly.FromDateTime(nowSp);
        var lastDate = today.AddDays(PublicWindowDays - 1);
        var result = new List<Occurrence>();

        foreach (var placeEvent in activeEvents)
        {
            if (!placeEvent.IsActive)
                continue;
            foreach (var date in OccurrenceDates(placeEvent, today, lastDate))
            {
                var occurrence = Evaluate(placeEvent, date, nowSp, today);
                if (occurrence is not null)
                    result.Add(occurrence);
            }
        }

        return result
            .OrderBy(o => o.Date)
            .ThenBy(o => o.Event.StartTime)
            .ThenBy(o => o.Event.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Datas de início candidatas do evento na janela: ontem (só entra se
    /// ainda estiver rolando — quem decide é o Evaluate) até hoje + 13.
    /// </summary>
    private static IEnumerable<DateOnly> OccurrenceDates(PlaceEvent placeEvent,
        DateOnly today, DateOnly lastDate)
    {
        if (placeEvent.Recurrence == PlaceEventRecurrence.None)
        {
            if (placeEvent.EventDate is { } date
                && date >= today.AddDays(-1) && date <= lastDate)
                yield return date;
            yield break;
        }

        // Semanal: no máximo 3 datas na janela de 15 dias (ontem..+13).
        for (var date = today.AddDays(-1); date <= lastDate; date = date.AddDays(1))
        {
            if (date.DayOfWeek == placeEvent.Weekday)
                yield return date;
        }
    }

    /// <summary>
    /// Avalia uma data candidata: ocorrência de ontem só entra se virou
    /// a madrugada e ainda está rolando; de hoje em diante entra sempre
    /// (mesmo já encerrada hoje — a agenda do dia mostra o que já foi,
    /// com isOngoing false). isToday = começa hoje ou é a de ontem
    /// ainda rolando.
    /// </summary>
    private static Occurrence? Evaluate(PlaceEvent placeEvent, DateOnly date,
        DateTime nowSp, DateOnly today)
    {
        var start = date.ToDateTime(placeEvent.StartTime);
        var end = date.ToDateTime(placeEvent.EndTime);
        if (placeEvent.CrossesMidnight)
            end = end.AddDays(1);
        var isOngoing = nowSp >= start && nowSp < end;

        if (date < today)
            return isOngoing
                ? new Occurrence(placeEvent, date, IsToday: true, IsOngoing: true)
                : null;
        return new Occurrence(placeEvent, date, IsToday: date == today, isOngoing);
    }

    /// <summary>Resumo da agenda para o DTO público do local (cards/detalhe).</summary>
    internal record EventsSummary(bool HasEvents, int EventCount,
        TodayEventResponse? TodayEvent);

    /// <summary>
    /// hasEvents (ocorrência na janela de 14 dias), eventCount (eventos
    /// ativos cadastrados) e todayEvent (primeiro de hoje por horário; o
    /// de ontem ainda rolando vem primeiro porque a data dele é menor).
    /// </summary>
    internal static EventsSummary Summarize(
        IReadOnlyCollection<PlaceEvent> activeEvents, DateTime nowSp)
    {
        var occurrences = Occurrences(activeEvents, nowSp);
        var today = occurrences.FirstOrDefault(o => o.IsToday);
        return new EventsSummary(
            occurrences.Count > 0,
            activeEvents.Count(e => e.IsActive),
            today is null ? null : new TodayEventResponse(
                today.Event.Id, today.Event.Title, CategoryCode(today.Event.Category),
                Format(today.Event.StartTime), Format(today.Event.EndTime),
                today.Event.CrossesMidnight, today.IsOngoing,
                today.Event.ImageUrl));
    }

    // ----- apoio -----

    /// <summary>
    /// Local do dono (qualquer tipo pode ter agenda). Inexistente, inativo
    /// ou de outro dono: 404 (não confirma a existência).
    /// </summary>
    private async Task<ParkingLot> GetOwnedLotAsync(Guid ownerId, Guid parkingLotId,
        CancellationToken cancellationToken)
    {
        var lot = await parkingLots.GetByIdAsync(parkingLotId, cancellationToken);
        if (lot is null || !lot.IsActive || lot.OwnerId != ownerId)
            throw new NotFoundException("Local não encontrado.");
        return lot;
    }

    private static PlaceEvent FindEvent(IReadOnlyList<PlaceEvent> existing,
        Guid eventId) =>
        existing.FirstOrDefault(e => e.Id == eventId)
        ?? throw new NotFoundException("Evento não encontrado.");

    /// <summary>
    /// Ordem da lista do dono: ativos primeiro; dentro do grupo, semanais
    /// por weekday/horário, depois únicos por data/horário; empate por
    /// título. Pausado desce para o fim sem sumir da tela de gestão.
    /// </summary>
    internal static IReadOnlyList<PlaceEvent> SortForOwner(
        IReadOnlyCollection<PlaceEvent> list) =>
        list
            .OrderByDescending(e => e.IsActive)
            .ThenBy(e => e.Recurrence == PlaceEventRecurrence.Weekly ? 0 : 1)
            .ThenBy(e => e.Weekday.HasValue ? (int)e.Weekday.Value : int.MaxValue)
            .ThenBy(e => e.EventDate ?? DateOnly.MaxValue)
            .ThenBy(e => e.StartTime)
            .ThenBy(e => e.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    // ----- validações de entrada (400 em português, antes de gravar) -----

    private record EventFields(string Title, PlaceEventCategory Category,
        string? Description, PlaceEventRecurrence Recurrence, DateOnly? EventDate,
        DayOfWeek? Weekday, TimeOnly StartTime, TimeOnly EndTime, bool IsActive);

    private static EventFields ParseFields(UpsertPlaceEventRequest request,
        bool isActiveDefault)
    {
        var title = request.Title?.Trim() ?? string.Empty;
        if (title.Any(char.IsControl))
            throw new ValidationException(
                "Título do evento contém caracteres de controle não permitidos.");
        if (title.Length is < PlaceEvent.MinTitleLength or > PlaceEvent.MaxTitleLength)
            throw new ValidationException(
                $"Título do evento deve ter de {PlaceEvent.MinTitleLength} a " +
                $"{PlaceEvent.MaxTitleLength} caracteres.");

        var description = string.IsNullOrWhiteSpace(request.Description)
            ? null
            : request.Description.Trim();
        if (description is { Length: > PlaceEvent.MaxDescriptionLength })
            throw new ValidationException(
                $"Descrição do evento deve ter no máximo " +
                $"{PlaceEvent.MaxDescriptionLength} caracteres.");

        var category = ParseCategory(request.Category);
        var recurrence = ParseRecurrence(request.Recurrence);

        // Campo do outro modo é normalizado para null (ver resumo da
        // classe): único ignora weekday, semanal ignora eventDate.
        DateOnly? eventDate = null;
        DayOfWeek? weekday = null;
        if (recurrence == PlaceEventRecurrence.None)
        {
            eventDate = ParseEventDate(request.EventDate);
        }
        else
        {
            if (request.Weekday is null)
                throw new ValidationException(
                    "Evento semanal (recurrence \"weekly\") precisa do dia da " +
                    "semana (weekday: 0 = domingo, 1 = segunda, ..., 6 = sábado).");
            if (request.Weekday is < 0 or > 6)
                throw new ValidationException(
                    "Dia da semana (weekday) deve ser de 0 (domingo) a 6 (sábado).");
            weekday = (DayOfWeek)request.Weekday.Value;
        }

        var startTime = ParseTime(request.StartTime, "início (startTime)");
        var endTime = ParseTime(request.EndTime, "fim (endTime)");
        if (endTime == startTime)
            throw new ValidationException(
                "O horário de fim (endTime) não pode ser igual ao de início " +
                "(startTime). Para virar a madrugada, o fim deve ser antes do " +
                "início (ex.: 22:00 às 02:00).");

        return new EventFields(title, category, description, recurrence,
            eventDate, weekday, startTime, endTime,
            request.IsActive ?? isActiveDefault);
    }

    private static PlaceEventCategory ParseCategory(string? code) =>
        code?.Trim().ToLowerInvariant() switch
        {
            "livemusic" => PlaceEventCategory.LiveMusic,
            "happyhour" => PlaceEventCategory.HappyHour,
            "feijoada" => PlaceEventCategory.Feijoada,
            "sportstv" => PlaceEventCategory.SportsTv,
            "party" => PlaceEventCategory.Party,
            "promotion" => PlaceEventCategory.Promotion,
            "other" => PlaceEventCategory.Other,
            _ => throw new ValidationException(
                "Categoria do evento (category) inválida. Use \"liveMusic\" " +
                "(música ao vivo), \"happyHour\", \"feijoada\", \"sportsTv\" " +
                "(esporte na TV), \"party\" (festa), \"promotion\" (promoção) " +
                "ou \"other\" (outro)."),
        };

    private static PlaceEventRecurrence ParseRecurrence(string? code) =>
        code?.Trim().ToLowerInvariant() switch
        {
            "none" => PlaceEventRecurrence.None,
            "weekly" => PlaceEventRecurrence.Weekly,
            _ => throw new ValidationException(
                "Recorrência do evento (recurrence) inválida. Use \"none\" " +
                "(evento único numa data) ou \"weekly\" (toda semana no " +
                "mesmo dia)."),
        };

    private static DateOnly ParseEventDate(string? value)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
            throw new ValidationException(
                "Evento único (recurrence \"none\") precisa da data " +
                "(eventDate no formato \"yyyy-MM-dd\", ex.: \"2026-12-31\").");
        if (!DateOnly.TryParseExact(trimmed, "yyyy-MM-dd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            throw new ValidationException(
                $"Data do evento (eventDate) inválida: \"{trimmed}\". " +
                "Use o formato \"yyyy-MM-dd\" (ex.: \"2026-12-31\").");
        return date;
    }

    private static TimeOnly ParseTime(string? value, string label)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
            throw new ValidationException(
                $"Informe o horário de {label} no formato \"HH:mm\" (ex.: \"18:00\").");
        if (!TimeOnly.TryParseExact(trimmed, "HH:mm",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            throw new ValidationException(
                $"Horário de {label} inválido: \"{trimmed}\". " +
                "Use o formato \"HH:mm\" de 00:00 a 23:59 (ex.: \"18:00\").");
        return time;
    }

    // ----- DTOs e códigos -----

    /// <summary>Código da API da categoria do evento.</summary>
    internal static string CategoryCode(PlaceEventCategory category) => category switch
    {
        PlaceEventCategory.LiveMusic => "liveMusic",
        PlaceEventCategory.HappyHour => "happyHour",
        PlaceEventCategory.Feijoada => "feijoada",
        PlaceEventCategory.SportsTv => "sportsTv",
        PlaceEventCategory.Party => "party",
        PlaceEventCategory.Promotion => "promotion",
        _ => "other",
    };

    /// <summary>Código da API da recorrência do evento.</summary>
    internal static string RecurrenceCode(PlaceEventRecurrence recurrence) =>
        recurrence == PlaceEventRecurrence.Weekly ? "weekly" : "none";

    internal static PlaceEventResponse ToResponse(PlaceEvent placeEvent) => new(
        placeEvent.Id, placeEvent.ParkingLotId, placeEvent.Title,
        CategoryCode(placeEvent.Category), placeEvent.Description,
        RecurrenceCode(placeEvent.Recurrence),
        placeEvent.EventDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        placeEvent.Weekday.HasValue ? (int)placeEvent.Weekday.Value : null,
        Format(placeEvent.StartTime), Format(placeEvent.EndTime),
        placeEvent.CrossesMidnight, placeEvent.IsActive, placeEvent.ImageUrl,
        AsUtc(placeEvent.CreatedAtUtc), AsUtc(placeEvent.UpdatedAtUtc));

    private static EventOccurrenceResponse ToOccurrenceResponse(Occurrence occurrence) =>
        new(occurrence.Event.Id, occurrence.Event.Title,
            CategoryCode(occurrence.Event.Category), occurrence.Event.Description,
            occurrence.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            Format(occurrence.Event.StartTime), Format(occurrence.Event.EndTime),
            occurrence.Event.CrossesMidnight, occurrence.IsToday,
            occurrence.IsOngoing, occurrence.Event.ImageUrl);

    internal static string Format(TimeOnly time) =>
        time.ToString("HH:mm", CultureInfo.InvariantCulture);

    private static DateTime AsUtc(DateTime value) =>
        DateTime.SpecifyKind(value, DateTimeKind.Utc);

    /// <summary>Agora no fuso de America/Sao_Paulo, a partir do relógio injetado.</summary>
    internal DateTime NowInSaoPaulo() =>
        TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), SaoPauloTimeZone).DateTime;

    private DateTime NowUtc() => timeProvider.GetUtcNow().UtcDateTime;
}
