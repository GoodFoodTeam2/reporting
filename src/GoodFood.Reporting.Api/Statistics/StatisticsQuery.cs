using System.Globalization;

namespace GoodFood.Reporting.Api.Statistics;

/// <summary>Découpage des statistiques dans le temps.</summary>
internal enum Granularity
{
    Day,
    Week,
    Month,
}

/// <summary>
/// Période demandée : du <see cref="From"/> au <see cref="To"/> inclus (dates locales du fuseau
/// des statistiques), découpée selon <see cref="Granularity"/>.
/// </summary>
internal sealed record StatisticsQuery(DateOnly From, DateOnly To, Granularity Granularity)
{
    /// <summary>Durée par défaut quand aucune date n'est donnée : les 30 derniers jours.</summary>
    public const int DefaultDays = 30;

    /// <summary>Durée maximale d'une demande.</summary>
    public const int MaxDays = 366;

    /// <summary>
    /// Lit les paramètres <c>from</c>, <c>to</c> (AAAA-MM-JJ) et <c>period</c>
    /// (<c>day</c>, <c>week</c>, <c>month</c>). Fonction pure : la date du jour est fournie.
    /// </summary>
    /// <returns>La période, ou un message d'erreur (400) dans <paramref name="error"/>.</returns>
    public static StatisticsQuery? Parse(string? from, string? to, string? period, DateOnly today, out string? error)
    {
        error = null;
        if (!TryParseDate(to, "to", out var toDate, ref error) || !TryParseDate(from, "from", out var fromDate, ref error))
        {
            return null;
        }

        var end = toDate ?? today;
        var start = fromDate ?? end.AddDays(-(DefaultDays - 1));
        if (start > end)
        {
            error = "La date de début (from) doit précéder la date de fin (to)";
            return null;
        }

        if (end.DayNumber - start.DayNumber + 1 > MaxDays)
        {
            error = $"La période ne peut pas dépasser {MaxDays} jours";
            return null;
        }

        Granularity? granularity = (period ?? "day").Trim().ToLowerInvariant() switch
        {
            "day" => Granularity.Day,
            "week" => Granularity.Week,
            "month" => Granularity.Month,
            _ => null,
        };
        if (granularity is null)
        {
            error = "Le découpage (period) doit valoir day, week ou month";
            return null;
        }

        return new StatisticsQuery(start, end, granularity.Value);
    }

    /// <summary>Date du jour dans le fuseau des statistiques.</summary>
    public static DateOnly Today(TimeProvider timeProvider, TimeZoneInfo timeZone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), timeZone).DateTime);

    private static bool TryParseDate(string? value, string name, out DateOnly? date, ref string? error)
    {
        date = null;
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        if (DateOnly.TryParseExact(value.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            date = parsed;
            return true;
        }

        error = $"Date invalide pour {name} : « {value} » (format attendu AAAA-MM-JJ)";
        return false;
    }
}
