using System.ComponentModel.DataAnnotations;

namespace GoodFood.Reporting.Api.Security;

/// <summary>
/// Vérification des jetons émis par le service Auth (variables <c>Jwt__*</c>, mêmes noms et
/// mêmes valeurs que dans l'Auth).
/// </summary>
internal sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    /// <summary>Émetteur attendu (<c>iss</c>).</summary>
    [Required]
    public string Issuer { get; set; } = "GoodFood.Auth";

    /// <summary>Audience attendue (<c>aud</c>).</summary>
    [Required]
    public string Audience { get; set; } = "GoodFood.Services";

    /// <summary>Clé HS256 partagée avec l'Auth (au moins 32 caractères). Secret : jamais dans le dépôt.</summary>
    [Required]
    [MinLength(32, ErrorMessage = "Jwt:SigningKey doit contenir au moins 32 caractères (HS256)")]
    public string SigningKey { get; set; } = string.Empty;
}
