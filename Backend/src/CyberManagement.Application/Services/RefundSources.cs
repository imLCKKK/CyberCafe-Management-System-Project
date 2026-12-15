using System.Text.Json;
using CyberManagement.Application.DTOs.Orders;
using CyberManagement.Domain.Entities;

namespace CyberManagement.Application.Services;

public static class RefundSources
{
    public static string Capture(IEnumerable<OrderDetail> details) => JsonSerializer.Serialize(details
        .Select(d => new RefundSourceItemDto(d.OrderDetailId, d.UnitPrice * d.Quantity - d.DiscountAmount))
        .Where(d => d.Amount > 0).OrderBy(d => d.OrderDetailId).ToArray());

    public static RefundSourceItemDto[] Read(Payment refund)
    {
        if (refund.RefundSourceSnapshot is null)
            return refund.OrderDetailId is int id && id > 0 && refund.Amount > 0
                ? [new(id, refund.Amount)] : [];
        try
        {
            var items = JsonSerializer.Deserialize<RefundSourceItemDto[]>(refund.RefundSourceSnapshot);
            if (items is null || items.Length == 0 || items.Any(x => x is null || x.OrderDetailId <= 0 || x.Amount <= 0)
                || items.Select(x => x.OrderDetailId).Distinct().Count() != items.Length
                || items.Sum(x => x.Amount) != refund.Amount
                || (refund.OrderDetailId is int detailId && (items.Length != 1 || items[0].OrderDetailId != detailId))) return [];
            return items;
        }
        catch (JsonException) { return []; }
        catch (OverflowException) { return []; }
    }

    public static bool MatchCancelled(Order order, Payment refund, IReadOnlyList<RefundSourceItemDto> sources) =>
        sources.Count > 0 && sources.Sum(x => x.Amount) == refund.Amount && sources.All(item => order.Details.Any(d => d.OrderDetailId == item.OrderDetailId
            && d.Status == "Cancelled" && item.Amount == d.UnitPrice * d.Quantity - d.DiscountAmount));

    // Do not infer which lines a legacy aggregate partially refunded. Only an exact full
    // cancellation of the entire original payment can be proven without a snapshot.
    public static RefundSourceItemDto[] ForValidation(Order order, Payment original, Payment refund)
    {
        var sources = Read(refund);
        if (sources.Length != 0 || refund.RefundSourceSnapshot is not null || refund.OrderDetailId is not null) return sources;
        if (refund.ReplacementOfRefundId is not null || refund.Amount != original.Amount
            || order.Status is not ("Cancelled" or "Expired") || order.Details.Any(d => d.Status != "Cancelled")
            || (refund.OperationKey != $"OrderLateRefund:{order.OrderId}:{original.PaymentId}"
                && refund.OperationKey != $"OrderRefund:{order.OrderId}:All")) return [];
        var full = order.Details.Where(d => d.UnitPrice * d.Quantity - d.DiscountAmount > 0)
            .Select(d => new RefundSourceItemDto(d.OrderDetailId, d.UnitPrice * d.Quantity - d.DiscountAmount)).ToArray();
        return full.Sum(x => x.Amount) == original.Amount ? full : [];
    }
}
