using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;
using System.Text.Unicode;
using CyberManagement.Application.DTOs.Invoices;

namespace CyberManagement.API.Controller;

// Bản in chỉ dùng snapshot của DTO đã kiểm tra quyền, không đọc lại giá món.
internal static partial class InvoicePrint
{
    public const string ContentPolicy = "default-src 'none'; style-src 'unsafe-inline'; frame-ancestors 'self'; base-uri 'none'; form-action 'none'";
    private static readonly HtmlEncoder SafeHtml = HtmlEncoder.Create(UnicodeRanges.All);

    internal sealed record DisplayLine(string Description, string? Detail, string? VoucherCode,
        int Quantity, decimal UnitPrice, decimal DiscountAmount, decimal Amount, decimal CancelledAmount);

    internal sealed record DisplayPayment(string Summary, IReadOnlyList<string> TimingLines);

    [GeneratedRegex(@"(\d{4}-\d{2}-\d{2} \d{2}:\d{2})\s*[–-]\s*(\d{4}-\d{2}-\d{2} \d{2}:\d{2})\s*UTC\b", RegexOptions.CultureInvariant)]
    private static partial Regex LegacyUtcRangeRegex();

    [GeneratedRegex(@"(\d{2}/\d{2}/\d{4} \d{2}:\d{2})\s*[–-]\s*(\d{2}/\d{2}/\d{4} \d{2}:\d{2})\s*UTC\+07:00\b", RegexOptions.CultureInvariant)]
    private static partial Regex VietnamRangeRegex();

    internal static string Money(decimal value) => value.ToString("N0", CultureInfo.GetCultureInfo("vi-VN")) + " đ";

    internal static string Time(DateTimeOffset? value) => value.HasValue
        ? value.Value.ToOffset(TimeSpan.FromHours(7)).ToString("dd/MM/yyyy HH:mm:ss 'UTC+07:00'", CultureInfo.InvariantCulture)
        : "Chưa có";

    internal static string IssuedTime(DateTimeOffset value) =>
        value.ToOffset(TimeSpan.FromHours(7)).ToString("dd/MM/yyyy HH:mm 'UTC+07:00'", CultureInfo.InvariantCulture);

    internal static string StatusLabel(string status) => status switch
    {
        "Pending" => "Còn phải thu",
        "Paid" => "Đã thanh toán",
        "Cancelled" => "Đã hủy",
        _ => status
    };

    internal static string PaymentStatusLabel(string status) => status switch
    {
        "Succeeded" => "Đã xác nhận",
        "Pending" => "Đang chờ xác nhận",
        "Failed" => "Thất bại",
        "Expired" => "Hết hạn",
        _ => status
    };

    internal static string SourceLabel(InvoiceDto invoice) =>
        invoice.OrderIds.Count > 0
            ? $"Đơn {string.Join(", ", invoice.OrderIds)}"
            : $"Phiên {invoice.GamingSessionId}";

    private static bool TryParseLineRangeVn(string description, out DateTime startVn, out DateTime endVn)
    {
        var vn = VietnamRangeRegex().Match(description);
        if (vn.Success
            && DateTime.TryParseExact(vn.Groups[1].Value, "dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out startVn)
            && DateTime.TryParseExact(vn.Groups[2].Value, "dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out endVn))
        {
            return true;
        }
        var utc = LegacyUtcRangeRegex().Match(description);
        if (utc.Success
            && DateTime.TryParseExact(utc.Groups[1].Value, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var sUtc)
            && DateTime.TryParseExact(utc.Groups[2].Value, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var eUtc))
        {
            startVn = sUtc.AddHours(7);
            endVn = eUtc.AddHours(7);
            return true;
        }
        startVn = default;
        endVn = default;
        return false;
    }

    private static string FormatRangeVn(DateTime startVn, DateTime endVn) =>
        startVn.Date == endVn.Date
            ? $"{startVn:HH:mm} – {endVn:HH:mm} {startVn:dd/MM/yyyy} UTC+07:00"
            : $"{startVn:dd/MM/yyyy HH:mm} – {endVn:dd/MM/yyyy HH:mm} UTC+07:00";

    internal static string NormalizeSessionLineDescription(string description)
    {
        var utc = LegacyUtcRangeRegex().Match(description);
        if (utc.Success && TryParseLineRangeVn(description, out var startVn, out var endVn))
        {
            return LegacyUtcRangeRegex().Replace(description, FormatRangeVn(startVn, endVn), 1);
        }
        return description;
    }

    // Gộp nhiều đợt quyết toán tiền giờ định kỳ của cùng phiên thành 1 dòng tổng hợp khi xem/in/xuất.
    internal static IReadOnlyList<DisplayLine> BuildDisplayLines(InvoiceDto invoice)
    {
        var gamingLines = invoice.Lines.Where(x => x.ItemType == "Gaming" || x.SessionChargeId.HasValue).ToList();
        if (gamingLines.Count <= 1)
        {
            return invoice.Lines.Select(line => new DisplayLine(
                line.ItemType == "Gaming" || line.SessionChargeId.HasValue
                    ? NormalizeSessionLineDescription(line.Description)
                    : line.Description,
                null,
                line.VoucherCode,
                line.Quantity,
                line.UnitPrice,
                line.DiscountAmount,
                line.Amount,
                line.CancelledAmount)).ToList();
        }

        DateTime? minStart = null;
        DateTime? maxEnd = null;
        foreach (var line in gamingLines)
        {
            if (TryParseLineRangeVn(line.Description, out var s, out var e))
            {
                if (minStart is null || s < minStart) minStart = s;
                if (maxEnd is null || e > maxEnd) maxEnd = e;
            }
        }

        var rangeText = minStart.HasValue && maxEnd.HasValue
            ? $"{FormatRangeVn(minStart.Value, maxEnd.Value)} · "
            : "";
        var totalSubtotal = gamingLines.Sum(x => x.Subtotal);
        var totalDiscount = gamingLines.Sum(x => x.DiscountAmount);
        var totalAmount = gamingLines.Sum(x => x.Amount);
        var totalCancelled = gamingLines.Sum(x => x.CancelledAmount);
        var sessionLabel = invoice.GamingSessionId.HasValue ? $"Tiền giờ phiên #{invoice.GamingSessionId}" : "Tiền giờ phiên chơi";

        var result = new List<DisplayLine>();
        var insertedSummary = false;
        foreach (var line in invoice.Lines)
        {
            if (line.ItemType == "Gaming" || line.SessionChargeId.HasValue)
            {
                if (!insertedSummary)
                {
                    result.Add(new DisplayLine(
                        sessionLabel,
                        $"{rangeText}Gộp {gamingLines.Count} đợt quyết toán định kỳ",
                        null,
                        1,
                        totalSubtotal,
                        totalDiscount,
                        totalAmount,
                        totalCancelled));
                    insertedSummary = true;
                }
                continue;
            }
            result.Add(new DisplayLine(line.Description, null, line.VoucherCode,
                line.Quantity, line.UnitPrice, line.DiscountAmount, line.Amount, line.CancelledAmount));
        }
        return result;
    }

    internal static IReadOnlyList<DisplayPayment> BuildDisplayPayments(InvoiceDto invoice)
    {
        var isSessionOnly = invoice.OrderIds.Count == 0 && invoice.GamingSessionId.HasValue;
        var periodicWallet = isSessionOnly
            ? invoice.Payments.Where(p => p.Type == "Payment" && p.Method == "Wallet" && p.Status == "Succeeded").ToList()
            : [];
        if (periodicWallet.Count <= 1)
        {
            return invoice.Payments.Select(payment => new DisplayPayment(
                $"#{payment.Id} · {(payment.Type == "Refund" ? "Hoàn" : "Thu")} {payment.Method} · {Money(payment.Amount)} · {PaymentStatusLabel(payment.Status)}",
                PaymentTimingLines(payment))).ToList();
        }

        var totalWallet = periodicWallet.Sum(x => x.Amount);
        var times = periodicWallet.Where(x => x.PaymentTime.HasValue).Select(x => x.PaymentTime!.Value).OrderBy(x => x).ToList();
        var timing = times.Count > 0
            ? new[] { $"Từ {Time(times[0])} đến {Time(times[^1])}" }
            : Array.Empty<string>();
        var result = new List<DisplayPayment>
        {
            new($"Thu Wallet · Gộp {periodicWallet.Count} đợt quyết toán ví · {Money(totalWallet)} · Đã xác nhận", timing)
        };
        foreach (var payment in invoice.Payments)
        {
            if (payment.Type == "Payment" && payment.Method == "Wallet" && payment.Status == "Succeeded") continue;
            result.Add(new DisplayPayment(
                $"#{payment.Id} · {(payment.Type == "Refund" ? "Hoàn" : "Thu")} {payment.Method} · {Money(payment.Amount)} · {PaymentStatusLabel(payment.Status)}",
                PaymentTimingLines(payment)));
        }
        return result;
    }

    internal static IReadOnlyList<string> PaymentTimingLines(InvoicePaymentDto payment)
    {
        if (payment.Status != "Succeeded") return [];
        var label = payment.PaymentTimeBasis == "Confirmation"
            ? "Ghi nhận theo thời điểm hệ thống xác nhận" : "Ghi nhận theo thời điểm nguồn";
        var lines = new List<string>
        {
            $"{label}: {Time(payment.PaymentTime)}",
            $"Hệ thống xác nhận: {Time(payment.ConfirmedAt)}"
        };
        if (payment.Method == "ZaloPay")
        {
            lines.Add(payment.ProviderOccurredAt.HasValue
                ? $"Thời điểm giao dịch từ nhà cung cấp: {Time(payment.ProviderOccurredAt)}"
                : "Chưa có thời điểm giao dịch từ nhà cung cấp.");
            if (payment.PaymentTimeBasis == "Confirmation")
                lines.Add("Mốc ghi nhận dùng thời điểm hệ thống xác nhận; không khẳng định thời điểm giao dịch thực tế.");
        }
        return lines;
    }

    public static string Render(InvoiceDto invoice)
    {
        static string H(string? value) => SafeHtml.Encode(value ?? "");
        var displayLines = BuildDisplayLines(invoice);
        var rows = string.Join("", displayLines.Select(line =>
        {
            var detail = string.IsNullOrWhiteSpace(line.Detail) ? "" : $"<small>{H(line.Detail)}</small>";
            var voucher = string.IsNullOrWhiteSpace(line.VoucherCode) ? "" : $"<small>Voucher {H(line.VoucherCode)}</small>";
            return $"<tr><td>{H(line.Description)}{detail}{voucher}</td><td>{line.Quantity}</td><td>{Money(line.UnitPrice)}</td><td>{Money(line.DiscountAmount)}</td><td>{Money(line.Amount)}</td><td>{Money(line.CancelledAmount)}</td></tr>";
        }));
        var displayPayments = BuildDisplayPayments(invoice);
        var paymentRows = string.Join("", displayPayments.Select(payment =>
        {
            var timing = string.Join("", payment.TimingLines.Select(line => $"<small>{H(line)}</small>"));
            return $"<li>{H(payment.Summary)}{timing}</li>";
        }));
        return $$"""
            <!doctype html><html lang="vi"><head><meta charset="utf-8"><title>Hóa đơn #{{invoice.Id}}</title>
            <style>@page{size:A4;margin:16mm}body{font:14px/1.5 Arial,sans-serif;color:#182026;margin:24px}h1{font-size:24px}small{display:block;color:#52606d}table{width:100%;border-collapse:collapse;margin:24px 0}th,td{padding:9px;border-bottom:1px solid #ccd2d8;text-align:right}th:first-child,td:first-child{text-align:left}.totals{margin-left:auto;max-width:400px}.totals p{display:flex;justify-content:space-between;gap:24px}footer{margin-top:32px;color:#52606d}@media print{body{margin:0} }</style></head>
            <body><header><strong>NEXORA CYBER</strong><h1>Hóa đơn #{{invoice.Id}}</h1><p>Khách hàng: {{H(invoice.CustomerName)}} · KH{{invoice.CustomerId}}</p><p>Phát hành: {{H(IssuedTime(invoice.IssuedAt))}} · {{H(invoice.IssuedBy)}}</p><p>Trạng thái: {{H(StatusLabel(invoice.Status))}} · {{H(SourceLabel(invoice))}}</p></header>
            <table><thead><tr><th>Nội dung</th><th>SL</th><th>Đơn giá</th><th>Giảm</th><th>Sau giảm</th><th>Đã hủy</th></tr></thead><tbody>{{rows}}</tbody></table>
            <section class="totals"><p>Trước giảm <strong>{{Money(invoice.Subtotal)}}</strong></p><p>Giảm giá <strong>{{Money(invoice.Discount)}}</strong></p><p>Giá trị lúc phát hành <strong>{{Money(invoice.GrossAmount)}}</strong></p><p>Giá trị đã hủy <strong>{{Money(invoice.CancelledAmount)}}</strong></p><p>Đã hoàn thành công <strong>{{Money(invoice.RefundAmount)}}</strong></p><p>Đã thu ròng <strong>{{Money(invoice.PaidAmount)}}</strong></p><p>Còn phải thu <strong>{{Money(invoice.AmountDue)}}</strong></p><p>Tiền dư / cần đối soát <strong>{{Money(invoice.OverpaidAmount)}}</strong></p></section>
            {{(displayPayments.Count > 0 ? "<section><h2>Giao dịch thu / hoàn</h2><ul>" + paymentRows + "</ul></section>" : "")}}
            <footer>Chứng từ thanh toán nội bộ. Giá và giảm giá được giữ theo thời điểm phát hành. Khoản hoàn đang chờ chưa được tính là đã hoàn.</footer></body></html>
            """;
    }
}
