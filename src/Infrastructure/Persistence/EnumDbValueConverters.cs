using Kart.Cart.Domain.Enums;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Kart.Cart.Infrastructure.Persistence;

/// <summary>
/// Hand-written enum &lt;-&gt; snake_case-string converters, matching database-design.md's CHECK
/// constraints exactly (<c>'active'/'checked_out'</c>, <c>'available'/'flagged_unavailable'</c>)
/// rather than EF's default enum-name conversion (kart-user-service precedent).
/// </summary>
public static class EnumDbValueConverters
{
    public static readonly ValueConverter<CartStatus, string> CartStatusConverter = new(
        toDb => toDb == CartStatus.CheckedOut ? "checked_out" : "active",
        fromDb => fromDb == "checked_out" ? CartStatus.CheckedOut : CartStatus.Active);

    public static readonly ValueConverter<LineItemAvailability, string> LineItemAvailabilityConverter = new(
        toDb => toDb == LineItemAvailability.FlaggedUnavailable ? "flagged_unavailable" : "available",
        fromDb => fromDb == "flagged_unavailable" ? LineItemAvailability.FlaggedUnavailable : LineItemAvailability.Available);
}
