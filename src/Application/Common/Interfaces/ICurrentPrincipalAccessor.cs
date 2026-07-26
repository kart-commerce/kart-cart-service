namespace Kart.Cart.Application.Common.Interfaces;

/// <summary>
/// The ambient "who is acting" accessor — the single source both BRD §24.3 audit-column stamping
/// (<c>created_by</c>/<c>updated_by</c>) and BRD §24.1.4's row-level-security session variable
/// (<c>app.current_principal</c>) read from (database-design.md's "RLS and audit-column
/// injection read one ambient current-principal accessor" rule).
///
/// Implemented in the Api layer for interactive requests (resolves the JWT <c>sub</c> claim for
/// a logged-in user, or the presented <c>X-Guest-Session-Id</c> header for a guest); a
/// well-known <c>system:*</c> implementation is used wherever a handler runs with no HTTP
/// request at all (event consumers, the Outbox/projection pollers, the soft-expiry purge job).
/// </summary>
public interface ICurrentPrincipalAccessor
{
    /// <summary>The owning <c>userId</c>/<c>guestSessionId</c> for a self-service request, or a
    /// well-known <c>system:*</c> id.</summary>
    string PrincipalId { get; }

    /// <summary><c>"user"</c>, <c>"guest"</c>, or <c>"system"</c> — read by the RLS policy
    /// alongside <see cref="PrincipalId"/> (database-design.md's Row-Level Security Policy).</summary>
    string PrincipalKind { get; }
}
