using MongoDB.Driver;

namespace GoodFood.Reporting.Api.Data;

/// <summary>Classement des erreurs MongoDB.</summary>
internal static class MongoErrors
{
    /// <summary>
    /// Erreur passagère (base injoignable, élection en cours, délai dépassé) : l'opération
    /// peut être retentée telle quelle.
    /// </summary>
    public static bool IsTransient(Exception exception) => exception switch
    {
        // Sélection du serveur impossible dans le délai : base arrêtée ou injoignable
        TimeoutException => true,
        MongoConnectionException => true,
        MongoExecutionTimeoutException => true,
        MongoNotPrimaryException => true,
        MongoNodeIsRecoveringException => true,
        MongoException mongo => mongo.HasErrorLabel("RetryableWriteError") || mongo.HasErrorLabel("TransientTransactionError"),
        _ => false,
    };
}
