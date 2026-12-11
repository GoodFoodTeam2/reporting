using System.Globalization;
using GoodFood.Reporting.Api.Statistics;

namespace GoodFood.Reporting.Api.Insights;

/// <summary>
/// Période analysée (du <see cref="From"/> au <see cref="To"/> inclus, dates locales) et
/// période précédente de même durée, qui sert de référence aux tendances.
/// </summary>
internal sealed record InsightsQuery(DateOnly From, DateOnly To, int Limit)
{
    /// <summary>Nombre de produits renvoyés par défaut.</summary>
    public const int DefaultLimit = 20;

    /// <summary>Nombre maximal de produits renvoyés.</summary>
    public const int MaxLimit = 100;

    /// <summary>Dernier jour de la période précédente : la veille de <see cref="From"/>.</summary>
    public DateOnly PreviousTo => From.AddDays(-1);

    /// <summary>Premier jour de la période précédente, de même durée que la période analysée.</summary>
    public DateOnly PreviousFrom => PreviousTo.AddDays(-(To.DayNumber - From.DayNumber));

    /// <summary>La période analysée, au format des statistiques.</summary>
    public StatisticsQuery Current => new(From, To, Granularity.Day);

    /// <summary>La période précédente, au format des statistiques.</summary>
    public StatisticsQuery Previous => new(PreviousFrom, PreviousTo, Granularity.Day);

    /// <summary>
    /// Lit <c>from</c>, <c>to</c> (mêmes règles que les statistiques : 30 derniers jours par
    /// défaut, 366 jours au plus) et <c>limit</c>. Fonction pure : la date du jour est fournie.
    /// </summary>
    /// <returns>La période, ou un message d'erreur (400) dans <paramref name="error"/>.</returns>
    public static InsightsQuery? Parse(string? from, string? to, string? limit, DateOnly today, out string? error)
    {
        var period = StatisticsQuery.Parse(from, to, period: null, today, out error);
        if (period is null)
        {
            return null;
        }

        var count = DefaultLimit;
        if (!string.IsNullOrWhiteSpace(limit)
            && (!int.TryParse(limit.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out count) || count is < 1 or > MaxLimit))
        {
            error = $"La limite (limit) doit être un entier entre 1 et {MaxLimit}";
            return null;
        }

        return new InsightsQuery(period.From, period.To, count);
    }
}
