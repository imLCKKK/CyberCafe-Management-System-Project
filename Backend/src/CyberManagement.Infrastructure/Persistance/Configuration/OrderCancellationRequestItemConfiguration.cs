using CyberManagement.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CyberManagement.Infrastructure.Persistence.Configurations;

public sealed class OrderCancellationRequestItemConfiguration : IEntityTypeConfiguration<OrderCancellationRequestItem>
{
    public void Configure(EntityTypeBuilder<OrderCancellationRequestItem> builder)
    {
        builder.ToTable("OrderCancellationRequestItems", t =>
            t.HasCheckConstraint("CK_OrderCancellationRequestItems_Values", "[OrderDetailId] > 0"));
        builder.HasKey(x => x.CancellationRequestItemId);
        // Một yêu cầu hủy có nhiều dòng món; chỉ mỗi dòng món xuất hiện một lần trong yêu cầu.
        builder.HasIndex(x => new { x.CancellationRequestId, x.OrderDetailId }).IsUnique();
        builder.HasIndex(x => x.OrderDetailId);

        builder.HasOne(x => x.CancellationRequest).WithMany(x => x.Items)
            .HasForeignKey(x => x.CancellationRequestId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(x => x.OrderDetail).WithMany().HasForeignKey(x => x.OrderDetailId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
