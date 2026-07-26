using Kart.Cart.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kart.Cart.Infrastructure.Persistence.Configurations;

/// <summary>database-design.md's <c>cart_line_items</c> table — child entity of <c>Cart</c>.</summary>
public sealed class CartLineItemConfiguration : IEntityTypeConfiguration<CartLineItem>
{
    public void Configure(EntityTypeBuilder<CartLineItem> builder)
    {
        builder.ToTable("cart_line_items");
        builder.HasKey(i => i.LineItemId);

        builder.Property(i => i.LineItemId).HasColumnName("line_item_id").ValueGeneratedNever();
        builder.Property(i => i.CartId).HasColumnName("cart_id");
        builder.Property(i => i.Sku).HasColumnName("sku").IsRequired();
        builder.Property(i => i.Quantity).HasColumnName("quantity");
        builder.Property(i => i.Availability).HasColumnName("availability").HasConversion(EnumDbValueConverters.LineItemAvailabilityConverter);
        builder.Property(i => i.CreatedAt).HasColumnName("created_at");
        builder.Property(i => i.UpdatedAt).HasColumnName("updated_at");
        builder.Property(i => i.CreatedBy).HasColumnName("created_by");
        builder.Property(i => i.UpdatedBy).HasColumnName("updated_by");

        // ddd-model.md invariant 3: at most one line per (cart, sku) - the mechanism Decision D2's
        // merge-by-sum-on-overlap logic and the 100-line-item cap both depend on.
        builder.HasIndex(i => new { i.CartId, i.Sku }).HasDatabaseName("uq_cart_line_items_cart_sku").IsUnique();

        // "All line items for cart X" - the primary read every mutation/cache-miss falls back to.
        builder.HasIndex(i => i.CartId).HasDatabaseName("idx_cart_line_items_cart");

        // Backs CART-7's HandleInventoryReservationFailed sku-scoped scan - see that command's
        // own doc comment for why this service resolves by sku rather than an orderId->cart
        // lookup no upstream contract actually defines.
        builder.HasIndex(i => i.Sku).HasDatabaseName("idx_cart_line_items_sku");
    }
}
