using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CyberManagement.Application.DTOs.Invoices;

namespace CyberManagement.Application.Services;

// Chuẩn hóa và đối chiếu từ khóa tìm hóa đơn không phân biệt hoa/thường và dấu tiếng Việt.
public static class InvoiceSearch
{
    public static string Normalize(string value)
    {
        var decomposed = value.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            builder.Append(ch switch { 'đ' or 'Đ' => 'd', _ => char.ToLowerInvariant(ch) });
        }
        return Regex.Replace(builder.ToString(), "\\s+", " ").Trim();
    }

    public static bool Matches(InvoiceDto invoice, string normalizedTerm) =>
        Matches(
            invoice.Id,
            invoice.CustomerId,
            invoice.CustomerName,
            invoice.IssuedBy,
            invoice.OrderIds,
            invoice.GamingSessionId,
            invoice.Lines.Select(x => (x.Description, x.VoucherCode)),
            normalizedTerm);

    public static bool Matches(
        int invoiceId,
        int customerId,
        string? customerName,
        string? issuedBy,
        IEnumerable<int> orderIds,
        int? gamingSessionId,
        IEnumerable<(string Description, string? VoucherCode)> lines,
        string normalizedTerm)
    {
        if (string.IsNullOrEmpty(normalizedTerm)) return true;
        var haystack = new StringBuilder();
        haystack.Append('#').Append(invoiceId).Append(' ')
            .Append(invoiceId).Append(' ')
            .Append("KH").Append(customerId).Append(' ')
            .Append(customerName ?? $"KH{customerId}").Append(' ')
            .Append(issuedBy ?? "").Append(' ');
        foreach (var orderId in orderIds)
            haystack.Append("#GM").Append(orderId).Append(' ').Append(orderId).Append(' ');
        if (gamingSessionId is int sessionId)
            haystack.Append("#PC").Append(sessionId).Append(' ').Append(sessionId).Append(' ');
        foreach (var (description, voucherCode) in lines)
        {
            haystack.Append(description).Append(' ');
            if (!string.IsNullOrWhiteSpace(voucherCode))
                haystack.Append(voucherCode).Append(' ');
        }
        return Normalize(haystack.ToString()).Contains(normalizedTerm, StringComparison.Ordinal);
    }
}
