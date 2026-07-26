namespace Kart.Cart.Domain.Enums;

/// <summary>Which of the two mutually exclusive <c>CartOwner</c> shapes (ddd-model.md) a cart
/// belongs to — a logged-in <c>UserId</c> or an anonymous <c>GuestSessionId</c>, never both,
/// never neither (invariant 1).</summary>
public enum CartOwnerType
{
    User,
    Guest
}
