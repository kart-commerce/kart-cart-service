using Kart.Cart.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kart.Cart.Infrastructure.Persistence.Configurations;

/// <summary>database-design.md's <c>cart_outbox_events</c> table.</summary>
public sealed class OutboxEventConfiguration : IEntityTypeConfiguration<OutboxEvent>
{
    public void Configure(EntityTypeBuilder<OutboxEvent> builder)
    {
        builder.ToTable("cart_outbox_events", t => t.HasCheckConstraint(
            "ck_cart_outbox_events_event_type",
            $"event_type IN ('CartCheckedOut', '{OutboxEvent.CartMutated}')"));

        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).HasColumnName("outbox_id").ValueGeneratedNever();
        builder.Property(e => e.AggregateId).HasColumnName("aggregate_id");
        builder.Property(e => e.CartId).HasColumnName("cart_id");
        builder.Property(e => e.EventType).HasColumnName("event_type").IsRequired();
        builder.Property(e => e.Payload).HasColumnName("payload").HasColumnType("jsonb").IsRequired();
        builder.Property(e => e.OccurredAt).HasColumnName("occurred_at");
        builder.Property(e => e.PublishedAt).HasColumnName("published_at");
        builder.Property(e => e.ProjectedAt).HasColumnName("projected_at");
        builder.Property(e => e.CreatedBy).HasColumnName("created_by");
        builder.Property(e => e.UpdatedAt).HasColumnName("updated_at");
        builder.Property(e => e.UpdatedBy).HasColumnName("updated_by");

        builder.HasOne<Domain.Entities.Cart>().WithMany().HasForeignKey(e => e.CartId).OnDelete(DeleteBehavior.Cascade);

        // Two independent partial indexes over the same column need distinguishing index
        // *names* passed directly to HasIndex, since EF Core otherwise treats two
        // HasIndex(e => e.Id) calls as configuring the same index and silently drops the first
        // (kart-user-service precedent).
        builder.HasIndex(e => e.Id, "idx_cart_outbox_unpublished").HasFilter("published_at IS NULL");
        builder.HasIndex(e => e.Id, "idx_cart_outbox_unprojected").HasFilter("projected_at IS NULL");
    }
}
