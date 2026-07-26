using Kart.Cart.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kart.Cart.Infrastructure.Persistence.Configurations;

/// <summary>database-design.md's <c>carts</c> table.</summary>
public sealed class CartConfiguration : IEntityTypeConfiguration<Domain.Entities.Cart>
{
    public void Configure(EntityTypeBuilder<Domain.Entities.Cart> builder)
    {
        builder.ToTable("carts", t => t.HasCheckConstraint(
            "ck_carts_owner_exclusive",
            "(user_id IS NOT NULL AND guest_session_id IS NULL) OR (user_id IS NULL AND guest_session_id IS NOT NULL)"));

        builder.HasKey(c => c.CartId);
        builder.Property(c => c.CartId).HasColumnName("cart_id").ValueGeneratedNever();
        builder.Property(c => c.UserId).HasColumnName("user_id");
        builder.Property(c => c.GuestSessionId).HasColumnName("guest_session_id");
        builder.Property(c => c.Status).HasColumnName("status").HasConversion(EnumDbValueConverters.CartStatusConverter);
        builder.Property(c => c.Version).HasColumnName("version");
        builder.Property(c => c.CreatedAt).HasColumnName("created_at");
        builder.Property(c => c.UpdatedAt).HasColumnName("updated_at");
        builder.Property(c => c.CreatedBy).HasColumnName("created_by");
        builder.Property(c => c.UpdatedBy).HasColumnName("updated_by");

        // ddd-model.md invariant 1: at most one 'active' cart per owner - database-enforced, not
        // just an application check (kart-conventions.md's "domain invariants are also enforced
        // inside the aggregate" rule).
        //
        // Two indexes below share the same property list (UserId) - the name must be passed
        // directly to HasIndex itself, not just via HasDatabaseName, or EF Core treats the two
        // calls as configuring the *same* index and silently drops the first (identical gotcha
        // already documented on OutboxEventConfiguration's dual partial indexes).
        builder.HasIndex(c => c.UserId, "uq_carts_user_active")
            .IsUnique()
            .HasFilter("status = 'active' AND user_id IS NOT NULL");

        builder.HasIndex(c => c.GuestSessionId, "uq_carts_guest_active")
            .IsUnique()
            .HasFilter("status = 'active' AND guest_session_id IS NOT NULL");

        // UserDataErased bulk delete across every status (database-design.md) - deliberately not
        // partial/status-scoped like the index above, and deliberately not unique.
        builder.HasIndex(c => c.UserId, "idx_carts_user_id")
            .HasFilter("user_id IS NOT NULL");

        // Soft-expiry purge job's "not touched in N days" scan (database-design.md).
        builder.HasIndex(c => c.UpdatedAt)
            .HasDatabaseName("idx_carts_active_updated_at")
            .HasFilter("status = 'active'");

        builder.HasMany(c => c.Items)
            .WithOne()
            .HasForeignKey(i => i.CartId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Metadata.FindNavigation(nameof(Domain.Entities.Cart.Items))!
            .SetPropertyAccessMode(PropertyAccessMode.Field);

        builder.Ignore(c => c.OwnerType);
        builder.Ignore(c => c.OwnerKey);
    }
}
