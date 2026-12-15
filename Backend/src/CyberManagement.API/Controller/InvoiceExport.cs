using System.Globalization;
using System.Text;
using CyberManagement.Application.DTOs.Invoices;

namespace CyberManagement.API.Controller;

// Bản xuất TXT/CSV dùng chung InvoiceDto và quy ước định dạng với màn hình & bản in.
internal static class InvoiceExport
{
    public static byte[] RenderTextBytes(InvoiceDto invoice) =>
        ToUtf8BomBytes(RenderText(invoice));

    public static byte[] RenderCsvBytes(IReadOnlyList<InvoiceDto> invoices) =>
        ToUtf8BomBytes(RenderCsv(invoices));

    private static byte[] ToUtf8BomBytes(string text)
    {
        var preamble = Encoding.UTF8.GetPreamble();
        var body = Encoding.UTF8.GetBytes(text);
        var result = new byte[preamble.Length + body.Length];
        preamble.CopyTo(result, 0);
        body.CopyTo(result, preamble.Length);
        return result;
    }

    public static string RenderText(InvoiceDto invoice)
    {
        var lines = new List<string>
        {
            "NEXORA CYBER — HÓA ĐƠN THANH TOÁN NỘI BỘ",
            $"Mã hóa đơn: #{invoice.Id}",
            $"Khách hàng: {invoice.CustomerName} (KH{invoice.CustomerId})",
            $"Phát hành: {InvoicePrint.IssuedTime(invoice.IssuedAt)} · {invoice.IssuedBy}",
            $"Trạng thái: {InvoicePrint.StatusLabel(invoice.Status)}",
            $"Nguồn: {InvoicePrint.SourceLabel(invoice)}",
            "",
            "CHI TIẾT DÒNG SNAPSHOT"
        };

        foreach (var line in InvoicePrint.BuildDisplayLines(invoice))
        {
            var detail = string.IsNullOrWhiteSpace(line.Detail) ? "" : $" ({line.Detail})";
            var voucher = string.IsNullOrWhiteSpace(line.VoucherCode) ? "" : $" [Voucher {line.VoucherCode}]";
            lines.Add($"- {line.Description}{detail}{voucher} | SL: {line.Quantity} | Đơn giá: {InvoicePrint.Money(line.UnitPrice)} | Giảm: {InvoicePrint.Money(line.DiscountAmount)} | Sau giảm: {InvoicePrint.Money(line.Amount)} | Đã hủy: {InvoicePrint.Money(line.CancelledAmount)}");
        }

        lines.Add("");
        lines.Add("TỔNG HỢP");
        lines.Add($"Trước giảm: {InvoicePrint.Money(invoice.Subtotal)}");
        lines.Add($"Giảm giá: {InvoicePrint.Money(invoice.Discount)}");
        lines.Add($"Giá trị lúc phát hành: {InvoicePrint.Money(invoice.GrossAmount)}");
        lines.Add($"Giá trị đã hủy: {InvoicePrint.Money(invoice.CancelledAmount)}");
        lines.Add($"Đã hoàn thành công: {InvoicePrint.Money(invoice.RefundAmount)}");
        lines.Add($"Đã thu ròng: {InvoicePrint.Money(invoice.PaidAmount)}");
        lines.Add($"Còn phải thu: {InvoicePrint.Money(invoice.AmountDue)}");
        lines.Add($"Tiền dư / cần đối soát: {InvoicePrint.Money(invoice.OverpaidAmount)}");

        var displayPayments = InvoicePrint.BuildDisplayPayments(invoice);
        if (displayPayments.Count > 0)
        {
            lines.Add("");
            lines.Add("GIAO DỊCH THU / HOÀN");
            foreach (var payment in displayPayments)
            {
                lines.Add($"- {payment.Summary}");
                foreach (var timing in payment.TimingLines)
                {
                    lines.Add($"  {timing}");
                }
            }
        }

        lines.Add("");
        lines.Add("Chứng từ thanh toán nội bộ. Giá và giảm giá được giữ theo thời điểm phát hành. Khoản hoàn đang chờ chưa được tính là đã hoàn.");
        return string.Join("\r\n", lines);
    }

    public static string RenderCsv(IReadOnlyList<InvoiceDto> invoices)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", new[]
        {
            "Mã hóa đơn", "Phát hành (UTC+07:00)", "Loại nguồn", "Nguồn", "Mã khách hàng",
            "Khách hàng", "Người phát hành", "Trạng thái", "Trước giảm", "Giảm giá",
            "Giá trị lúc phát hành", "Giá trị đã hủy", "Đã hoàn thành công", "Đã thu ròng",
            "Còn phải thu", "Tiền dư / cần đối soát", "Mã voucher"
        }.Select(CsvCell)));

        foreach (var invoice in invoices)
        {
            var kind = invoice.OrderIds.Count > 0 ? "Đơn món" : "Tiền giờ";
            var vouchers = string.Join("; ", invoice.Lines
                .Select(x => x.VoucherCode)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.Ordinal));
            sb.AppendLine(string.Join(",", new[]
            {
                $"#{invoice.Id}",
                InvoicePrint.IssuedTime(invoice.IssuedAt),
                kind,
                InvoicePrint.SourceLabel(invoice),
                $"KH{invoice.CustomerId}",
                invoice.CustomerName,
                invoice.IssuedBy,
                InvoicePrint.StatusLabel(invoice.Status),
                MoneyCsv(invoice.Subtotal),
                MoneyCsv(invoice.Discount),
                MoneyCsv(invoice.GrossAmount),
                MoneyCsv(invoice.CancelledAmount),
                MoneyCsv(invoice.RefundAmount),
                MoneyCsv(invoice.PaidAmount),
                MoneyCsv(invoice.AmountDue),
                MoneyCsv(invoice.OverpaidAmount),
                vouchers
            }.Select(CsvCell)));
        }

        return sb.ToString();
    }

    private static string MoneyCsv(decimal value) => value.ToString("0", CultureInfo.InvariantCulture);

    private static string CsvCell(string? value)
    {
        var text = value ?? "";
        var trimmed = text.TrimStart();
        if ((text.Length > 0 && text[0] is '\t' or '\r' or '\n')
            || (trimmed.Length > 0 && trimmed[0] is '=' or '+' or '-' or '@'))
        {
            text = "'" + text;
        }
        return text.IndexOfAny([',', '"', '\r', '\n']) >= 0
            ? "\"" + text.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
            : text;
    }
}
