using PdfSharpCore;
using PdfSharpCore.Drawing;
using PdfSharpCore.Fonts;
using PdfSharpCore.Pdf;

namespace MiniInsurance.Services;

/// <summary>
/// Bộ dựng PDF thuần managed C# (PdfSharpCore 1.3.65, 0 MB native SkiaSharp) hỗ trợ đầy đủ Unicode tiếng Việt
/// qua DejaVu Sans trên Linux Docker và Arial/Segoe UI trên Windows — tối ưu cho Render Free 512MB.
/// </summary>
public sealed class InsurancePdfWriter : IDisposable
{
    private static readonly object FontLock = new();
    private static bool _fontResolverInitialized;

    public const string FontFamilyName = "InsViSans";

    private static readonly XColor Brand = XColor.FromArgb(0x0F, 0x76, 0x6E);
    private static readonly XColor Slate = XColor.FromArgb(0x47, 0x55, 0x69);
    private static readonly XColor Ink = XColor.FromArgb(0x0F, 0x17, 0x2A);
    private static readonly XColor Zebra = XColor.FromArgb(0xF8, 0xFA, 0xFC);
    private static readonly XColor Border = XColor.FromArgb(0xCB, 0xD5, 0xE1);
    private static readonly XColor SoftBg = XColor.FromArgb(0xF0, 0xFD, 0xFA);

    private readonly PdfDocument _doc;
    private readonly PageOrientation _orientation;
    private readonly string _topLabel;
    private readonly string _title;
    private readonly string _subtitle;
    private readonly IReadOnlyList<string> _metaRight;
    private readonly string _footerLeft;

    private const double Margin = 28;
    private const double FooterHeight = 24;

    private readonly List<PdfPage> _pages = new();
    private XGraphics? _gfx;
    private double _y;
    private double _pageWidth;
    private double _pageHeight;
    private double _contentWidth;
    private double _bottomLimit;

    private readonly XFont _fTop;
    private readonly XFont _fTitle;
    private readonly XFont _fSub;
    private readonly XFont _fMeta;
    private readonly XFont _fMetaBold;
    private readonly XFont _fSection;
    private readonly XFont _fKpiLabel;
    private readonly XFont _fKpiVal;
    private readonly XFont _fKpiSub;
    private readonly XFont _fTh;
    private readonly XFont _fTd;
    private readonly XFont _fTdItalic;
    private readonly XFont _fSigTitle;
    private readonly XFont _fSigSub;
    private readonly XFont _fFooter;

    private readonly XBrush _bBrand = new XSolidBrush(Brand);
    private readonly XBrush _bSlate = new XSolidBrush(Slate);
    private readonly XBrush _bInk = new XSolidBrush(Ink);
    private readonly XBrush _bWhite = XBrushes.White;
    private readonly XBrush _bZebra = new XSolidBrush(Zebra);
    private readonly XBrush _bSoftBg = new XSolidBrush(SoftBg);
    private readonly XPen _pBrand = new XPen(Brand, 1.3);
    private readonly XPen _pBorder = new XPen(Border, 0.5);
    private readonly XPen _pBoxBorder = new XPen(Border, 0.7);

    public InsurancePdfWriter(
        string topLabel,
        string title,
        string subtitle,
        IReadOnlyList<string> metaRight,
        string footerLeft,
        bool landscape = false)
    {
        EnsureFontResolver();
        _doc = new PdfDocument();
        _doc.Info.Title = title;
        _doc.Info.Author = "MiniInsurance Enterprise";
        _orientation = landscape ? PageOrientation.Landscape : PageOrientation.Portrait;
        _topLabel = topLabel;
        _title = title;
        _subtitle = subtitle;
        _metaRight = metaRight;
        _footerLeft = footerLeft;

        var opts = new XPdfFontOptions(PdfFontEncoding.Unicode);
        _fTop = new XFont(FontFamilyName, 8.0, XFontStyle.Bold, opts);
        _fTitle = new XFont(FontFamilyName, 12.0, XFontStyle.Bold, opts);
        _fSub = new XFont(FontFamilyName, 8.0, XFontStyle.Regular, opts);
        _fMeta = new XFont(FontFamilyName, 7.8, XFontStyle.Regular, opts);
        _fMetaBold = new XFont(FontFamilyName, 7.8, XFontStyle.Bold, opts);
        _fSection = new XFont(FontFamilyName, 9.5, XFontStyle.Bold, opts);
        _fKpiLabel = new XFont(FontFamilyName, 7.4, XFontStyle.Bold, opts);
        _fKpiVal = new XFont(FontFamilyName, 10.5, XFontStyle.Bold, opts);
        _fKpiSub = new XFont(FontFamilyName, 7.0, XFontStyle.Regular, opts);
        _fTh = new XFont(FontFamilyName, 7.5, XFontStyle.Bold, opts);
        _fTd = new XFont(FontFamilyName, 7.4, XFontStyle.Regular, opts);
        _fTdItalic = new XFont(FontFamilyName, 7.5, XFontStyle.Italic, opts);
        _fSigTitle = new XFont(FontFamilyName, 8.2, XFontStyle.Bold, opts);
        _fSigSub = new XFont(FontFamilyName, 7.2, XFontStyle.Italic, opts);
        _fFooter = new XFont(FontFamilyName, 7.3, XFontStyle.Regular, opts);

        StartNewPage();
    }

    public static void EnsureFontResolver()
    {
        if (_fontResolverInitialized) return;
        lock (FontLock)
        {
            if (_fontResolverInitialized) return;
            try
            {
                GlobalFontSettings.FontResolver = new SystemTrueTypeFontResolver();
            }
            catch (InvalidOperationException ex)
            {
                // Font resolver already locked by host process or sibling PdfSharpCore writer.
                Console.Error.WriteLine($"[MiniInsurance] InsurancePdfWriter.EnsureFontResolver: {ex.Message}");
            }
            _fontResolverInitialized = true;
        }
    }

    private void StartNewPage()
    {
        _gfx?.Dispose();
        var page = _doc.AddPage();
        page.Size = PageSize.A4;
        page.Orientation = _orientation;
        _pages.Add(page);

        _pageWidth = page.Width.Point;
        _pageHeight = page.Height.Point;
        _contentWidth = _pageWidth - 2 * Margin;
        _bottomLimit = _pageHeight - Margin - FooterHeight;

        _gfx = XGraphics.FromPdfPage(page);
        DrawHeader();
    }

    private void DrawHeader()
    {
        var g = _gfx!;
        double y = Margin;
        double rightWidth = 175;
        double leftWidth = _contentWidth - rightWidth - 10;

        g.DrawString(_topLabel, _fTop, _bBrand, new XRect(Margin, y, leftWidth, 12), XStringFormats.TopLeft);
        y += 12;

        foreach (var line in WrapText(g, _title, _fTitle, leftWidth, 2))
        {
            g.DrawString(line, _fTitle, _bBrand, new XRect(Margin, y, leftWidth, 15), XStringFormats.TopLeft);
            y += 14.5;
        }

        foreach (var line in WrapText(g, _subtitle, _fSub, leftWidth, 2))
        {
            g.DrawString(line, _fSub, _bSlate, new XRect(Margin, y, leftWidth, 11), XStringFormats.TopLeft);
            y += 11;
        }

        double ry = Margin;
        for (int i = 0; i < _metaRight.Count; i++)
        {
            var font = i == 0 ? _fMetaBold : _fMeta;
            var brush = i == 0 ? _bInk : _bSlate;
            g.DrawString(Truncate(g, _metaRight[i], font, rightWidth), font, brush,
                new XRect(Margin + _contentWidth - rightWidth, ry, rightWidth, 11), XStringFormats.TopRight);
            ry += 11.5;
        }

        double lineY = Math.Max(y, ry) + 5;
        g.DrawLine(_pBrand, Margin, lineY, Margin + _contentWidth, lineY);
        _y = lineY + 10;
    }

    public void AddSectionHeading(string text)
    {
        EnsureSpace(22);
        _gfx!.DrawString(text, _fSection, _bBrand, new XRect(Margin, _y, _contentWidth, 14), XStringFormats.TopLeft);
        _y += 16;
    }

    public void AddSpacer(double points) => _y += points;

    public void AddKpiRow(IReadOnlyList<(string Label, string Value, string Sub)> cards)
    {
        if (cards.Count == 0) return;
        const double cardHeight = 46;
        EnsureSpace(cardHeight + 6);

        double gap = 6;
        double cardW = (_contentWidth - gap * (cards.Count - 1)) / cards.Count;
        var g = _gfx!;

        for (int i = 0; i < cards.Count; i++)
        {
            double x = Margin + i * (cardW + gap);
            g.DrawRectangle(_pBoxBorder, _bSoftBg, new XRect(x, _y, cardW, cardHeight));

            var c = cards[i];
            g.DrawString(Truncate(g, c.Label, _fKpiLabel, cardW - 12), _fKpiLabel, _bSlate,
                new XRect(x + 6, _y + 5, cardW - 12, 11), XStringFormats.TopLeft);
            g.DrawString(Truncate(g, c.Value, _fKpiVal, cardW - 12), _fKpiVal, _bBrand,
                new XRect(x + 6, _y + 17, cardW - 12, 14), XStringFormats.TopLeft);
            g.DrawString(Truncate(g, c.Sub, _fKpiSub, cardW - 12), _fKpiSub, _bSlate,
                new XRect(x + 6, _y + 33, cardW - 12, 10), XStringFormats.TopLeft);
        }

        _y += cardHeight + 10;
    }

    public void AddInfoPairs(IReadOnlyList<(string Key1, string Val1, string Key2, string Val2)> rows)
    {
        var keyW = _contentWidth * 0.21;
        var valW = _contentWidth * 0.29;
        foreach (var r in rows)
        {
            var g = _gfx!;
            var v1Lines = WrapText(g, r.Val1, _fTd, valW - 8, 3);
            var v2Lines = WrapText(g, r.Val2, _fTd, valW - 8, 3);
            int maxLines = Math.Max(1, Math.Max(v1Lines.Count, v2Lines.Count));
            double h = maxLines * 10.0 + 7.0;
            if (_y + h > _bottomLimit) StartNewPage();
            g = _gfx!;

            void DrawCell(double x, double w, string k, IReadOnlyList<string> lines, bool isKey)
            {
                g.DrawRectangle(_pBorder, isKey ? _bZebra : _bWhite, new XRect(x, _y, w, h));
                if (isKey)
                {
                    g.DrawString(Truncate(g, k, _fTh, w - 8), _fTh, _bSlate, new XRect(x + 4, _y + 4, w - 8, 10), XStringFormats.TopLeft);
                }
                else
                {
                    double ty = _y + 3.5;
                    foreach (var ln in lines)
                    {
                        g.DrawString(ln, _fTd, _bInk, new XRect(x + 4, ty, w - 8, 10), XStringFormats.TopLeft);
                        ty += 10.0;
                    }
                }
            }

            DrawCell(Margin, keyW, r.Key1, [], true);
            DrawCell(Margin + keyW, valW, "", v1Lines, false);
            DrawCell(Margin + keyW + valW, keyW, r.Key2, [], true);
            DrawCell(Margin + keyW * 2 + valW, valW, "", v2Lines, false);
            _y += h;
        }
        _y += 8;
    }

    public void AddTable(IReadOnlyList<string> headers, float[] weights, IReadOnlyList<IReadOnlyList<string>> rows, string emptyText = "Chưa có dữ liệu.")
    {
        if (headers.Count == 0) return;
        double totalWeight = weights.Take(headers.Count).Sum(w => Math.Max(0.2f, w));
        double[] colWidths = new double[headers.Count];
        for (int i = 0; i < headers.Count; i++)
            colWidths[i] = _contentWidth * Math.Max(0.2f, i < weights.Length ? weights[i] : 1f) / totalWeight;

        void DrawTableHeader()
        {
            var g = _gfx!;
            var wrappedHeaders = new List<List<string>>(headers.Count);
            int maxLines = 1;
            for (int c = 0; c < headers.Count; c++)
            {
                var lines = WrapText(g, headers[c], _fTh, Math.Max(14, colWidths[c] - 6), 2);
                wrappedHeaders.Add(lines);
                if (lines.Count > maxLines) maxLines = lines.Count;
            }
            double hRow = maxLines * 10.0 + 7.0;
            if (_y + hRow > _bottomLimit) StartNewPage();
            g = _gfx!;

            double x = Margin;
            for (int c = 0; c < headers.Count; c++)
            {
                var rect = new XRect(x, _y, colWidths[c], hRow);
                g.DrawRectangle(_bBrand, rect);
                g.DrawRectangle(_pBorder, rect);
                double ty = _y + 3.5;
                foreach (var line in wrappedHeaders[c])
                {
                    g.DrawString(line, _fTh, _bWhite, new XRect(x + 3, ty, Math.Max(10, colWidths[c] - 6), 10.5), XStringFormats.TopLeft);
                    ty += 10.0;
                }
                x += colWidths[c];
            }
            _y += hRow;
        }

        DrawTableHeader();

        if (rows.Count == 0)
        {
            EnsureSpace(22);
            var rect = new XRect(Margin, _y, _contentWidth, 20);
            _gfx!.DrawRectangle(_pBorder, _bWhite, rect);
            _gfx!.DrawString(emptyText, _fTdItalic, _bSlate, rect, XStringFormats.Center);
            _y += 24;
            return;
        }

        for (int r = 0; r < rows.Count; r++)
        {
            var g = _gfx!;
            var vals = rows[r];
            var cellLines = new List<List<string>>(headers.Count);
            int maxLines = 1;
            for (int c = 0; c < headers.Count; c++)
            {
                var cellText = c < vals.Count ? (vals[c] ?? "") : "";
                var lines = WrapText(g, cellText, _fTd, Math.Max(14, colWidths[c] - 6), 3);
                cellLines.Add(lines);
                if (lines.Count > maxLines) maxLines = lines.Count;
            }

            double rowH = maxLines * 9.8 + 6.0;
            if (_y + rowH > _bottomLimit)
            {
                StartNewPage();
                DrawTableHeader();
                g = _gfx!;
            }

            var bg = r % 2 == 1 ? _bZebra : _bWhite;
            double x = Margin;
            for (int c = 0; c < headers.Count; c++)
            {
                var rect = new XRect(x, _y, colWidths[c], rowH);
                g.DrawRectangle(bg, rect);
                g.DrawLine(_pBorder, x, _y + rowH, x + colWidths[c], _y + rowH);
                double ty = _y + 3.0;
                foreach (var line in cellLines[c])
                {
                    g.DrawString(line, _fTd, _bInk, new XRect(x + 3, ty, Math.Max(10, colWidths[c] - 6), 10.0), XStringFormats.TopLeft);
                    ty += 9.8;
                }
                x += colWidths[c];
            }
            _y += rowH;
        }
        _y += 6;
    }

    public void AddSummaryBanner(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        var lines = WrapText(_gfx!, text, _fMetaBold, _contentWidth - 14, 4);
        double h = lines.Count * 11.5 + 10;
        EnsureSpace(h + 4);
        var g = _gfx!;
        g.DrawRectangle(_pBoxBorder, _bSoftBg, new XRect(Margin, _y, _contentWidth, h));
        double ty = _y + 5;
        foreach (var l in lines)
        {
            g.DrawString(l, _fMetaBold, _bBrand, new XRect(Margin + 7, ty, _contentWidth - 14, 11.5), XStringFormats.TopLeft);
            ty += 11.5;
        }
        _y += h + 8;
    }

    public void AddSignatureRow(string leftTitle, string midTitle, string rightTitle, string rightDateLine)
    {
        EnsureSpace(60);
        var g = _gfx!;
        double colW = _contentWidth / 3.0;
        var cols = new[]
        {
            (leftTitle, "(Ký, ghi rõ họ tên)"),
            (midTitle, "(Ký, ghi rõ họ tên)"),
            (rightTitle, rightDateLine)
        };

        for (int i = 0; i < 3; i++)
        {
            double x = Margin + i * colW;
            g.DrawString(cols[i].Item1, _fSigTitle, _bInk, new XRect(x, _y + 6, colW, 12), XStringFormats.TopCenter);
            g.DrawString(cols[i].Item2, _fSigSub, _bSlate, new XRect(x, _y + 19, colW, 11), XStringFormats.TopCenter);
        }
        _y += 56;
    }

    private void EnsureSpace(double needed)
    {
        if (_y + needed > _bottomLimit)
            StartNewPage();
    }

    public byte[] Finish()
    {
        _gfx?.Dispose();
        _gfx = null;

        int total = _pages.Count;
        for (int i = 0; i < total; i++)
        {
            var page = _pages[i];
            using var g = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);
            double pw = page.Width.Point;
            double ph = page.Height.Point;
            double fy = ph - Margin - 14;
            g.DrawLine(_pBorder, Margin, fy - 4, pw - Margin, fy - 4);
            g.DrawString(_footerLeft, _fFooter, _bSlate, new XRect(Margin, fy, pw - 2 * Margin - 90, 12), XStringFormats.TopLeft);
            g.DrawString($"Trang {i + 1} / {total}", _fFooter, _bSlate, new XRect(pw - Margin - 90, fy, 90, 12), XStringFormats.TopRight);
        }

        using var ms = new MemoryStream();
        _doc.Save(ms, false);
        return ms.ToArray();
    }

    public void Dispose()
    {
        _gfx?.Dispose();
        _doc.Dispose();
    }

    private static string Truncate(XGraphics g, string text, XFont font, double maxWidth)
    {
        if (string.IsNullOrEmpty(text)) return "";
        if (g.MeasureString(text, font).Width <= maxWidth) return text;
        int len = text.Length;
        while (len > 1 && g.MeasureString(text[..len] + "…", font).Width > maxWidth)
            len--;
        return len <= 1 ? text[..1] : text[..len] + "…";
    }

    private static List<string> WrapText(XGraphics g, string text, XFont font, double maxWidth, int maxLines)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(text))
        {
            result.Add("");
            return result;
        }
        var clean = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (g.MeasureString(clean, font).Width <= maxWidth)
        {
            result.Add(clean);
            return result;
        }

        var words = clean.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var cur = "";
        foreach (var w in words)
        {
            var candidate = cur.Length == 0 ? w : $"{cur} {w}";
            if (g.MeasureString(candidate, font).Width <= maxWidth)
            {
                cur = candidate;
            }
            else
            {
                if (cur.Length > 0)
                {
                    result.Add(cur);
                    if (result.Count >= maxLines)
                    {
                        result[^1] = Truncate(g, result[^1] + " " + w, font, maxWidth);
                        return result;
                    }
                    cur = g.MeasureString(w, font).Width <= maxWidth ? w : Truncate(g, w, font, maxWidth);
                }
                else
                {
                    result.Add(Truncate(g, w, font, maxWidth));
                    if (result.Count >= maxLines) return result;
                    cur = "";
                }
            }
        }
        if (cur.Length > 0 && result.Count < maxLines)
            result.Add(cur);
        return result.Count == 0 ? new List<string> { "" } : result;
    }

    private sealed class SystemTrueTypeFontResolver : IFontResolver
    {
        private readonly byte[] _regular;
        private readonly byte[] _bold;
        private readonly byte[] _italic;

        public string DefaultFontName => FontFamilyName;

        public SystemTrueTypeFontResolver()
        {
            _regular = LoadFirstFont(
                "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
                "/usr/share/fonts/truetype/liberation/LiberationSans-Regular.ttf",
                @"C:\Windows\Fonts\arial.ttf",
                @"C:\Windows\Fonts\segoeui.ttf",
                @"C:\Windows\Fonts\tahoma.ttf");

            _bold = LoadFirstFontOrNull(
                "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf",
                "/usr/share/fonts/truetype/liberation/LiberationSans-Bold.ttf",
                @"C:\Windows\Fonts\arialbd.ttf",
                @"C:\Windows\Fonts\segoeuib.ttf",
                @"C:\Windows\Fonts\tahomabd.ttf") ?? _regular;

            _italic = LoadFirstFontOrNull(
                "/usr/share/fonts/truetype/dejavu/DejaVuSans-Oblique.ttf",
                "/usr/share/fonts/truetype/liberation/LiberationSans-Italic.ttf",
                @"C:\Windows\Fonts\ariali.ttf",
                @"C:\Windows\Fonts\segoeuii.ttf") ?? _regular;
        }

        private static byte[] LoadFirstFont(params string[] paths) =>
            LoadFirstFontOrNull(paths)
            ?? throw new FileNotFoundException($"Không tìm thấy font TrueType Unicode tiếng Việt trong: {string.Join(", ", paths)}");

        private static byte[]? LoadFirstFontOrNull(params string[] paths)
        {
            foreach (var p in paths)
            {
                if (File.Exists(p)) return File.ReadAllBytes(p);
            }
            return null;
        }

        public byte[] GetFont(string faceName) => faceName switch
        {
            "ins-bold" => _bold,
            "ins-italic" => _italic,
            _ => _regular
        };

        public FontResolverInfo ResolveTypeface(string familyName, bool isBold, bool isItalic)
        {
            if (isBold) return new FontResolverInfo("ins-bold");
            if (isItalic) return new FontResolverInfo("ins-italic");
            return new FontResolverInfo("ins-regular");
        }
    }
}
