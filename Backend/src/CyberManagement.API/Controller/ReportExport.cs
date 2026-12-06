using System.Globalization;
using System.Text;
using CyberManagement.Application.DTOs.Revenue;

namespace CyberManagement.API.Controller;

// Bản xuất CSV báo cáo doanh thu dùng chung RevenueReportDto với màn hình và biểu đồ.
internal static class ReportExport
{
    public static byte[] RenderCsvBytes(RevenueReportDto report) =>
        ToUtf8BomBytes(RenderCsv(report));

    private static byte[] ToUtf8BomBytes(string text)
    {
        var preamble = Encoding.UTF8.GetPreamble();
        var body = Encoding.UTF8.GetBytes(text);
        var result = new byte[preamble.Length + body.Length];
        preamble.CopyTo(result, 0);
        body.CopyTo(result, preamble.Length);
        return result;
    }

    public static string RenderCsv(RevenueReportDto report)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", new[]
        {
            "Ngày", "Tiền máy", "Đơn món sau hoàn", "Thu gộp dịch vụ",
            "Giảm giá voucher", "Hoàn tiền", "Doanh thu ròng", "Nạp ví thực nhận (không tính doanh thu)"
        }.Select(TextCell)));

        foreach (var day in report.Daily)
        {
            sb.AppendLine(string.Join(",",
            [
                TextCell(day.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                MoneyCell(day.GamingRevenue),
                MoneyCell(day.FoodRevenue),
                MoneyCell(day.CollectedAmount),
                MoneyCell(day.DiscountAmount),
                MoneyCell(day.RefundedAmount),
                MoneyCell(day.NetRevenue),
                MoneyCell(day.TopUpCollectedAmount)
            ]));
        }

        var gamingTotal = report.Sources.FirstOrDefault(x => x.Source == "Gaming")?.NetRevenue ?? 0m;
        var foodTotal = report.Sources.FirstOrDefault(x => x.Source == "Food")?.NetRevenue ?? 0m;
        sb.AppendLine(string.Join(",",
        [
            TextCell("TỔNG KỲ"),
            MoneyCell(gamingTotal),
            MoneyCell(foodTotal),
            MoneyCell(report.CollectedAmount),
            MoneyCell(report.DiscountAmount),
            MoneyCell(report.RefundedAmount),
            MoneyCell(report.NetRevenue),
            MoneyCell(report.TopUpCollectedAmount)
        ]));

        return sb.ToString();
    }

    private static string MoneyCell(decimal value) => value.ToString("0", CultureInfo.InvariantCulture);

    private static string TextCell(string? value)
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
