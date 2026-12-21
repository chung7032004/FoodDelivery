using ClosedXML.Excel;
using FoodDelivery.DTOs.Restaurant;

namespace FoodDelivery.Service.Implementations;

public static class RestaurantAnalyticsExcelBuilder
{
    private const string CurrencyFormat = "#,##0";
    private const string PercentFormat = "0.00\"%\"";

    public static byte[] Build(RestaurantRevenueDashboardDto report)
    {
        using var workbook = new XLWorkbook();

        BuildSummarySheet(workbook, report);
        BuildSeriesSheet(workbook, report);
        BuildTopProductsSheet(workbook, report);
        BuildPeakHoursSheet(workbook, report);
        BuildCancellationSheet(workbook, report);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void BuildSummarySheet(XLWorkbook workbook, RestaurantRevenueDashboardDto report)
    {
        var sheet = workbook.Worksheets.Add("TongQuan");
        var summary = report.Summary;

        sheet.Cell(1, 1).Value = "BÁO CÁO DOANH THU & LỢI NHUẬN NHÀ HÀNG";
        sheet.Range(1, 1, 1, 3).Merge();
        sheet.Cell(1, 1).Style.Font.Bold = true;
        sheet.Cell(1, 1).Style.Font.FontSize = 15;
        sheet.Cell(1, 1).Style.Font.FontColor = XLColor.FromHtml("#0369A1");

        sheet.Cell(2, 1).Value = "Nhà hàng:";
        sheet.Cell(2, 2).Value = report.RestaurantName;
        sheet.Cell(3, 1).Value = "Kỳ báo cáo:";
        sheet.Cell(3, 2).Value = $"{report.FromDate} đến {report.ToDate} ({TranslateGranularity(report.Granularity)})";
        sheet.Cell(4, 1).Value = "Thời điểm xuất:";
        sheet.Cell(4, 2).Value = report.GeneratedAtUtc.AddMinutes(report.TimezoneOffsetMinutes).ToString("dd/MM/yyyy HH:mm");
        sheet.Range(2, 1, 4, 1).Style.Font.Bold = true;

        var headerRow = 6;
        sheet.Cell(headerRow, 1).Value = "Chỉ số";
        sheet.Cell(headerRow, 2).Value = "Giá trị";
        sheet.Cell(headerRow, 3).Value = "Ghi chú / So với kỳ trước";
        StyleHeaderRow(sheet.Range(headerRow, 1, headerRow, 3));

        var rows = new (string Label, object Value, string? Format, string Note)[]
        {
            ("Doanh thu gộp tiền món (VND)", summary.GrossFoodRevenue, CurrencyFormat, "Tổng tiền món trước giảm giá"),
            ("Giảm giá voucher quán chịu (VND)", summary.RestaurantVoucherDiscount, CurrencyFormat, "Trừ trực tiếp vào doanh thu ròng"),
            ("Giảm giá voucher sàn trợ giá (VND)", summary.PlatformVoucherDiscount, CurrencyFormat, "Không trừ vào doanh thu quán"),
            ("Doanh thu ròng (VND)", summary.NetRevenue, CurrencyFormat, FormatGrowthNote(summary.NetRevenueGrowthPercent, summary.PreviousNetRevenue)),
            ("Tổng giá vốn hàng bán - COGS (VND)", summary.CostOfGoodsSold, CurrencyFormat, $"Độ phủ dữ liệu giá vốn: {summary.CostCoveragePercent:0.##}%"),
            ("Lợi nhuận gộp (VND)", summary.GrossProfit, CurrencyFormat, FormatGrowthNote(summary.GrossProfitGrowthPercent, summary.PreviousGrossProfit)),
            ("Biên lợi nhuận gộp (%)", summary.GrossMarginPercent, PercentFormat, "Lợi nhuận gộp / Doanh thu ròng"),
            ("Giá trị đơn trung bình - AOV (VND)", summary.AverageOrderValue, CurrencyFormat, "Doanh thu ròng / Đơn hoàn tất"),
            ("Tổng đơn hàng trong kỳ", summary.TotalOrders, "#,##0", $"Đang xử lý: {summary.InProgressOrders}"),
            ("Đơn hoàn tất", summary.CompletedOrders, "#,##0", FormatGrowthNote(summary.CompletedOrdersGrowthPercent, summary.PreviousCompletedOrders)),
            ("Đơn bị hủy", summary.CancelledOrders, "#,##0", $"Doanh thu ước tính mất: {summary.CancellationRatePercent:0.##}% đơn"),
            ("Tỷ lệ hủy đơn (%)", summary.CancellationRatePercent, PercentFormat, $"Thay đổi: {(summary.CancellationRateDeltaPercent >= 0 ? "+" : "")}{summary.CancellationRateDeltaPercent:0.##} điểm %"),
            ("Đơn thiếu dữ liệu giá vốn", summary.OrdersMissingCost, "#,##0", $"Đơn dùng giá vốn hiện tại (fallback): {summary.OrdersUsingFallbackCost}")
        };

        for (var i = 0; i < rows.Length; i++)
        {
            var r = headerRow + 1 + i;
            sheet.Cell(r, 1).Value = rows[i].Label;
            SetCellValue(sheet.Cell(r, 2), rows[i].Value, rows[i].Format);
            sheet.Cell(r, 3).Value = rows[i].Note;
            if (i % 2 == 1)
                sheet.Range(r, 1, r, 3).Style.Fill.BackgroundColor = XLColor.FromHtml("#F8FAFC");
        }

        if (report.PeakHourHighlight != null)
        {
            var peakStart = headerRow + rows.Length + 2;
            sheet.Cell(peakStart, 1).Value = "Tóm tắt khung giờ cao điểm";
            sheet.Cell(peakStart, 1).Style.Font.Bold = true;
            sheet.Cell(peakStart + 1, 1).Value = "Khung giờ đông đơn nhất";
            sheet.Cell(peakStart + 1, 2).Value = $"{report.PeakHourHighlight.BusiestHourLabel} ({report.PeakHourHighlight.BusiestHourOrders} đơn)";
            sheet.Cell(peakStart + 2, 1).Value = "Khung giờ doanh thu cao nhất";
            sheet.Cell(peakStart + 2, 2).Value = $"{report.PeakHourHighlight.TopRevenueHourLabel} ({report.PeakHourHighlight.TopRevenueHourAmount:#,##0} VND)";
            sheet.Cell(peakStart + 3, 1).Value = "Ngày đông đơn nhất trong tuần";
            sheet.Cell(peakStart + 3, 2).Value = $"{report.PeakHourHighlight.BusiestDayLabel} ({report.PeakHourHighlight.BusiestDayOrders} đơn)";
        }

        sheet.Column(1).Width = 38;
        sheet.Column(2).Width = 26;
        sheet.Column(3).Width = 44;
        sheet.SheetView.FreezeRows(headerRow);
    }

    private static void BuildSeriesSheet(XLWorkbook workbook, RestaurantRevenueDashboardDto report)
    {
        var sheet = workbook.Worksheets.Add("DoanhThuLoiNhuan");
        var headers = new[]
        {
            "Kỳ",
            "Từ ngày",
            "Đến ngày",
            "Tổng đơn",
            "Hoàn tất",
            "Bị hủy",
            "Tỷ lệ hủy (%)",
            "Doanh thu gộp (VND)",
            "Giảm giá quán (VND)",
            "Doanh thu ròng (VND)",
            "Giá vốn (VND)",
            "Lợi nhuận gộp (VND)",
            "Biên LN (%)"
        };

        for (var col = 0; col < headers.Length; col++)
            sheet.Cell(1, col + 1).Value = headers[col];
        StyleHeaderRow(sheet.Range(1, 1, 1, headers.Length));

        for (var i = 0; i < report.Series.Count; i++)
        {
            var point = report.Series[i];
            var r = i + 2;
            sheet.Cell(r, 1).Value = point.Label;
            sheet.Cell(r, 2).Value = point.PeriodStart.ToString("dd/MM/yyyy");
            sheet.Cell(r, 3).Value = point.PeriodEnd.ToString("dd/MM/yyyy");
            sheet.Cell(r, 4).Value = point.TotalOrders;
            sheet.Cell(r, 5).Value = point.CompletedOrders;
            sheet.Cell(r, 6).Value = point.CancelledOrders;
            SetCellValue(sheet.Cell(r, 7), point.CancellationRatePercent, PercentFormat);
            SetCellValue(sheet.Cell(r, 8), point.GrossFoodRevenue, CurrencyFormat);
            SetCellValue(sheet.Cell(r, 9), point.RestaurantVoucherDiscount, CurrencyFormat);
            SetCellValue(sheet.Cell(r, 10), point.NetRevenue, CurrencyFormat);
            SetCellValue(sheet.Cell(r, 11), point.CostOfGoodsSold, CurrencyFormat);
            SetCellValue(sheet.Cell(r, 12), point.GrossProfit, CurrencyFormat);
            SetCellValue(sheet.Cell(r, 13), point.GrossMarginPercent, PercentFormat);

            if (i % 2 == 1)
                sheet.Range(r, 1, r, headers.Length).Style.Fill.BackgroundColor = XLColor.FromHtml("#F8FAFC");
        }

        var widths = new[] { 18, 13, 13, 11, 11, 11, 14, 20, 19, 20, 18, 20, 13 };
        for (var c = 0; c < widths.Length; c++)
            sheet.Column(c + 1).Width = widths[c];
        sheet.SheetView.FreezeRows(1);
    }

    private static void BuildTopProductsSheet(XLWorkbook workbook, RestaurantRevenueDashboardDto report)
    {
        var sheet = workbook.Worksheets.Add("TopMonBanChay");
        var headers = new[]
        {
            "Hạng",
            "Tên món",
            "Danh mục",
            "SL bán",
            "Số đơn",
            "Doanh thu ròng (VND)",
            "Giá vốn (VND)",
            "Lợi nhuận gộp (VND)",
            "Biên LN (%)",
            "SL bị hủy",
            "Hết món",
            "Tỷ lệ ảnh hưởng hủy (%)"
        };

        for (var col = 0; col < headers.Length; col++)
            sheet.Cell(1, col + 1).Value = headers[col];
        StyleHeaderRow(sheet.Range(1, 1, 1, headers.Length));

        for (var i = 0; i < report.TopProducts.Count; i++)
        {
            var item = report.TopProducts[i];
            var r = i + 2;
            sheet.Cell(r, 1).Value = i + 1;
            sheet.Cell(r, 2).Value = item.ProductName;
            sheet.Cell(r, 3).Value = item.CategoryName;
            sheet.Cell(r, 4).Value = item.QuantitySold;
            sheet.Cell(r, 5).Value = item.OrderCount;
            SetCellValue(sheet.Cell(r, 6), item.NetRevenue, CurrencyFormat);
            SetCellValue(sheet.Cell(r, 7), item.CostOfGoodsSold, CurrencyFormat);
            SetCellValue(sheet.Cell(r, 8), item.GrossProfit, CurrencyFormat);
            SetCellValue(sheet.Cell(r, 9), item.GrossMarginPercent, PercentFormat);
            sheet.Cell(r, 10).Value = item.CancelledQuantity;
            sheet.Cell(r, 11).Value = item.RemovedOutOfStockCount;
            SetCellValue(sheet.Cell(r, 12), item.CancellationImpactRatePercent, PercentFormat);

            if (i % 2 == 1)
                sheet.Range(r, 1, r, headers.Length).Style.Fill.BackgroundColor = XLColor.FromHtml("#F8FAFC");
        }

        var widths = new[] { 8, 30, 20, 10, 10, 21, 18, 21, 13, 11, 11, 22 };
        for (var c = 0; c < widths.Length; c++)
            sheet.Column(c + 1).Width = widths[c];
        sheet.SheetView.FreezeRows(1);
    }

    private static void BuildPeakHoursSheet(XLWorkbook workbook, RestaurantRevenueDashboardDto report)
    {
        var sheet = workbook.Worksheets.Add("KhungGioCaoDiem");
        var headers = new[]
        {
            "Khung giờ",
            "Tổng đơn",
            "Đơn hoàn tất",
            "Đơn hủy",
            "Tỷ trọng đơn (%)",
            "Doanh thu ròng (VND)",
            "Lợi nhuận gộp (VND)"
        };

        for (var col = 0; col < headers.Length; col++)
            sheet.Cell(1, col + 1).Value = headers[col];
        StyleHeaderRow(sheet.Range(1, 1, 1, headers.Length));

        for (var i = 0; i < report.PeakHours.Count; i++)
        {
            var hour = report.PeakHours[i];
            var r = i + 2;
            sheet.Cell(r, 1).Value = hour.TimeSlotLabel;
            sheet.Cell(r, 2).Value = hour.TotalOrders;
            sheet.Cell(r, 3).Value = hour.CompletedOrders;
            sheet.Cell(r, 4).Value = hour.CancelledOrders;
            SetCellValue(sheet.Cell(r, 5), hour.ShareOfOrdersPercent, PercentFormat);
            SetCellValue(sheet.Cell(r, 6), hour.NetRevenue, CurrencyFormat);
            SetCellValue(sheet.Cell(r, 7), hour.GrossProfit, CurrencyFormat);

            if (i % 2 == 1)
                sheet.Range(r, 1, r, headers.Length).Style.Fill.BackgroundColor = XLColor.FromHtml("#F8FAFC");
        }

        var widths = new[] { 18, 12, 14, 12, 16, 22, 22 };
        for (var c = 0; c < widths.Length; c++)
            sheet.Column(c + 1).Width = widths[c];
        sheet.SheetView.FreezeRows(1);
    }

    private static void BuildCancellationSheet(XLWorkbook workbook, RestaurantRevenueDashboardDto report)
    {
        var sheet = workbook.Worksheets.Add("PhanTichHuyDon");
        var cancel = report.CancellationBreakdown;

        sheet.Cell(1, 1).Value = "PHÂN TÍCH ĐƠN HỦY";
        sheet.Cell(1, 1).Style.Font.Bold = true;
        sheet.Cell(1, 1).Style.Font.FontSize = 13;

        sheet.Cell(2, 1).Value = "Tổng số đơn bị hủy:";
        sheet.Cell(2, 2).Value = cancel.CancelledOrders;
        sheet.Cell(3, 1).Value = "Tỷ lệ hủy đơn (%):";
        SetCellValue(sheet.Cell(3, 2), cancel.CancellationRatePercent, PercentFormat);
        sheet.Cell(4, 1).Value = "Doanh thu ước tính bị mất (VND):";
        SetCellValue(sheet.Cell(4, 2), cancel.EstimatedLostRevenue, CurrencyFormat);
        sheet.Range(2, 1, 4, 1).Style.Font.Bold = true;

        sheet.Cell(6, 1).Value = "Nguồn hủy";
        sheet.Cell(6, 2).Value = "Số đơn";
        sheet.Cell(6, 3).Value = "Tỷ trọng (%)";
        StyleHeaderRow(sheet.Range(6, 1, 6, 3));

        var row = 7;
        foreach (var actor in cancel.ByActor)
        {
            sheet.Cell(row, 1).Value = actor.Label;
            sheet.Cell(row, 2).Value = actor.Count;
            SetCellValue(sheet.Cell(row, 3), actor.SharePercent, PercentFormat);
            row++;
        }

        row += 1;
        sheet.Cell(row, 1).Value = "Lý do hủy phổ biến";
        sheet.Cell(row, 2).Value = "Số đơn";
        sheet.Cell(row, 3).Value = "Tỷ trọng (%)";
        StyleHeaderRow(sheet.Range(row, 1, row, 3));
        row++;

        foreach (var reason in cancel.TopReasons)
        {
            sheet.Cell(row, 1).Value = reason.Reason;
            sheet.Cell(row, 2).Value = reason.Count;
            SetCellValue(sheet.Cell(row, 3), reason.SharePercent, PercentFormat);
            row++;
        }

        sheet.Column(1).Width = 42;
        sheet.Column(2).Width = 18;
        sheet.Column(3).Width = 16;
    }

    private static void StyleHeaderRow(IXLRange range)
    {
        range.Style.Font.Bold = true;
        range.Style.Font.FontColor = XLColor.White;
        range.Style.Fill.BackgroundColor = XLColor.FromHtml("#0284C7");
        range.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
    }

    private static void SetCellValue(IXLCell cell, object value, string? format)
    {
        switch (value)
        {
            case decimal d:
                cell.Value = d;
                break;
            case int i:
                cell.Value = i;
                break;
            default:
                cell.Value = value?.ToString() ?? string.Empty;
                break;
        }

        if (!string.IsNullOrEmpty(format))
            cell.Style.NumberFormat.Format = format;
    }

    private static string TranslateGranularity(string granularity) => granularity switch
    {
        "week" => "Theo tuần",
        "month" => "Theo tháng",
        _ => "Theo ngày"
    };

    private static string FormatGrowthNote(decimal? growthPercent, decimal previousValue)
    {
        if (!growthPercent.HasValue)
            return $"Kỳ trước: {previousValue:#,##0}";
        var sign = growthPercent.Value >= 0 ? "+" : string.Empty;
        return $"{sign}{growthPercent.Value:0.##}% so với kỳ trước ({previousValue:#,##0})";
    }
}
