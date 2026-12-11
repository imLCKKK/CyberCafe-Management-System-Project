using CyberManagement.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CyberManagement.Infrastructure.Persistence.Configurations;

public sealed class OrderCancellationRequestConfiguration : IEntityTypeConfiguration<OrderCancellationRequest>
{
    public void Configure(EntityTypeBuilder<OrderCancellationRequest> builder)
    {
        builder.ToTable("OrderCancellationRequests", t =>
        {
            t.HasCheckConstraint("CK_OrderCancellationRequests_Actor",
                "[ActorType] IN ('Staff','Customer') AND [ActorId] > 0");
            t.HasCheckConstraint("CK_OrderCancellationRequests_Status",
                "[Status] IN ('Pending','Approved','Rejected')");
            t.HasCheckConstraint("CK_OrderCancellationRequests_Reason",
                "LEN(LTRIM(RTRIM([Reason]))) > 0");
        });
        builder.HasKey(x => x.CancellationRequestId);
        builder.Property(x => x.ActorType).HasMaxLength(10).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(10).HasDefaultValue("Pending").IsRequired();
        builder.Property(x => x.Reason).HasMaxLength(250).IsRequired();
        builder.Property(x => x.ResolutionReason).HasMaxLength(250);

        // Một yêu cầu Pending mỗi dòng: chặn trùng ở tầng DB, không chỉ ở ứng dụng.
        builder.HasIndex(x => new { x.OrderId, x.Status }).HasFilter("[Status] = 'Pending'");

        builder.HasOne(x => x.Order).WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne(x => x.ResolvedByEmployee).WithMany().HasForeignKey(x => x.ResolvedByEmployeeId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
