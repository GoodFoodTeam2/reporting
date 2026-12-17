namespace GoodFood.Reporting.Api.Common;

/// <summary>Attente croissante entre deux essais.</summary>
internal static class Backoff
{
    /// <summary>
    /// Délai avant l'essai suivant : 1 s, 2 s, 4 s... plafonné à <paramref name="max"/>.
    /// </summary>
    /// <param name="attempt">Numéro de l'essai qui vient d'échouer (à partir de 1).</param>
    /// <param name="max">Délai maximal.</param>
    public static TimeSpan Delay(int attempt, TimeSpan max)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(attempt, 1);
        var seconds = Math.Pow(2, Math.Min(attempt - 1, 30));
        return TimeSpan.FromSeconds(Math.Min(seconds, max.TotalSeconds));
    }
}
