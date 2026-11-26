using System.ComponentModel.DataAnnotations;

namespace GoodFood.Reporting.Api.Data;

/// <summary>
/// Connexion à la base MongoDB du Reporting (variables <c>Mongo__ConnectionString</c> et
/// <c>Mongo__Database</c>).
/// </summary>
internal sealed class MongoOptions
{
    public const string SectionName = "Mongo";

    /// <summary>Chaîne de connexion MongoDB (<c>mongodb://...</c>).</summary>
    [Required]
    [RegularExpression("^mongodb(\\+srv)?://.+", ErrorMessage = "Mongo:ConnectionString doit commencer par mongodb:// ou mongodb+srv://")]
    public string ConnectionString { get; set; } = string.Empty;

    /// <summary>Nom de la base dédiée au service.</summary>
    [Required]
    public string Database { get; set; } = "reporting";
}
