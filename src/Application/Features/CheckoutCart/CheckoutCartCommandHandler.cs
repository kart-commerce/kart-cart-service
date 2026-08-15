using System.Text.Json;
using Kart.Cart.Application.Common;
using Kart.Cart.Application.Common.Interfaces;
using Kart.Cart.Application.Common.Mapping;
using Kart.Cart.Application.Common.Models;
using Kart.Cart.Domain.Enums;
using Kart.Shared.Auditing;
using Kart.Shared.Domain;
using MediatR;
using Microsoft.Extensions.Logging;

namespace Kart.Cart.Application.Features.CheckoutCart;

public sealed class CheckoutCartCommandHandler(
    ICartDbContext dbContext,
    ICartCacheService cache,
    IStockValidationClient stockValidationClient,
    IAuditLogWriter auditLogWriter,
    IDateTimeProvider dateTimeProvider,
    ILogger<CheckoutCartCommandHandler> logger)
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
            logger.LogWarning(
                "Stage {Stage}: checkout rejected for user {UserId} — no cart exists to check out",
                "CheckoutEmptyCartRejected",
                request.UserId);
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
                    // Decision branch: per-item stock/price validation outcome at checkout time.
                    logger.LogInformation(
                        "Stage {Stage}: cart {CartId} sku {Sku} stock sufficient, availability flag cleared",
                        "ItemStockSufficientAvailabilityCleared",
                        cart.CartId,
                        item.Sku);
                    cart.ClearAvailabilityFlag(item.Sku, now, request.ActingPrincipalId);
                }
                else
                {
                    logger.LogInformation(
                        "Stage {Stage}: cart {CartId} sku {Sku} stock insufficient, availability flagged (fail-open, does not block checkout)",
                        "ItemStockInsufficientAvailabilityFlagged",
                        cart.CartId,
                        item.Sku);
                    cart.ApplyInventoryReservationFailed(item.Sku, now);
                }
            }
        }

        var checkoutResult = cart.Checkout(now, request.ActingPrincipalId);
        if (checkoutResult.IsFailure)
        {
            logger.LogWarning(
                "Stage {Stage}: checkout rejected for cart {CartId} — {ErrorCode}: {ErrorMessage}",
                "CheckoutRejected",
                cart.CartId,
                checkoutResult.Error.Code,
                checkoutResult.Error.Message);
            return Result.Failure<CartResponse>(checkoutResult.Error);
        }

        if (!wasAlreadyCheckedOut)
        {
            // Decision branch: first-time checkout (publishes CartCheckedOut) vs. the idempotent
            // repeat-call branch below (no new event, no re-audit).
            logger.LogInformation("Stage {Stage}: cart {CartId} checking out for the first time", "CheckoutFirstTimeTransition", cart.CartId);

            // event-contract.md: CartCheckedOut, Analytics-only (funnel/conversion tracking),
            // never a Saga-triggering event - Order's own creation trigger is the client's
            // separate, synchronous POST /orders call (architecture.md).
            var cartCheckedOut = Domain.Entities.OutboxEvent.Create(
                cart.CartId,
                "CartCheckedOut",
                JsonSerializer.Serialize(new
                {
                    cartId = cart.CartId,
                    userId = request.UserId,
                    items = cart.Items.Select(i => new { sku = i.Sku, quantity = i.Quantity })
                }),
                now,
                request.ActingPrincipalId);
            dbContext.OutboxEvents.Add(cartCheckedOut);

            await auditLogWriter.WriteAsync(AuditLogEntry.Create(
                serviceName: "kart-cart-service",
                actorId: request.ActingPrincipalId,
                actorType: "user",
                action: "cart.checked_out",
                entityType: "Cart",
                entityId: cart.CartId.ToString()), cancellationToken);

            await dbContext.SaveChangesAsync(cancellationToken);

            // Checkpoint-logging taxonomy stages 6/7: entity persisted + outbox event enqueued in
            // the same SaveChanges call, one line, naming the event id so it's cross-referenceable
            // into OutboxEventPublished downstream.
            logger.LogInformation(
                "Stage {Stage}: cart {CartId} persisted CheckedOut status, outbox event {EventId} (CartCheckedOut) enqueued",
                "CartCheckedOutPersistedOutboxEventEnqueued",
                cart.CartId,
                cartCheckedOut.Id);
        }
        else
        {
            logger.LogInformation(
                "Stage {Stage}: cart {CartId} checkout repeated — idempotent no-op, no new CartCheckedOut event published",
                "CheckoutIdempotentRepeatNoOp",
                cart.CartId);

            await dbContext.SaveChangesAsync(cancellationToken);
        }

        var response = CartMapper.ToResponse(cart);
        await cache.SetAsync(response, cancellationToken);

        logger.LogInformation(
            "Stage {Stage}: checkout step of NormalShoppingPurchaseJourney completed for cart {CartId}",
            "CheckoutStepCompleted",
            cart.CartId);

        return Result.Success(response);
    }
}
