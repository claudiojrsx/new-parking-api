using Parking.Domain.Entities;

namespace Parking.Application.Services;

/// <summary>
/// Resultado do cálculo "aberto agora" para exibição.
/// <see cref="IsOpenNow"/> null = horário não informado (sem badge).
/// </summary>
public record OpeningStatus(bool? IsOpenNow, string? Label, string? TodayLabel);

/// <summary>
/// Calcula se o estacionamento está aberto num instante dado, a partir do
/// horário estruturado da semana. Função pura (o instante entra por
/// parâmetro, já no fuso America/Sao_Paulo) para ser testável sem relógio.
///
/// Regras:
/// - sem horário cadastrado: tudo null;
/// - abertura inclusiva, fechamento exclusivo (às 22:00 em ponto já fechou);
/// - virada de madrugada: 18:00–02:00 de sexta cobre sexta à noite e a
///   madrugada de sábado até as 02:00;
/// - 24 horas cobre o dia inteiro (00:00–24:00 daquele dia);
/// - fechado: o rótulo aponta a próxima abertura nos próximos 7 dias.
/// </summary>
public static class OpeningHoursCalculator
{
    public static OpeningStatus Evaluate(IReadOnlyCollection<OpeningHour> weeklyHours, DateTime now)
    {
        if (weeklyHours.Count == 0)
            return new OpeningStatus(null, null, null);

        var byDay = weeklyHours.ToDictionary(h => h.DayOfWeek);
        var today = byDay.GetValueOrDefault(now.DayOfWeek);
        var todayLabel = today is null ? null : DayLabel(today);

        // Aberto pela virada de madrugada do dia anterior (ex.: ontem
        // 18:00–02:00 e agora é 01:00)? Esse intervalo termina hoje cedo.
        var yesterday = byDay.GetValueOrDefault(PreviousDay(now.DayOfWeek));
        if (yesterday is { IsClosed: false, Is24Hours: false } &&
            yesterday.ClosesAt is { } overnightClose &&
            yesterday.OpensAt is { } overnightOpen &&
            overnightClose < overnightOpen &&
            TimeOnly.FromDateTime(now) < overnightClose)
        {
            return new OpeningStatus(true,
                $"Aberto agora · fecha às {Format(overnightClose)}", todayLabel);
        }

        if (today is { Is24Hours: true })
            return new OpeningStatus(true, "Aberto 24 horas", todayLabel);

        if (today is { IsClosed: false, Is24Hours: false } &&
            today.OpensAt is { } opensAt && today.ClosesAt is { } closesAt)
        {
            var time = TimeOnly.FromDateTime(now);
            // closesAt < opensAt = fecha de madrugada (amanhã); hoje à noite
            // já está aberto a partir da abertura.
            var isOpen = closesAt > opensAt
                ? time >= opensAt && time < closesAt
                : time >= opensAt;
            if (isOpen)
                return new OpeningStatus(true,
                    $"Aberto agora · fecha às {Format(closesAt)}", todayLabel);
        }

        // Fechado: procura a próxima abertura (hoje mais tarde ou nos
        // próximos dias). 24 horas abre à meia-noite do dia dele.
        for (var offset = 0; offset <= 7; offset++)
        {
            var date = now.Date.AddDays(offset);
            var entry = byDay.GetValueOrDefault(date.DayOfWeek);
            if (entry is null || entry.IsClosed)
                continue;

            var openingTime = entry.Is24Hours ? TimeOnly.MinValue : entry.OpensAt!.Value;
            var openingAt = date.Add(openingTime.ToTimeSpan());
            if (openingAt <= now)
                continue;

            var when = offset switch
            {
                0 => $"às {Format(openingTime)}",
                1 => $"amanhã às {Format(openingTime)}",
                _ => $"{OpeningHour.DayName(date.DayOfWeek)} às {Format(openingTime)}"
            };
            return new OpeningStatus(false, $"Fechado · abre {when}", todayLabel);
        }

        // Horário cadastrado, mas fechado a semana inteira.
        return new OpeningStatus(false, "Fechado", todayLabel);
    }

    /// <summary>Rótulo de um dia: "08:00–22:00", "18:00–02:00", "24 horas" ou "Fechado".</summary>
    public static string DayLabel(OpeningHour hour)
    {
        if (hour.IsClosed) return "Fechado";
        if (hour.Is24Hours) return "24 horas";
        return $"{Format(hour.OpensAt!.Value)}–{Format(hour.ClosesAt!.Value)}";
    }

    public static string Format(TimeOnly time) => time.ToString("HH:mm");

    private static DayOfWeek PreviousDay(DayOfWeek day) =>
        (DayOfWeek)(((int)day + 6) % 7);
}
