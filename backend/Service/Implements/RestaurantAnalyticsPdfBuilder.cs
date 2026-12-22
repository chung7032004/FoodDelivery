using System.Globalization;
using System.Text;
using FoodDelivery.DTOs.Restaurant;

namespace FoodDelivery.Service.Implementations;

/// <summary>
/// Zero-dependency, standards-compliant PDF 1.4 report builder for restaurant revenue & profit analytics.
/// Uses built-in Helvetica / Helvetica-Bold fonts with clean Vietnamese-to-ASCII transliteration so
/// output renders reliably on both Windows and minimal Linux Docker containers.
/// </summary>
public static class RestaurantAnalyticsPdfBuilder
{
    private const double PageWidth = 595.28;  // A4 width in pt
    private const double PageHeight = 841.89; // A4 height in pt
    private const double Margin = 40;
    private const double ContentWidth = PageWidth - Margin * 2;

    public static byte[] Build(RestaurantRevenueDashboardDto report)
    {
        var writer = new PdfDocumentWriter();
        writer.BeginPage();

        DrawHeaderBanner(writer, report);
        DrawKpiCards(writer, report);
        DrawSeriesTable(writer, report);
        DrawTopProductsTable(writer, report);
        DrawPeakHoursSection(writer, report);
        DrawCancellationSection(writer, report);

        writer.FinishCurrentPage();
        return writer.ToBytes();
    }

    private static void DrawHeaderBanner(PdfDocumentWriter w, RestaurantRevenueDashboardDto report)
    {
        w.DrawFilledRect(Margin, w.CursorY - 62, ContentWidth, 62, 0.01, 0.41, 0.63);
        w.DrawText(Margin + 14, w.CursorY - 22, 15, true, "BAO CAO DOANH THU & LOI NHUAN NHA HANG", 1, 1, 1);

        var granLabel = report.Granularity switch
        {
            "week" => "Theo tuan",
            "month" => "Theo thang",
            _ => "Theo ngay"
        };
        var localGenerated = report.GeneratedAtUtc.AddMinutes(report.TimezoneOffsetMinutes).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
        var subtitle = $"{report.RestaurantName}  |  Ky: {report.FromDate} -> {report.ToDate} ({granLabel})  |  Xuat luc: {localGenerated}";
        w.DrawText(Margin + 14, w.CursorY - 42, 9.5, false, Truncate(subtitle, 92), 0.88, 0.95, 1.0);

        w.CursorY -= 78;
    }

    private static void DrawKpiCards(PdfDocumentWriter w, RestaurantRevenueDashboardDto report)
    {
        var s = report.Summary;
        w.EnsureSpace(115);
        w.DrawSectionTitle("1. TONG QUAN HIEU QUA KINH DOANH");

        var cardWidth = (ContentWidth - 18) / 4.0;
        var cardHeight = 56.0;
        var yTop = w.CursorY;

        var cards = new (string Label, string Value, string Sub, double R, double G, double B)[]
        {
            ("DOANH THU RONG", FormatVnd(s.NetRevenue), FormatGrowth(s.NetRevenueGrowthPercent), 0.01, 0.52, 0.78),
            ("LOI NHUAN GOP", FormatVnd(s.GrossProfit), $"Bien LN: {s.GrossMarginPercent:0.0}%", 0.02, 0.59, 0.41),
            ("DON HOAN TAT", $"{s.CompletedOrders:#,##0} / {s.TotalOrders:#,##0}", $"AOV: {FormatVnd(s.AverageOrderValue)}", 0.31, 0.27, 0.90),
            ("TY LE HUY DON", $"{s.CancellationRatePercent:0.00}%", $"{s.CancelledOrders:#,##0} don huy", 0.88, 0.11, 0.28)
        };

        for (var i = 0; i < cards.Length; i++)
        {
            var x = Margin + i * (cardWidth + 6);
            w.DrawFilledRect(x, yTop - cardHeight, cardWidth, cardHeight, 0.97, 0.98, 0.99);
            w.DrawStrokeRect(x, yTop - cardHeight, cardWidth, cardHeight, 0.88, 0.91, 0.94);
            w.DrawFilledRect(x, yTop - 4, cardWidth, 4, cards[i].R, cards[i].G, cards[i].B);

            w.DrawText(x + 8, yTop - 18, 7.5, true, cards[i].Label, 0.39, 0.45, 0.55);
            w.DrawText(x + 8, yTop - 34, 11.5, true, cards[i].Value, 0.06, 0.09, 0.16);
            w.DrawText(x + 8, yTop - 47, 7.5, false, cards[i].Sub, cards[i].R, cards[i].G, cards[i].B);
        }

        w.CursorY -= cardHeight + 10;

        var detailLine = $"Doanh thu gop: {FormatVnd(s.GrossFoodRevenue)} | Giam gia quan: {FormatVnd(s.RestaurantVoucherDiscount)} | Gia von (COGS): {FormatVnd(s.CostOfGoodsSold)} | Do phu gia von: {s.CostCoveragePercent:0.0}%";
        w.DrawText(Margin, w.CursorY, 8.2, false, detailLine, 0.30, 0.37, 0.47);
        w.CursorY -= 18;
    }

    private static void DrawSeriesTable(PdfDocumentWriter w, RestaurantRevenueDashboardDto report)
    {
        w.EnsureSpace(70);
        w.DrawSectionTitle("2. CHI TIET DOANH THU RONG & LOI NHUAN GOP THEO KY");

        var cols = new (string Header, double Width, bool AlignRight)[]
        {
            ("Ky", 78, false),
            ("Hoan tat", 52, true),
            ("Huy", 40, true),
            ("DT Rong (VND)", 92, true),
            ("Gia von (VND)", 88, true),
            ("LN Gop (VND)", 92, true),
            ("Bien LN", 73.28, true)
        };

        DrawTableHeader(w, cols);

        if (report.Series.Count == 0)
        {
            w.DrawText(Margin + 6, w.CursorY - 12, 8.5, false, "Khong co du lieu trong khoang thoi gian da chon.", 0.45, 0.50, 0.58);
            w.CursorY -= 24;
            return;
        }

        for (var i = 0; i < report.Series.Count; i++)
        {
            if (w.CursorY < Margin + 36)
            {
                w.StartNewPage();
                DrawTableHeader(w, cols);
            }

            var p = report.Series[i];
            var values = new[]
            {
                Truncate(p.Label, 14),
                p.CompletedOrders.ToString("#,##0", CultureInfo.InvariantCulture),
                p.CancelledOrders.ToString("#,##0", CultureInfo.InvariantCulture),
                p.NetRevenue.ToString("#,##0", CultureInfo.InvariantCulture),
                p.CostOfGoodsSold.ToString("#,##0", CultureInfo.InvariantCulture),
                p.GrossProfit.ToString("#,##0", CultureInfo.InvariantCulture),
                $"{p.GrossMarginPercent:0.0}%"
            };
            DrawTableRow(w, cols, values, i % 2 == 1);
        }

        w.CursorY -= 14;
    }

    private static void DrawTopProductsTable(PdfDocumentWriter w, RestaurantRevenueDashboardDto report)
    {
        w.EnsureSpace(70);
        w.DrawSectionTitle("3. TOP MON BAN CHAY & ANH HUONG HUY DON");

        var cols = new (string Header, double Width, bool AlignRight)[]
        {
            ("#", 22, false),
            ("Ten mon", 148, false),
            ("SL ban", 44, true),
            ("DT Rong (VND)", 84, true),
            ("LN Gop (VND)", 84, true),
            ("Bien LN", 52, true),
            ("Huy/Het", 81.28, true)
        };

        DrawTableHeader(w, cols);

        if (report.TopProducts.Count == 0)
        {
            w.DrawText(Margin + 6, w.CursorY - 12, 8.5, false, "Chua co du lieu mon an trong ky.", 0.45, 0.50, 0.58);
            w.CursorY -= 24;
            return;
        }

        for (var i = 0; i < report.TopProducts.Count; i++)
        {
            if (w.CursorY < Margin + 36)
            {
                w.StartNewPage();
                DrawTableHeader(w, cols);
            }

            var item = report.TopProducts[i];
            var values = new[]
            {
                (i + 1).ToString(CultureInfo.InvariantCulture),
                Truncate(item.ProductName, 26),
                item.QuantitySold.ToString("#,##0", CultureInfo.InvariantCulture),
                item.NetRevenue.ToString("#,##0", CultureInfo.InvariantCulture),
                item.GrossProfit.ToString("#,##0", CultureInfo.InvariantCulture),
                $"{item.GrossMarginPercent:0.0}%",
                $"{item.CancelledQuantity + item.RemovedOutOfStockCount} ({item.CancellationImpactRatePercent:0.0}%)"
            };
            DrawTableRow(w, cols, values, i % 2 == 1);
        }

        w.CursorY -= 14;
    }

    private static void DrawPeakHoursSection(PdfDocumentWriter w, RestaurantRevenueDashboardDto report)
    {
        var activeHours = report.PeakHours
            .Where(h => h.TotalOrders > 0)
            .OrderByDescending(h => h.TotalOrders)
            .ThenByDescending(h => h.NetRevenue)
            .Take(8)
            .ToList();

        w.EnsureSpace(Math.Min(180, 48 + activeHours.Count * 16));
        w.DrawSectionTitle("4. KHUNG GIO CAO DIEM");

        if (report.PeakHourHighlight != null)
        {
            var hl = report.PeakHourHighlight;
            var text = $"Dong don nhat: {hl.BusiestHourLabel} ({hl.BusiestHourOrders} don)  |  Doanh thu cao nhat: {hl.TopRevenueHourLabel} ({FormatVnd(hl.TopRevenueHourAmount)})  |  Ngay cao diem: {hl.BusiestDayLabel} ({hl.BusiestDayOrders} don)";
            w.DrawText(Margin, w.CursorY - 2, 8.3, true, Truncate(text, 98), 0.01, 0.41, 0.63);
            w.CursorY -= 16;
        }

        if (activeHours.Count == 0)
        {
            w.DrawText(Margin + 6, w.CursorY - 10, 8.5, false, "Chua ghi nhan don hang de phan tich khung gio.", 0.45, 0.50, 0.58);
            w.CursorY -= 24;
            return;
        }

        var maxOrders = Math.Max(1, activeHours.Max(h => h.TotalOrders));
        foreach (var hour in activeHours)
        {
            if (w.CursorY < Margin + 24)
                w.StartNewPage();

            var y = w.CursorY;
            w.DrawText(Margin, y - 10, 8.2, false, hour.TimeSlotLabel, 0.15, 0.23, 0.35);

            var barX = Margin + 88;
            var maxBarWidth = 220.0;
            var barWidth = Math.Max(4, maxBarWidth * hour.TotalOrders / maxOrders);
            w.DrawFilledRect(barX, y - 12, maxBarWidth, 9, 0.93, 0.95, 0.97);
            w.DrawFilledRect(barX, y - 12, barWidth, 9, 0.05, 0.65, 0.91);

            var statText = $"{hour.TotalOrders} don ({hour.ShareOfOrdersPercent:0.0}%)  |  DT: {FormatVnd(hour.NetRevenue)}";
            w.DrawText(barX + maxBarWidth + 10, y - 10, 8.0, false, statText, 0.20, 0.28, 0.38);
            w.CursorY -= 16;
        }

        w.CursorY -= 10;
    }

    private static void DrawCancellationSection(PdfDocumentWriter w, RestaurantRevenueDashboardDto report)
    {
        var c = report.CancellationBreakdown;
        w.EnsureSpace(70);
        w.DrawSectionTitle("5. PHAN TICH TY LE HUY DON");

        var summaryLine = $"Tong don huy: {c.CancelledOrders}/{c.TotalOrders} ({c.CancellationRatePercent:0.00}%)  |  Doanh thu uoc tinh mat: {FormatVnd(c.EstimatedLostRevenue)}";
        w.DrawText(Margin, w.CursorY - 2, 8.5, true, summaryLine, 0.74, 0.08, 0.22);
        w.CursorY -= 16;

        if (c.ByActor.Count > 0)
        {
            var actorSummary = string.Join("  |  ", c.ByActor.Select(a => $"{a.Label}: {a.Count} ({a.SharePercent:0.0}%)"));
            w.DrawText(Margin, w.CursorY - 2, 8.2, false, "Nguon huy: " + Truncate(actorSummary, 88), 0.25, 0.32, 0.42);
            w.CursorY -= 14;
        }

        if (c.TopReasons.Count > 0)
        {
            w.DrawText(Margin, w.CursorY - 2, 8.2, true, "Ly do huy pho bien:", 0.20, 0.27, 0.37);
            w.CursorY -= 13;
            foreach (var reason in c.TopReasons.Take(5))
            {
                if (w.CursorY < Margin + 20)
                    w.StartNewPage();
                w.DrawText(Margin + 10, w.CursorY - 2, 8.0, false, $"- {Truncate(reason.Reason, 68)}: {reason.Count} don ({reason.SharePercent:0.0}%)", 0.30, 0.37, 0.47);
                w.CursorY -= 12;
            }
        }
    }

    private static void DrawTableHeader(PdfDocumentWriter w, (string Header, double Width, bool AlignRight)[] cols)
    {
        var y = w.CursorY;
        w.DrawFilledRect(Margin, y - 18, ContentWidth, 18, 0.01, 0.52, 0.78);
        var x = Margin;
        foreach (var col in cols)
        {
            if (col.AlignRight)
                w.DrawTextRight(x + col.Width - 5, y - 12.5, 8.0, true, col.Header, 1, 1, 1);
            else
                w.DrawText(x + 5, y - 12.5, 8.0, true, col.Header, 1, 1, 1);
            x += col.Width;
        }
        w.CursorY -= 18;
    }

    private static void DrawTableRow(
        PdfDocumentWriter w,
        (string Header, double Width, bool AlignRight)[] cols,
        string[] values,
        bool striped)
    {
        var y = w.CursorY;
        if (striped)
            w.DrawFilledRect(Margin, y - 16, ContentWidth, 16, 0.97, 0.98, 0.99);

        w.DrawLine(Margin, y - 16, Margin + ContentWidth, y - 16, 0.90, 0.92, 0.95);

        var x = Margin;
        for (var i = 0; i < cols.Length; i++)
        {
            if (cols[i].AlignRight)
                w.DrawTextRight(x + cols[i].Width - 5, y - 11.5, 7.8, false, values[i], 0.12, 0.16, 0.24);
            else
                w.DrawText(x + 5, y - 11.5, 7.8, false, values[i], 0.12, 0.16, 0.24);
            x += cols[i].Width;
        }
        w.CursorY -= 16;
    }

    private static string FormatVnd(decimal value) =>
        $"{value.ToString("#,##0", CultureInfo.InvariantCulture)} d";

    private static string FormatGrowth(decimal? growth)
    {
        if (!growth.HasValue) return "So voi ky truoc: --";
        var sign = growth.Value >= 0 ? "+" : string.Empty;
        return $"{sign}{growth.Value:0.0}% vs ky truoc";
    }

    private static string Truncate(string input, int maxLength)
    {
        if (string.IsNullOrEmpty(input) || input.Length <= maxLength)
            return input ?? string.Empty;
        return input[..(maxLength - 3)] + "...";
    }

    private sealed class PdfDocumentWriter
    {
        private readonly List<StringBuilder> _pages = new();
        private StringBuilder _current = new();
        public double CursorY { get; set; }

        public void BeginPage()
        {
            _current = new StringBuilder();
            CursorY = PageHeight - Margin;
        }

        public void FinishCurrentPage()
        {
            var pageNumber = _pages.Count + 1;
            DrawLine(Margin, 28, Margin + ContentWidth, 28, 0.88, 0.91, 0.94);
            DrawText(Margin, 16, 7.5, false, "EatRush Restaurant Analytics Report", 0.50, 0.56, 0.65);
            DrawTextRight(Margin + ContentWidth, 16, 7.5, false, $"Trang {pageNumber}", 0.50, 0.56, 0.65);
            _pages.Add(_current);
        }

        public void StartNewPage()
        {
            FinishCurrentPage();
            BeginPage();
        }

        public void EnsureSpace(double neededHeight)
        {
            if (CursorY - neededHeight < Margin + 24)
                StartNewPage();
        }

        public void DrawSectionTitle(string title)
        {
            DrawText(Margin, CursorY - 2, 10.5, true, title, 0.06, 0.09, 0.16);
            DrawLine(Margin, CursorY - 6, Margin + ContentWidth, CursorY - 6, 0.05, 0.65, 0.91);
            CursorY -= 16;
        }

        public void DrawFilledRect(double x, double y, double width, double height, double r, double g, double b)
        {
            _current.AppendFormat(
                CultureInfo.InvariantCulture,
                "q {0:0.###} {1:0.###} {2:0.###} rg {3:0.##} {4:0.##} {5:0.##} {6:0.##} re f Q\n",
                r, g, b, x, y, width, height);
        }

        public void DrawStrokeRect(double x, double y, double width, double height, double r, double g, double b)
        {
            _current.AppendFormat(
                CultureInfo.InvariantCulture,
                "q 0.5 w {0:0.###} {1:0.###} {2:0.###} RG {3:0.##} {4:0.##} {5:0.##} {6:0.##} re S Q\n",
                r, g, b, x, y, width, height);
        }

        public void DrawLine(double x1, double y1, double x2, double y2, double r, double g, double b)
        {
            _current.AppendFormat(
                CultureInfo.InvariantCulture,
                "q 0.6 w {0:0.###} {1:0.###} {2:0.###} RG {3:0.##} {4:0.##} m {5:0.##} {6:0.##} l S Q\n",
                r, g, b, x1, y1, x2, y2);
        }

        public void DrawText(double x, double y, double size, bool bold, string text, double r, double g, double b)
        {
            var safe = EscapePdfString(ToPdfSafeAscii(text));
            var font = bold ? "/F2" : "/F1";
            _current.AppendFormat(
                CultureInfo.InvariantCulture,
                "BT {0} {1:0.##} Tf {2:0.###} {3:0.###} {4:0.###} rg 1 0 0 1 {5:0.##} {6:0.##} Tm ({7}) Tj ET\n",
                font, size, r, g, b, x, y, safe);
        }

        public void DrawTextRight(double rightX, double y, double size, bool bold, string text, double r, double g, double b)
        {
            var ascii = ToPdfSafeAscii(text);
            var approxWidth = ascii.Length * size * (bold ? 0.54 : 0.50);
            DrawText(Math.Max(Margin, rightX - approxWidth), y, size, bold, ascii, r, g, b);
        }

        public byte[] ToBytes()
        {
            // Object numbering:
            // 1: Catalog
            // 2: Pages
            // 3: Font F1 (Helvetica)
            // 4: Font F2 (Helvetica-Bold)
            // For each page i (0-based):
            //   pageObj = 5 + i*2
            //   contentObj = 6 + i*2
            var objects = new List<byte[]>();

            objects.Add(Ascii("<< /Type /Catalog /Pages 2 0 R >>"));

            var kids = string.Join(" ", Enumerable.Range(0, _pages.Count).Select(i => $"{5 + i * 2} 0 R"));
            objects.Add(Ascii($"<< /Type /Pages /Kids [{kids}] /Count {_pages.Count} >>"));
            objects.Add(Ascii("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>"));
            objects.Add(Ascii("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>"));

            for (var i = 0; i < _pages.Count; i++)
            {
                var contentObjId = 6 + i * 2;
                objects.Add(Ascii(
                    $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {PageWidth.ToString("0.##", CultureInfo.InvariantCulture)} {PageHeight.ToString("0.##", CultureInfo.InvariantCulture)}] " +
                    $"/Resources << /Font << /F1 3 0 R /F2 4 0 R >> >> /Contents {contentObjId} 0 R >>"));

                var streamBytes = Encoding.ASCII.GetBytes(_pages[i].ToString());
                var header = Ascii($"<< /Length {streamBytes.Length} >>\nstream\n");
                var footer = Ascii("\nendstream");
                var combined = new byte[header.Length + streamBytes.Length + footer.Length];
                Buffer.BlockCopy(header, 0, combined, 0, header.Length);
                Buffer.BlockCopy(streamBytes, 0, combined, header.Length, streamBytes.Length);
                Buffer.BlockCopy(footer, 0, combined, header.Length + streamBytes.Length, footer.Length);
                objects.Add(combined);
            }

            using var output = new MemoryStream();
            void WriteBytes(byte[] data) => output.Write(data, 0, data.Length);

            WriteBytes(Ascii("%PDF-1.4\n%\xE2\xE3\xCF\xD3\n"));
            var offsets = new List<long>(objects.Count + 1) { 0 };

            for (var i = 0; i < objects.Count; i++)
            {
                offsets.Add(output.Position);
                WriteBytes(Ascii($"{i + 1} 0 obj\n"));
                WriteBytes(objects[i]);
                WriteBytes(Ascii("\nendobj\n"));
            }

            var xrefOffset = output.Position;
            WriteBytes(Ascii($"xref\n0 {objects.Count + 1}\n"));
            WriteBytes(Ascii("0000000000 65535 f \n"));
            for (var i = 1; i < offsets.Count; i++)
                WriteBytes(Ascii($"{offsets[i]:0000000000} 00000 n \n"));

            WriteBytes(Ascii($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xrefOffset}\n%%EOF"));
            return output.ToArray();
        }

        private static byte[] Ascii(string s) => Encoding.Latin1.GetBytes(s);

        private static string EscapePdfString(string value)
        {
            return value
                .Replace("\\", "\\\\", StringComparison.Ordinal)
                .Replace("(", "\\(", StringComparison.Ordinal)
                .Replace(")", "\\)", StringComparison.Ordinal);
        }

        private static string ToPdfSafeAscii(string input)
        {
            if (string.IsNullOrEmpty(input))
                return string.Empty;

            var normalized = input
                .Replace('đ', 'd')
                .Replace('Đ', 'D')
                .Normalize(NormalizationForm.FormD);

            var sb = new StringBuilder(normalized.Length);
            foreach (var ch in normalized)
            {
                var category = CharUnicodeInfo.GetUnicodeCategory(ch);
                if (category == UnicodeCategory.NonSpacingMark)
                    continue;

                if (ch >= 32 && ch <= 126)
                    sb.Append(ch);
                else if (ch == '\t' || ch == '\n' || ch == '\r')
                    sb.Append(' ');
            }
            return sb.ToString();
        }
    }
}
