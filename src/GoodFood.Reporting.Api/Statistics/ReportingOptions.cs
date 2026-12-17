using System.ComponentModel.DataAnnotations;

namespace GoodFood.Reporting.Api.Statistics;

/// <summary>Réglages des statistiques (variables <c>Reporting__*</c>).</summary>
internal sealed class ReportingOptions : IValidatableObject
{
    public const string SectionName = "Reporting";

    /// <summary>
    /// Fuseau horaire (IANA) des périodes : une journée va de minuit à minuit dans ce fuseau.
    /// </summary>
    [Required]
    public string TimeZone { get; set; } = "Europe/Paris";

    public TimeZoneInfo TimeZoneInfo => TimeZoneInfo.FindSystemTimeZoneById(TimeZone);

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!System.TimeZoneInfo.TryFindSystemTimeZoneById(TimeZone, out _))
        {
            yield return new ValidationResult($"Reporting:TimeZone inconnu : {TimeZone}", [nameof(TimeZone)]);
        }
    }
}
