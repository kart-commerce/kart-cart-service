using System.Text.Json;
using Kart.Cart.Application.Common;
using Kart.Cart.Application.Common.Interfaces;
using Kart.Cart.Application.Common.Mapping;
using Kart.Cart.Application.Common.Models;
using Kart.Cart.Domain.Enums;
using Kart.Shared.Auditing;
using Kart.Shared.Domain;
using MediatR;

namespace Kart.Cart.Application.Features.CheckoutCart;

public sealed class CheckoutCartCommandHandler(
    ICartDbContext dbContext,
    ICartCacheService cache,
    IStockValidationClient stockValidationClient,
    IAuditLogWriter auditLogWriter,
    IDateTimeProvider dateTimeProvider)
    : IRequestHandler<CheckoutCartCommand, Result<CartResponse>>
{
    public async Task<Result<CartResponse>> Handle(CheckoutCartCommand request, CancellationToken cancellationToken)
    {
        var now = dateTimeProvider.UtcNow;

        // Idempotent-repeat-checkout (api-contract.yaml) requires finding the cart even once it
        // is no longer Active - uq_carts_user_active only guarantees at most one *Active* cart,
        // so a repeat call falls back to the most recently updated CheckedOut cart for this user.
        var cart = await CartLookup.FindActiveByUserAsync(dbContext, request.UserId, cancellationToken)
            ?? await CartLookup.FindMostRecentCheckedOutByUserAsync(dbContext, request.UserId, cancellationToken);

        if (cart is null)
        {
            return Result.Failure<CartResponse>(Error.Custom("cart_empty", "Cannot check out an empty cart."));
        }

        var wasAlreadyCheckedOut = cart.Status == CartStatus.CheckedOut;

        if (!wasAlreadyCheckedOut)
        {
            // design-decisions.md's "Resilience Pattern for Checkout-Time Stock/Price Validation":
            // best-effort, fail-open lazy validation - never blocks or fails checkout on a
            // downstream timeout/circuit-open, since Inventory alone enforces the oversell
            // invariant at reservation time (ddd-model.md).
            foreach (var item in cart.Items)
            {
                var sufficient = await stockValidationClient.IsSufficientAsync(item.Sku, item.Quantity, cancellationToken);
                if (sufficient)
                {
                    cart.ClearAvailabilityFlag(item.Sku, now, request.ActingPrincipalId);
                }
                else
                {
                    cart.ApplyInventoryReservationFailed(item.Sku, now);
                }
            }
        }

        var checkoutResult = cart.Checkout(now, request.ActingPrincipalId);
        if (checkoutResult.IsFailure)
        {
            return Result.Failure<CartResponse>(checkoutResult.Error);
        }

        if (!wasAlreadyCheckedOut)
        {
            // event-contract.md: CartCheckedOut, Analytics-only (funnel/conversion tracking),
            // never a Saga-triggering event - Order's own creation trigger is the client's
            // separate, synchronous POST /orders call (architecture.md).
            dbContext.OutboxEvents.Add(Domain.Entities.OutboxEvent.Create(
                cart.CartId,
                "CartCheckedOut",
                JsonSerializer.Serialize(new
                {
                    cartId = cart.CartId,
                    userId = request.UserId,
                    items = cart.Items.Select(i => new { sku = i.Sku, quantity = i.Quantity })
                }),
                now,
                request.ActingPrincipalId));

            await auditLogWriter.WriteAsync(AuditLogEntry.Create(
                serviceName: "kart-cart-service",
                actorId: request.ActingPrincipalId,
                actorType: "user",
                action: "cart.checked_out",
                entityType: "Cart",
                entityId: cart.CartId.ToString()), cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        var response = CartMapper.ToResponse(cart);
        await cache.SetAsync(response, cancellationToken);
        return Result.Success(response);
    }
}
