using Kart.Cart.Application.Common.Interfaces;

namespace Kart.Cart.Api;

/// <summary>
/// Resolves the ambient "who is acting" principal (database-design.md's Row-Level Security
/// session-scoped setting) from the current request: the JWT <c>sub</c> claim for a logged-in
/// user, the <c>X-Guest-Session-Id</c> header for an anonymous session, or a well-known
/// <c>system:*</c> id when no HTTP request is in flight at all (every background hosted
/// service — the Outbox relay, the read-model projector, the event consumers, the soft-expiry
/// purge job — runs in its own DI scope with no <see cref="HttpContext"/>).
/// </summary>
public sealed class HttpContextCurrentPrincipalAccessor(IHttpContextAccessor httpContextAccessor) : ICurrentPrincipalAccessor
{
    private const string GuestSessionHeaderName = "X-Guest-Session-Id";

    public string PrincipalId => Resolve().Id;

    public string PrincipalKind => Resolve().Kind;

    private (string Id, string Kind) Resolve()
    {
        var httpContext = httpContextAccessor.HttpContext;
        if (httpContext is null)
        {
            return ("system:cart-background-worker", "system");
        }

        var userId = httpContext.User.Identity?.IsAuthenticated == true
            ? httpContext.User.FindFirst("sub")?.Value
            : null;

        if (userId is not null)
        {
            return (userId, "user");
        }

        var guestSessionId = httpContext.Request.Headers[GuestSessionHeaderName].FirstOrDefault();
        return guestSessionId is not null ? (guestSessionId, "guest") : ("anonymous", "system");
    }
}
