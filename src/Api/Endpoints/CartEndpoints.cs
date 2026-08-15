using Kart.Cart.Application.Common.Models;
using Kart.Cart.Application.Features.AddCartItem;
using Kart.Cart.Application.Features.CheckoutCart;
using Kart.Cart.Application.Features.GetCurrentCart;
using Kart.Cart.Application.Features.MergeGuestCartIntoUserCart;
using Kart.Cart.Application.Features.RemoveCartItem;
using Kart.Cart.Application.Features.SetCartItemQuantity;
using Kart.Shared.Domain;
using Kart.Shared.ErrorHandling;
using Kart.Shared.Observability;
using MediatR;

namespace Kart.Cart.Api.Endpoints;

/// <summary>
/// api-contract.yaml's client-facing surface: <c>/v1/cart</c> and its item/merge/checkout
/// sub-resources. Every endpoint is scoped implicitly to the caller's own identity — a
/// logged-in user's <c>sub</c> claim, or an anonymous session's <c>X-Guest-Session-Id</c> header
/// — never a <c>cartId</c> path parameter (ddd-model.md invariant 1: a Cart is a per-owner
/// singleton).
/// </summary>
public static class CartEndpoints
{
    private const string GuestSessionHeaderName = "X-Guest-Session-Id";
    private const string ShoppingJourneyFlowName = "NormalShoppingPurchaseJourney";

    public static IEndpointRouteBuilder MapCartEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/v1/cart");

        group.MapGet("/", GetCurrentCart)
            .WithName("getCurrentCart")
            .Produces<CartResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPost("/items", AddCartItem)
            .WithName("addCartItem")
            .Produces<CartResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPut("/items/{sku}", SetCartItemQuantity)
            .WithName("setCartItemQuantity")
            .Produces<CartResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapDelete("/items/{sku}", RemoveCartItem)
            .WithName("removeCartItem")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status409Conflict);

        // Neither endpoint below calls .RequireAuthorization() - both resolve the caller
        // manually and return this API's own consistent ProblemDetails-shaped 401 (below)
        // rather than ASP.NET Core's default JwtBearer challenge response, matching every other
        // 401 this API returns (kart-conventions.md's "consistent response envelope" rule).
        group.MapPost("/merge", MergeGuestCartIntoUserCart)
            .WithName("mergeGuestCartIntoUserCart")
            .Produces<CartResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPost("/checkout", CheckoutCart)
            .WithName("checkoutCart")
            .Produces<CartResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return app;
    }

    private static async Task<IResult> GetCurrentCart(HttpContext httpContext, ISender sender, ILogger<Program> logger, CancellationToken cancellationToken)
    {
        using var flowScope = KartFlowContext.Push(ShoppingJourneyFlowName);
        logger.LogInformation("Stage {Stage}: get-cart request received", "GetCartRequestReceived");

        if (!TryResolveOwner(httpContext, out var userId, out var guestSessionId))
        {
            return Unauthorized(httpContext, "Neither a valid Authorization bearer token nor X-Guest-Session-Id was supplied.");
        }

        var query = new GetCurrentCartQuery(userId, guestSessionId);
        logger.LogInformation("Stage {Stage}: GetCurrentCartQuery dispatched", "GetCurrentCartQueryDispatched");
        var result = await sender.Send(query, cancellationToken);
        return WithETag(httpContext, Results.Ok(result.Value), result.Value);
    }

    private static async Task<IResult> AddCartItem(
        HttpContext httpContext, AddCartItemRequest request, ISender sender, ILogger<Program> logger, CancellationToken cancellationToken)
    {
        using var flowScope = KartFlowContext.Push(ShoppingJourneyFlowName);
        logger.LogInformation("Stage {Stage}: add-to-cart request received for sku {Sku}", "AddToCartRequestReceived", request.Sku);

        if (!TryResolveOwner(httpContext, out var userId, out var guestSessionId))
        {
            return Unauthorized(httpContext, "Neither a valid Authorization bearer token nor X-Guest-Session-Id was supplied.");
        }

        var command = new AddCartItemCommand(userId, guestSessionId, request.Sku, request.Quantity, ReadIfMatch(httpContext), ActingPrincipal(userId, guestSessionId));
        logger.LogInformation("Stage {Stage}: AddCartItemCommand dispatched for sku {Sku}", "AddCartItemCommandDispatched", request.Sku);
        var result = await sender.Send(command, cancellationToken);

        if (result.IsSuccess)
        {
            logger.LogInformation("Stage {Stage}: cart item {Sku} persisted", "CartItemPersisted", request.Sku);
        }

        return result.IsSuccess ? WithETag(httpContext, Results.Ok(result.Value), result.Value) : Problem(httpContext, result.Error);
    }

    private static async Task<IResult> SetCartItemQuantity(
        string sku, HttpContext httpContext, SetCartItemQuantityRequest request, ISender sender, ILogger<Program> logger, CancellationToken cancellationToken)
    {
        using var flowScope = KartFlowContext.Push(ShoppingJourneyFlowName);
        logger.LogInformation("Stage {Stage}: set-cart-item-quantity request received for sku {Sku}", "SetCartItemQuantityRequestReceived", sku);

        if (!TryResolveOwner(httpContext, out var userId, out var guestSessionId))
        {
            return Unauthorized(httpContext, "Neither a valid Authorization bearer token nor X-Guest-Session-Id was supplied.");
        }

        var command = new SetCartItemQuantityCommand(userId, guestSessionId, sku, request.Quantity, ReadIfMatch(httpContext), ActingPrincipal(userId, guestSessionId));
        logger.LogInformation("Stage {Stage}: SetCartItemQuantityCommand dispatched for sku {Sku}", "SetCartItemQuantityCommandDispatched", sku);
        var result = await sender.Send(command, cancellationToken);
        return result.IsSuccess ? WithETag(httpContext, Results.Ok(result.Value), result.Value) : Problem(httpContext, result.Error);
    }

    private static async Task<IResult> RemoveCartItem(string sku, HttpContext httpContext, ISender sender, ILogger<Program> logger, CancellationToken cancellationToken)
    {
        using var flowScope = KartFlowContext.Push(ShoppingJourneyFlowName);
        logger.LogInformation("Stage {Stage}: remove-cart-item request received for sku {Sku}", "RemoveCartItemRequestReceived", sku);

        if (!TryResolveOwner(httpContext, out var userId, out var guestSessionId))
        {
            return Unauthorized(httpContext, "Neither a valid Authorization bearer token nor X-Guest-Session-Id was supplied.");
        }

        var command = new RemoveCartItemCommand(userId, guestSessionId, sku, ReadIfMatch(httpContext), ActingPrincipal(userId, guestSessionId));
        logger.LogInformation("Stage {Stage}: RemoveCartItemCommand dispatched for sku {Sku}", "RemoveCartItemCommandDispatched", sku);
        var result = await sender.Send(command, cancellationToken);
        return result.IsSuccess ? Results.NoContent() : Problem(httpContext, result.Error);
    }

    private static async Task<IResult> MergeGuestCartIntoUserCart(HttpContext httpContext, ISender sender, ILogger<Program> logger, CancellationToken cancellationToken)
    {
        using var flowScope = KartFlowContext.Push(ShoppingJourneyFlowName);
        logger.LogInformation("Stage {Stage}: merge-guest-cart request received", "MergeGuestCartRequestReceived");

        var userId = ResolveUserId(httpContext);
        var guestSessionId = httpContext.Request.Headers[GuestSessionHeaderName].FirstOrDefault();

        if (userId is null || guestSessionId is null)
        {
            return Unauthorized(httpContext, "Merge requires both a valid Authorization bearer token and X-Guest-Session-Id.");
        }

        var command = new MergeGuestCartIntoUserCartCommand(userId.Value, guestSessionId, userId.Value.ToString());
        logger.LogInformation("Stage {Stage}: MergeGuestCartIntoUserCartCommand dispatched", "MergeGuestCartIntoUserCartCommandDispatched");
        var result = await sender.Send(command, cancellationToken);
        return WithETag(httpContext, Results.Ok(result.Value), result.Value);
    }

    private static async Task<IResult> CheckoutCart(HttpContext httpContext, ISender sender, ILogger<Program> logger, CancellationToken cancellationToken)
    {
        using var flowScope = KartFlowContext.Push(ShoppingJourneyFlowName);
        logger.LogInformation("Stage {Stage}: checkout request received", "CheckoutRequestReceived");

        var userId = ResolveUserId(httpContext);
        if (userId is null)
        {
            return Unauthorized(httpContext, "Neither a valid Authorization bearer token nor X-Guest-Session-Id was supplied.");
        }

        var command = new CheckoutCartCommand(userId.Value, userId.Value.ToString());
        logger.LogInformation("Stage {Stage}: CheckoutCartCommand dispatched for user {UserId}", "CheckoutCartCommandDispatched", userId.Value);
        var result = await sender.Send(command, cancellationToken);
        return result.IsSuccess ? WithETag(httpContext, Results.Ok(result.Value), result.Value) : Problem(httpContext, result.Error);
    }

    private static bool TryResolveOwner(HttpContext httpContext, out Guid? userId, out string? guestSessionId)
    {
        userId = ResolveUserId(httpContext);
        guestSessionId = userId is null ? httpContext.Request.Headers[GuestSessionHeaderName].FirstOrDefault() : null;
        return userId is not null || guestSessionId is not null;
    }

    private static Guid? ResolveUserId(HttpContext httpContext)
    {
        if (httpContext.User.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        var sub = httpContext.User.FindFirst("sub")?.Value;
        return sub is not null && Guid.TryParse(sub, out var userId) ? userId : null;
    }

    private static string ActingPrincipal(Guid? userId, string? guestSessionId) =>
        userId is not null ? userId.Value.ToString() : guestSessionId ?? "anonymous";

    private static long? ReadIfMatch(HttpContext httpContext)
    {
        var raw = httpContext.Request.Headers.IfMatch.FirstOrDefault()?.Trim('"');
        return raw is not null && long.TryParse(raw, out var version) ? version : null;
    }

    private static IResult WithETag(HttpContext httpContext, IResult result, CartResponse cart)
    {
        httpContext.Response.Headers.ETag = $"\"{cart.Version}\"";
        return result;
    }

    private static IResult Unauthorized(HttpContext httpContext, string detail) =>
        AsProblem(httpContext, StatusCodes.Status401Unauthorized, "unauthorized", detail);

    private static IResult Problem(HttpContext httpContext, Error error) =>
        AsProblem(httpContext, StatusCodeFor(error.Code), error.Code, error.Message);

    private static int StatusCodeFor(string errorCode) => errorCode switch
    {
        "not_found" => StatusCodes.Status404NotFound,
        "validation_error" => StatusCodes.Status400BadRequest,
        "unauthorized" => StatusCodes.Status401Unauthorized,
        "version_conflict" or "cart_line_item_limit_exceeded" or "cart_empty" or "conflict" => StatusCodes.Status409Conflict,
        _ => StatusCodes.Status500InternalServerError
    };

    private static IResult AsProblem(HttpContext httpContext, int statusCode, string errorCode, string detail)
    {
        var problem = KartProblemDetailsFactory.Create(httpContext, statusCode, errorCode, detail);
        return Results.Json(problem, statusCode: statusCode, contentType: "application/problem+json");
    }

    private sealed record AddCartItemRequest(string Sku, int Quantity);

    private sealed record SetCartItemQuantityRequest(int Quantity);
}
