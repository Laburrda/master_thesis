using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Shop.Domain.Models;

namespace Shop.Infrastructure.Persistence.Configurations
{
    public class OrderConfiguration : IEntityTypeConfiguration<Order>
    {
        public void Configure(EntityTypeBuilder<Order> builder)
        {
            builder.ToTable("orders");

            builder.HasKey(o => o.Id);

            builder.Property(o => o.Id)
                .HasColumnName("id")
                .ValueGeneratedNever();

            builder.Property(o => o.UserId)
                .HasColumnName("user_id")
                .IsRequired();

            builder.Property(o => o.ProductId)
                .HasColumnName("product_id")
                .IsRequired();

            builder.Property(o => o.Quantity)
                .HasColumnName("quantity")
                .IsRequired();

            builder.Property(o => o.Status)
                .HasColumnName("status")
                .HasConversion(
                v => DbEnumMapping.ToDb(v), 
                v => DbEnumMapping.OrderStatusFromDb(v))
                .IsRequired();

            builder.Property(o => o.RejectionReason)
                .HasColumnName("rejection_reason")
                .HasConversion(
                v => DbEnumMapping.ToDb(v),
                v => DbEnumMapping.RejectionReasonFromDb(v));

            builder.Property(o => o.IdempotencyKey)
                .HasColumnName("idempotency_key")
                .HasMaxLength(64)
                .IsRequired();

            builder.Property(o => o.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();

            builder.Property(o => o.ProcessedAt)
                .HasColumnName("processed_at");
        }
    }
}
