using Serilog.Context;

namespace Kart.Cart.Api.Middleware;

/// <summary>
/// Pushes this service's own primary correlation field — the resolved owner key (<c>user:{id}</c>
/// or <c>guest:{id}</c>) — onto Serilog's <see cref="LogContext"/> for every request
/// (design-decisions.md's Observability &amp; Instrumentation decision), alongside the mandatory
/// <c>traceId</c>/<c>service</c>/<c>level</c> fields <c>Kart.Shared.Observability</c> already
/// enriches every log line with.
/// </summary>
public sealed class CartContextEnrichmentMiddleware(RequestDelegate next)
{
    private const string GuestSessionHeaderName = "X-Guest-Session-Id";

    public async Task InvokeAsync(HttpContext context)
    {
        var userId = context.User.Identity?.IsAuthenticated == true
            ? context.User.FindFirst("sub")?.Value
            : null;

        var ownerKey = userId is not null
            ? $"user:{userId}"
            : context.Request.Headers[GuestSessionHeaderName].FirstOrDefault() is { } guestSessionId
                ? $"guest:{guestSessionId}"
                : null;

        if (ownerKey is null)
        {
            await next(context);
            return;
        }

        using (LogContext.PushProperty("ownerKey", ownerKey))
        {
            await next(context);
        }
    }
}
