using System.ComponentModel.DataAnnotations;
using System.Globalization;
using CyberManagement.Application.DTOs.Orders;
using CyberManagement.Application.Exceptions;
using CyberManagement.Application.Interfaces.Repositories;
using CyberManagement.Application.Wallets;
using CyberManagement.Domain.Entities;

namespace CyberManagement.Application.Services;

public sealed class OrderWalletRefunds(IOrderRepository orders, IWalletLedgerWriter wallet, TimeProvider clock)
{
    // Caller owns the SQL transaction and saves the cancellation before invoking this method.
    // The returned payments identify new credits for the caller's after-commit notification.
    public async Task<IReadOnlyList<Payment>> RecordCancelledLinesAsync(int orderId, IReadOnlyCollection<int> detailIds,
        int employeeId, string reason, CancellationToken ct)
    {
        if (orderId <= 0 || detailIds.Count == 0 || detailIds.Any(id => id <= 0)
            || detailIds.Count != detailIds.Distinct().Count() || string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 250)
            throw new ValidationException("Dòng món hoặc lý do hoàn ví không hợp lệ.");

        var actor = new OrderActor("Staff", employeeId);
        await orders.AuthorizeAsync(actor, "order.cancel", ct);
        await orders.AuthorizeAsync(actor, "wallet.refund", ct);
        var customerId = await orders.FindCustomerIdAsync(orderId, null, ct);
        await wallet.LockCustomerAsync(customerId, ct);
        var order = await orders.LockAsync(orderId, ct) ?? throw new EntityNotFoundException("Không tìm thấy đơn hàng.");
        var lines = order.Details.Where(line => detailIds.Contains(line.OrderDetailId)).OrderBy(line => line.OrderDetailId).ToArray();
        if (order.CustomerId != customerId || order.PaymentMethod != "Wallet"
            || lines.Length != detailIds.Count || lines.Any(line => line.Status != "Cancelled"))
            throw new BusinessRuleException("Chỉ hoàn ví cho dòng đã hủy của đơn thanh toán bằng ví.");

        var payments = await orders.PaymentsAsync(orderId, ct);
        var original = payments.SingleOrDefault(row => row.Type == "Payment" && row.Status == "Succeeded");
        if (order.TotalAmount == 0 && original is null) return [];
        if (original is null || original.Method != "Wallet" || original.Amount != order.TotalAmount
            || original.WalletTransactionId is not int debitId)
            throw new BusinessRuleException("Không tìm thấy khoản thu ví gốc khớp đơn.");

        var ledger = await orders.LedgersAsync(orderId, ct);
        var debit = ledger.SingleOrDefault(row => row.TransactionId == debitId);
        if (debit is null || debit.CustomerId != customerId || debit.Kind != "Debit" || debit.Type != "OrderPayment"
            || debit.SourceType != "Order" || debit.SourceId != orderId.ToString(CultureInfo.InvariantCulture)
            || debit.Amount != -original.Amount)
            throw new BusinessRuleException("Ledger trừ ví không khớp khoản thu gốc.");

        var now = clock.GetUtcNow();
        var result = new List<Payment>();
        foreach (var line in lines)
        {
            var amount = line.UnitPrice * line.Quantity - line.DiscountAmount;
            if (amount == 0) continue;
            var source = line.OrderDetailId.ToString(CultureInfo.InvariantCulture);
            var key = $"OrderRefund:{orderId}:{source}";
            var existing = payments.Where(row => row.Type == "Refund" && row.OrderDetailId == line.OrderDetailId).ToArray();
            if (existing.Length > 0)
            {
                if (existing.Length == 1 && existing[0] is { Status: "Succeeded", Method: "Wallet" } refund
                    && refund.RefundOfPaymentId == original.PaymentId && refund.Amount == amount
                    && ledger.Any(row => row.TransactionId == refund.WalletTransactionId && row.CustomerId == customerId
                        && row.Kind == "Refund" && row.Type == "OrderRefund" && row.OriginalDebitId == debitId
                        && row.Amount == amount && row.SourceType == "OrderDetail" && row.SourceId == source))
                    continue;
                throw new BusinessRuleException("Dòng món đã có khoản hoàn cần đối soát.");
            }

            var credit = await wallet.RecordAsync(new WalletMutation(customerId, WalletMutationKind.Refund,
                amount, "OrderRefund", "OrderDetail", source, key, new WalletActor("Staff", employeeId),
                now, debitId, reason.Trim()), ct);
            if (credit.Replayed) throw new BusinessRuleException("Ledger hoàn ví thiếu khoản hoàn liên kết.");
            var payment = new Payment
            {
                OrderId = orderId, OrderDetailId = line.OrderDetailId, RefundOfPaymentId = original.PaymentId,
                WalletTransaction = credit.Entry, Type = "Refund", Method = "Wallet", Status = "Succeeded",
                Amount = amount, OperationKey = key, Reason = reason.Trim(), CreatedAt = now,
                ApprovedByEmployeeId = employeeId, ApprovedAtUtc = now, PaymentTime = now,
                ConfirmedAt = now, PaymentTimeBasis = "Confirmation"
            };
            orders.AddPayment(payment);
            result.Add(payment);
        }
        if (result.Count > 0) await orders.SaveAsync(ct);
        return result;
    }
}
