using Parking.Domain.Entities;

namespace Parking.Application.Services;

/// <summary>
/// Grade de horários da agenda do estúdio de beleza, num lugar só e
/// sem banco: dado o dia local (America/Sao_Paulo), a duração do
/// serviço, o passo da grade, a antecedência mínima e os
/// profissionais elegíveis (já filtrados por ativo/atende o serviço),
/// monta os horários livres.
///
/// Regras:
/// - Intervalo válido de um profissional = funcionamento do local ∩
///   jornada dele. Profissional sem jornada segue o local; local sem
///   horário cadastrado e profissional com jornada usa só a jornada;
///   os dois sem horário = sem intervalo (agenda sem horário
///   resolvível — nunca inventa horário).
/// - Fechado/24 horas/virada de madrugada valem nos dois lados, como
///   no horário de funcionamento. Intervalos sobrepostos/encostados
///   são fundidos antes da grade (ex.: sexta 18:00–02:00 + sábado
///   24 horas vira um intervalo só), e a janela de cálculo começa
///   dias antes para a âncora do passo não mudar conforme o dia
///   pedido.
/// - O passo anda a partir da abertura de cada intervalo válido
///   fundido; o serviço precisa caber inteiro no intervalo.
/// - Bloqueio (do profissional ou do local inteiro) e agendamento
///   ocupado (pendente não expirado/confirmado daquele profissional)
///   removem o slot sobreposto. Encostar (terminar quando o outro
///   começa) não é sobrepor.
/// - Slot pertence ao dia local do seu INÍCIO: a virada de madrugada
///   aparece no dia em que o horário começa, sem duplicar no dia
///   anterior nem no seguinte.
/// - Antecedência mínima: início antes de agora + minLead sai da
///   grade (o chamador também confere no agendamento).
/// </summary>
public static class StudioSlotCalculator
{
    private static readonly TimeZoneInfo SaoPauloTimeZone =
        TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    /// <summary>Profissional elegível com a jornada dele (vazia = segue o local).</summary>
    public record ProfessionalSchedule(
        Guid ProfessionalId,
        string Name,
        int SortOrder,
        IReadOnlyCollection<StudioProfessionalWorkingHour> WorkingHours);

    /// <summary>Intervalo ocupado/bloqueado em UTC; ProfessionalId null = local todo.</summary>
    public record BusyInterval(
        Guid? ProfessionalId, DateTime StartsAtUtc, DateTime EndsAtUtc);

    /// <summary>Um horário livre: início/fim UTC e quem atenderia.</summary>
    public record Slot(
        DateTime StartsAtUtc, DateTime EndsAtUtc,
        Guid ProfessionalId, string ProfessionalName);

    /// <summary>
    /// Horários livres do dia. Com vários profissionais, um slot por
    /// início: o livre de menor sortOrder (desempate por nome/id, para
    /// a resposta ser estável). Ordenado por início.
    /// </summary>
    public static IReadOnlyList<Slot> FreeSlots(
        DateOnly date,
        int durationMinutes,
        int slotStepMinutes,
        int minLeadMinutes,
        DateTime nowUtc,
        IReadOnlyCollection<OpeningHour> lotWeeklyHours,
        IReadOnlyList<ProfessionalSchedule> professionals,
        IReadOnlyList<BusyInterval> busy)
    {
        var earliestStartUtc = AsUtc(nowUtc).AddMinutes(minLeadMinutes);
        var byStart = new Dictionary<DateTime, Slot>();

        foreach (var professional in professionals
                     .OrderBy(p => p.SortOrder)
                     .ThenBy(p => p.Name, StringComparer.Ordinal)
                     .ThenBy(p => p.ProfessionalId))
        {
            foreach (var startLocal in CandidateStartsLocal(date, durationMinutes,
                         slotStepMinutes, lotWeeklyHours, professional))
            {
                var startUtc = LocalToUtc(startLocal);
                if (startUtc < earliestStartUtc)
                    continue;
                var endUtc = startUtc.AddMinutes(durationMinutes);
                if (busy.Any(b =>
                        (b.ProfessionalId is null
                         || b.ProfessionalId == professional.ProfessionalId)
                        && b.StartsAtUtc < endUtc && b.EndsAtUtc > startUtc))
                    continue;
                // Primeiro profissional (menor sortOrder) livre no
                // início fica com o slot; os demais não duplicam.
                byStart.TryAdd(startUtc, new Slot(startUtc, endUtc,
                    professional.ProfessionalId, professional.Name));
            }
        }

        return byStart.Values.OrderBy(slot => slot.StartsAtUtc).ToList();
    }

    /// <summary>
    /// O início pedido é um slot da grade deste profissional (dentro
    /// de um intervalo válido, alinhado ao passo a partir da abertura,
    /// duração inteira cabendo)? Não confere bloqueio/ocupado/
    /// antecedência — quem chama confere e monta a mensagem certa.
    /// </summary>
    public static bool IsGridStart(
        DateTime startsAtUtc,
        int durationMinutes,
        int slotStepMinutes,
        IReadOnlyCollection<OpeningHour> lotWeeklyHours,
        ProfessionalSchedule professional)
    {
        var startLocal = UtcToLocal(AsUtc(startsAtUtc));
        var date = DateOnly.FromDateTime(startLocal);
        return CandidateStartsLocal(date, durationMinutes, slotStepMinutes,
                lotWeeklyHours, professional)
            .Any(candidate => candidate == startLocal);
    }

    /// <summary>
    /// Há algum horário resolvível na semana para este profissional
    /// (interseção não vazia em algum dia)? Alimenta o noHours da
    /// leitura pública: local e profissional sem horário, ou tudo
    /// fechado/sem interseção, é agenda sem horário — honesto, sem
    /// inventar grade.
    /// </summary>
    public static bool HasResolvableHours(
        IReadOnlyCollection<OpeningHour> lotWeeklyHours,
        ProfessionalSchedule professional)
    {
        // Uma semana qualquer serve: o padrão semanal se repete. Usa
        // a semana de uma segunda-feira fixa e procura intervalo.
        var monday = new DateOnly(2026, 1, 5);
        for (var offset = 0; offset < 7; offset++)
        {
            if (ValidIntervalsLocal(monday.AddDays(offset), lotWeeklyHours,
                    professional).Count > 0)
                return true;
        }
        return false;
    }

    /// <summary>
    /// Inícios candidatos (hora local) do dia: passo a partir da
    /// abertura de cada intervalo válido fundido, duração cabendo
    /// inteira, início dentro do dia pedido.
    /// </summary>
    private static IEnumerable<DateTime> CandidateStartsLocal(
        DateOnly date, int durationMinutes, int slotStepMinutes,
        IReadOnlyCollection<OpeningHour> lotWeeklyHours,
        ProfessionalSchedule professional)
    {
        var dayStart = date.ToDateTime(TimeOnly.MinValue);
        var dayEnd = dayStart.AddDays(1);
        foreach (var (from, to) in ValidIntervalsLocal(date, lotWeeklyHours,
                     professional))
        {
            for (var start = from;
                 start.AddMinutes(durationMinutes) <= to;
                 start = start.AddMinutes(slotStepMinutes))
            {
                if (start >= dayStart && start < dayEnd)
                    yield return start;
            }
        }
    }

    /// <summary>
    /// Intervalos válidos (hora local, fundidos) que tocam o dia:
    /// interseção funcionamento ∩ jornada. A janela começa 8 dias
    /// antes para intervalo fundido que atravessa a meia-noite (ou
    /// dias 24 horas seguidos) manter a mesma âncora de passo
    /// qualquer que seja o dia pedido; intervalo que não toca o dia
    /// nem o dia seguinte (virada) é descartado no fim.
    /// </summary>
    private static IReadOnlyList<(DateTime From, DateTime To)> ValidIntervalsLocal(
        DateOnly date, IReadOnlyCollection<OpeningHour> lotWeeklyHours,
        ProfessionalSchedule professional)
    {
        var lotHasHours = lotWeeklyHours.Count > 0;
        var professionalHasHours = professional.WorkingHours.Count > 0;
        if (!lotHasHours && !professionalHasHours)
            return [];

        var lotByDay = lotWeeklyHours.ToDictionary(h => h.DayOfWeek);
        var professionalByDay = professional.WorkingHours
            .ToDictionary(h => h.DayOfWeek);

        // Intervalos de cada lado na janela inteira, cruzados todos
        // contra todos: a virada de um lado (sexta 18:00–02:00)
        // intersecta a madrugada do outro (sábado 00:00–06:00), e o
        // lado sem horário cadastrado é contínuo (não fatia na
        // meia-noite, senão a virada do outro lado morreria às 00:00).
        var windowStart = date.AddDays(-9).ToDateTime(TimeOnly.MinValue);
        var windowEnd = date.AddDays(2).ToDateTime(TimeOnly.MinValue);
        var lotIntervals = lotHasHours
            ? WeeklyIntervals(date, lotByDay,
                h => (h.OpensAt, h.ClosesAt, h.IsClosed, h.Is24Hours))
            : [(windowStart, windowEnd)];
        var professionalIntervals = professionalHasHours
            ? WeeklyIntervals(date, professionalByDay,
                h => (h.OpensAt, h.ClosesAt, h.IsClosed, h.Is24Hours))
            : [(windowStart, windowEnd)];

        var intersections = new List<(DateTime From, DateTime To)>();
        foreach (var lot in lotIntervals)
        foreach (var own in professionalIntervals)
        {
            var from = lot.From > own.From ? lot.From : own.From;
            var to = lot.To < own.To ? lot.To : own.To;
            if (from < to)
                intersections.Add((from, to));
        }

        // Funde sobrepostos/encostados: a grade anda a partir da
        // abertura do intervalo fundido, sem reiniciar o passo na
        // emenda (meia-noite entre dois dias abertos não é abertura).
        var merged = new List<(DateTime From, DateTime To)>();
        foreach (var interval in intersections.OrderBy(i => i.From))
        {
            if (merged.Count > 0 && interval.From <= merged[^1].To)
                merged[^1] = (merged[^1].From,
                    interval.To > merged[^1].To ? interval.To : merged[^1].To);
            else
                merged.Add(interval);
        }

        var dayStart = date.ToDateTime(TimeOnly.MinValue);
        var dayEnd = dayStart.AddDays(1);
        return merged
            .Where(i => i.To > dayStart && i.From < dayEnd)
            .ToList();
    }

    /// <summary>Intervalos abertos da janela (8 dias antes até o dia pedido).</summary>
    private static IReadOnlyList<(DateTime From, DateTime To)> WeeklyIntervals<T>(
        DateOnly date, IReadOnlyDictionary<DayOfWeek, T> byDay,
        Func<T, (TimeOnly? OpensAt, TimeOnly? ClosesAt, bool IsClosed, bool Is24Hours)> read)
        where T : class
    {
        var intervals = new List<(DateTime From, DateTime To)>();
        for (var offset = -8; offset <= 0; offset++)
        {
            var day = date.AddDays(offset);
            intervals.AddRange(DayIntervals(
                day, byDay.GetValueOrDefault(day.DayOfWeek), read));
        }
        return intervals;
    }

    /// <summary>
    /// Intervalo aberto de um dia (hora local): fechado/sem registro =
    /// nenhum; 24 horas = dia inteiro; personalizado com virada fecha
    /// no dia seguinte.
    /// </summary>
    private static IReadOnlyList<(DateTime From, DateTime To)> DayIntervals<T>(
        DateOnly day, T? entry,
        Func<T, (TimeOnly? OpensAt, TimeOnly? ClosesAt, bool IsClosed, bool Is24Hours)> read)
        where T : class
    {
        if (entry is null)
            return [];
        var (opensAt, closesAt, isClosed, is24Hours) = read(entry);
        if (isClosed)
            return [];
        var dayStart = day.ToDateTime(TimeOnly.MinValue);
        if (is24Hours)
            return [(dayStart, dayStart.AddDays(1))];
        var opens = dayStart.Add(opensAt!.Value.ToTimeSpan());
        var closes = closesAt!.Value > opensAt.Value
            ? dayStart.Add(closesAt.Value.ToTimeSpan())
            : dayStart.AddDays(1).Add(closesAt.Value.ToTimeSpan());
        return [(opens, closes)];
    }

    private static DateTime LocalToUtc(DateTime local) =>
        TimeZoneInfo.ConvertTimeToUtc(
            DateTime.SpecifyKind(local, DateTimeKind.Unspecified),
            SaoPauloTimeZone);

    private static DateTime UtcToLocal(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.SpecifyKind(utc, DateTimeKind.Utc), SaoPauloTimeZone);

    private static DateTime AsUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };
}
