using Kart.Cart.Application.Common.Interfaces;

namespace Kart.Cart.Infrastructure;

public sealed class SystemDateTimeProvider : IDateTimeProvider
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
