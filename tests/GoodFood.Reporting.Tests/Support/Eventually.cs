namespace GoodFood.Reporting.Tests.Support;

/// <summary>Attente d'une condition asynchrone (traitement d'un message, par exemple).</summary>
internal static class Eventually
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(100);

    public static async Task TrueAsync(Func<Task<bool>> condition, string failureMessage, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? DefaultTimeout);
        while (DateTime.UtcNow < deadline)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(PollInterval);
        }

        Assert.Fail($"Condition non remplie dans le délai : {failureMessage}");
    }

    public static async Task<T> NotNullAsync<T>(Func<Task<T?>> read, Func<T, bool> condition, string failureMessage, TimeSpan? timeout = null)
        where T : class
    {
        T? value = null;
        await TrueAsync(async () =>
        {
            value = await read();
            return value is not null && condition(value);
        }, failureMessage, timeout);
        return value!;
    }
}
