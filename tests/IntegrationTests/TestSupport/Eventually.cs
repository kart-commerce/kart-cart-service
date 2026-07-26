namespace Kart.Cart.IntegrationTests.TestSupport;

/// <summary>Polls for an eventually-consistent condition — used sparingly here since command
/// handlers in this service write their own cache entry synchronously; kept for any future
/// assertion against the (removed-in-tests) async read-model projector.</summary>
public static class Eventually
{
    public static async Task<T> Assert<T>(Func<Task<T?>> probe, Func<T, bool> isSatisfied, TimeSpan? timeout = null) where T : class
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(10));
        while (DateTime.UtcNow < deadline)
        {
            var result = await probe();
            if (result is not null && isSatisfied(result))
            {
                return result;
            }

            await Task.Delay(200);
        }

        throw new TimeoutException("Condition was not satisfied within the timeout.");
    }
}
