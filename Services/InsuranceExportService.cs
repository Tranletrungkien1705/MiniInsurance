using ClosedXML.Excel;
using MiniInsurance.Models;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace MiniInsurance.Services;

public interface IInsuranceExportService
{
    byte[] BuildInsuranceWorkbook(IReadOnlyList<Policy> policies, IReadOnlyList<Claim> claims, IReadOnlyList<Insurer> insurers);
    byte[] BuildInsuranceSummaryPdf(IReadOnlyList<Policy> policies, IReadOnlyList<Claim> claims, IReadOnlyList<Insurer> insurers);
    byte[] BuildPolicyCertificatePdf(Policy policy);
    byte[] BuildClaimAssessmentPdf(Claim claim);
}

public sealed class InsuranceExportService : IInsuranceExportService
{
    private static readonly string PdfFont = OperatingSystem.IsLinux() ? "DejaVu Sans" : "Arial";
    private const string TealHex = "#0F766E";
    private const string TealSoftHex = "#F0FDFA";
    private const string SlateBorderHex = "#CBD5E1";
    private const string SlateMutedHex = "#475569";
    private const string SlateDarkHex = "#0F172A";

    static InsuranceExportService()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public byte[] BuildInsuranceWorkbook(IReadOnlyList<Policy> policies, IReadOnlyList<Claim> claims, IReadOnlyList<Insurer> insurers)
    {
        using var wb = new XLWorkbook();

        BuildPoliciesSheet(wb, policies);
        BuildClaimsSheet(wb, claims);
        BuildInsurersSheet(wb, insurers, policies);

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static void BuildPoliciesSheet(XLWorkbook wb, IReadOnlyList<Policy> policies)
    {
        var ws = wb.Worksheets.Add("HopDongBaoHiem_Policies");
        string[] headers =
        {
            "Mã HĐ", "Khách hàng", "SĐT", "Biển số xe", "Mẫu xe", "Năm SX",
            "Công ty bảo hiểm", "Loại hình bảo hiểm", "Số tiền bảo hiểm (VNĐ)",
            "Phí bảo hiểm (VNĐ)", "Đã thanh toán (VNĐ)", "Còn lại (VNĐ)",
            "Hiệu lực từ", "Hiệu lực đến", "Thẩm định", "Trạng thái", "Ghi chú"
        };
        double[] widths = { 18, 26, 14, 16, 28, 9, 26, 20, 22, 20, 20, 18, 14, 14, 16, 15, 38 };

        ApplyHeaderRow(ws, headers, widths);

        for (var i = 0; i < policies.Count; i++)
        {
            var r = i + 2;
            var p = policies[i];
            var remaining = Math.Max(0m, p.Premium - p.Paid);

            ws.Cell(r, 1).Value = p.Code;
            ws.Cell(r, 2).Value = p.CustomerName;
            ws.Cell(r, 3).Value = p.CustomerPhone ?? "";
            ws.Cell(r, 4).Value = p.VehiclePlate;
            ws.Cell(r, 5).Value = p.VehicleModel ?? "";
            ws.Cell(r, 6).Value = p.VehicleYear;
            ws.Cell(r, 7).Value = p.Insurer?.Name ?? "";
            ws.Cell(r, 8).Value = Ui.Type(p.Type);
            ws.Cell(r, 9).Value = p.SumInsured;
            ws.Cell(r, 10).Value = p.Premium;
            ws.Cell(r, 11).Value = p.Paid;
            ws.Cell(r, 12).Value = remaining;
            ws.Cell(r, 13).Value = p.StartDate;
            ws.Cell(r, 14).Value = p.EndDate;
            ws.Cell(r, 15).Value = UnderwritingText(p.UnderwritingStatus);
            ws.Cell(r, 16).Value = Ui.Status(p.Status).text;
            ws.Cell(r, 17).Value = p.Note ?? "";

            for (var c = 9; c <= 12; c++)
                ws.Cell(r, c).Style.NumberFormat.Format = "#,##0";

            ws.Cell(r, 13).Style.DateFormat.Format = "dd/MM/yyyy";
            ws.Cell(r, 14).Style.DateFormat.Format = "dd/MM/yyyy";
            ws.Cell(r, 6).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            StyleDataRow(ws, r, headers.Length, i % 2 == 1);
        }
    }

    private static void BuildClaimsSheet(XLWorkbook wb, IReadOnlyList<Claim> claims)
    {
        var ws = wb.Worksheets.Add("HoSoBoiThuong_Claims");
        string[] headers =
        {
            "Mã hồ sơ", "Mã HĐ", "Khách hàng", "Biển số xe", "Công ty bảo hiểm",
            "Ngày sự cố", "Mô tả tổn thất", "Tiền yêu cầu (VNĐ)", "Duyệt giám định (VNĐ)",
            "Giám định viên", "Ngày giám định", "Ghi chú giám định",
            "Trạng thái", "Số UNC chi trả", "Ngày chi trả"
        };
        double[] widths = { 16, 18, 24, 16, 24, 14, 36, 20, 20, 22, 16, 32, 16, 18, 16 };

        ApplyHeaderRow(ws, headers, widths);

        for (var i = 0; i < claims.Count; i++)
        {
            var r = i + 2;
            var c = claims[i];

            ws.Cell(r, 1).Value = c.Code;
            ws.Cell(r, 2).Value = c.Policy?.Code ?? "";
            ws.Cell(r, 3).Value = c.Policy?.CustomerName ?? "";
            ws.Cell(r, 4).Value = c.Policy?.VehiclePlate ?? "";
            ws.Cell(r, 5).Value = c.Policy?.Insurer?.Name ?? "";
            ws.Cell(r, 6).Value = c.IncidentDate;
            ws.Cell(r, 7).Value = c.Description;
            ws.Cell(r, 8).Value = c.ClaimAmount;
            if (c.AssessedAmount.HasValue)
            {
                ws.Cell(r, 9).Value = c.AssessedAmount.Value;
                ws.Cell(r, 9).Style.NumberFormat.Format = "#,##0";
            }
            else
            {
                ws.Cell(r, 9).Value = "";
            }
            ws.Cell(r, 10).Value = c.AssessedBy ?? "";
            if (c.AssessedAt.HasValue)
            {
                ws.Cell(r, 11).Value = c.AssessedAt.Value;
                ws.Cell(r, 11).Style.DateFormat.Format = "dd/MM/yyyy";
            }
            else
            {
                ws.Cell(r, 11).Value = "";
            }
            ws.Cell(r, 12).Value = c.AssessmentNote ?? "";
            ws.Cell(r, 13).Value = Ui.Claim(c.Status).text;
            ws.Cell(r, 14).Value = c.PayoutRefNo ?? "";
            if (c.PaidAt.HasValue)
            {
                ws.Cell(r, 15).Value = c.PaidAt.Value;
                ws.Cell(r, 15).Style.DateFormat.Format = "dd/MM/yyyy";
            }
            else
            {
                ws.Cell(r, 15).Value = "";
            }

            ws.Cell(r, 6).Style.DateFormat.Format = "dd/MM/yyyy";
            ws.Cell(r, 8).Style.NumberFormat.Format = "#,##0";
            StyleDataRow(ws, r, headers.Length, i % 2 == 1);
        }
    }

    private static void BuildInsurersSheet(XLWorkbook wb, IReadOnlyList<Insurer> insurers, IReadOnlyList<Policy> policies)
    {
        var ws = wb.Worksheets.Add("HangBaoHiem_Insurers");
        string[] headers = { "ID", "Mã hãng", "Tên công ty bảo hiểm", "Hotline cứu hộ", "Số lượng hợp đồng", "Tổng phí BH (VNĐ)" };
        double[] widths = { 10, 14, 34, 18, 20, 22 };

        ApplyHeaderRow(ws, headers, widths);

        var statsByInsurer = policies
            .GroupBy(p => p.InsurerId)
            .ToDictionary(g => g.Key, g => (Count: g.Count(), TotalPremium: g.Sum(x => x.Premium)));

        for (var i = 0; i < insurers.Count; i++)
        {
            var r = i + 2;
            var ins = insurers[i];
            statsByInsurer.TryGetValue(ins.Id, out var stat);

            ws.Cell(r, 1).Value = ins.Id;
            ws.Cell(r, 2).Value = ins.Code;
            ws.Cell(r, 3).Value = ins.Name;
            ws.Cell(r, 4).Value = ins.Hotline ?? "";
            ws.Cell(r, 5).Value = stat.Count;
            ws.Cell(r, 6).Value = stat.TotalPremium;

            ws.Cell(r, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            ws.Cell(r, 5).Style.NumberFormat.Format = "#,##0";
            ws.Cell(r, 6).Style.NumberFormat.Format = "#,##0";
            StyleDataRow(ws, r, headers.Length, i % 2 == 1);
        }
    }

    private static void ApplyHeaderRow(IXLWorksheet ws, string[] headers, double[] widths)
    {
        var teal = XLColor.FromHtml(TealHex);
        var borderColor = XLColor.FromHtml("#0D5C56");

        ws.Row(1).Height = 26;
        for (var col = 0; col < headers.Length; col++)
        {
            var cell = ws.Cell(1, col + 1);
            cell.Value = headers[col];
            cell.Style.Fill.BackgroundColor = teal;
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontSize = 10.5;
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
            cell.Style.Alignment.WrapText = true;
            cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            cell.Style.Border.OutsideBorderColor = borderColor;
            ws.Column(col + 1).Width = widths[col];
        }

        ws.SheetView.FreezeRows(1);
    }

    private static void StyleDataRow(IXLWorksheet ws, int row, int colCount, bool zebra)
    {
        var border = XLColor.FromHtml("#E2E8F0");
        var bg = XLColor.FromHtml("#F8FAFC");
        ws.Row(row).Height = 21;
        for (var c = 1; c <= colCount; c++)
        {
            var cell = ws.Cell(row, c);
            if (zebra)
                cell.Style.Fill.BackgroundColor = bg;
            cell.Style.Font.FontSize = 10;
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            cell.Style.Border.OutsideBorderColor = border;
        }
    }

    public byte[] BuildPolicyCertificatePdf(Policy policy)
    {
        var receipts = policy.Receipts.OrderBy(r => r.PaidAt).ToList();
        var remaining = Math.Max(0m, policy.Premium - policy.Paid);
        var insurerName = policy.Insurer?.Name ?? "—";
        var insurerCode = policy.Insurer?.Code ?? "—";
        var insurerHotline = policy.Insurer?.Hotline ?? "—";
        var statusText = Ui.Status(policy.Status).text;
        var uwText = UnderwritingText(policy.UnderwritingStatus);

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.MarginHorizontal(28);
                page.MarginVertical(24);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(x => x.FontFamily(PdfFont).FontSize(9.5f).FontColor(SlateDarkHex));

                page.Header().Column(col =>
                {
                    col.Item().Background(TealHex).Padding(14).Row(row =>
                    {
                        row.RelativeItem(3).Column(left =>
                        {
                            left.Item().Text("GIẤY CHỨNG NHẬN BẢO HIỂM XE CƠ GIỚI").FontSize(14.5f).Bold().FontColor(Colors.White);
                            left.Item().PaddingTop(2).Text("Hợp đồng Bảo hiểm & Xác nhận Thu phí — MiniInsurance").FontSize(9.5f).FontColor("#CCFBF1");
                        });
                        row.RelativeItem(2).AlignRight().Column(right =>
                        {
                            right.Item().AlignRight().Text($"Số HĐ: {policy.Code}").FontSize(11).Bold().FontColor(Colors.White);
                            right.Item().AlignRight().PaddingTop(2).Text($"Trạng thái: {statusText}").FontSize(9.5f).SemiBold().FontColor("#FEF3C7");
                        });
                    });
                });

                page.Content().PaddingVertical(12).Column(col =>
                {
                    col.Spacing(10);

                    col.Item().Text("1. THÔNG TIN CHỦ XE, PHƯƠNG TIỆN & DOANH NGHIỆP BẢO HIỂM").FontSize(10.5f).Bold().FontColor(TealHex);
                    col.Item().Border(0.75f).BorderColor(SlateBorderHex).Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(1.2f);
                            c.RelativeColumn(2f);
                            c.RelativeColumn(1.2f);
                            c.RelativeColumn(2f);
                        });

                        AddInfoPair(t, "Khách hàng / Chủ xe", policy.CustomerName, "Số điện thoại", policy.CustomerPhone ?? "—");
                        AddInfoPair(t, "Biển số / Mã tài sản", policy.VehiclePlate, "Mẫu xe / Tài sản", $"{policy.VehicleModel ?? "—"} ({policy.VehicleYear})");
                        AddInfoPair(t, "Hãng bảo hiểm", $"{insurerName} ({insurerCode})", "Hotline cứu hộ", insurerHotline);
                        AddInfoPair(t, "Loại hình bảo hiểm", Ui.Type(policy.Type), "Thẩm định (UW)", uwText);
                    });

                    col.Item().Text("2. GIÁ TRỊ BẢO HIỂM, PHÍ & THỜI HẠN HIỆU LỰC").FontSize(10.5f).Bold().FontColor(TealHex);
                    col.Item().Background(TealSoftHex).Border(0.75f).BorderColor("#99F6E4").Padding(10).Column(box =>
                    {
                        box.Spacing(6);
                        box.Item().Row(r =>
                        {
                            r.RelativeItem().Column(c =>
                            {
                                c.Item().Text("Số tiền bảo hiểm").FontSize(8.5f).FontColor(SlateMutedHex);
                                c.Item().Text(FmtMoney(policy.SumInsured)).FontSize(11).Bold();
                            });
                            r.RelativeItem().Column(c =>
                            {
                                c.Item().Text("Tổng phí bảo hiểm").FontSize(8.5f).FontColor(SlateMutedHex);
                                c.Item().Text(FmtMoney(policy.Premium)).FontSize(11).Bold().FontColor(TealHex);
                            });
                            r.RelativeItem().Column(c =>
                            {
                                c.Item().Text("Đã thanh toán").FontSize(8.5f).FontColor(SlateMutedHex);
                                c.Item().Text(FmtMoney(policy.Paid)).FontSize(11).Bold().FontColor("#059669");
                            });
                            r.RelativeItem().Column(c =>
                            {
                                c.Item().Text("Còn lại phải thu").FontSize(8.5f).FontColor(SlateMutedHex);
                                c.Item().Text(FmtMoney(remaining)).FontSize(11).Bold().FontColor(remaining > 0 ? "#D97706" : "#059669");
                            });
                        });

                        box.Item().PaddingTop(4).LineHorizontal(0.5f).LineColor("#99F6E4");
                        box.Item().Row(r =>
                        {
                            r.RelativeItem().Text(t =>
                            {
                                t.Span("Thời hạn hiệu lực: ").SemiBold();
                                t.Span($"Từ {policy.StartDate:dd/MM/yyyy} đến {policy.EndDate:dd/MM/yyyy}");
                            });
                            r.RelativeItem().AlignRight().Text(t =>
                            {
                                t.Span("Ngày cấp đơn: ").SemiBold();
                                t.Span($"{policy.CreatedAt:dd/MM/yyyy}");
                            });
                        });

                        if (!string.IsNullOrWhiteSpace(policy.UnderwrittenBy) || !string.IsNullOrWhiteSpace(policy.UnderwritingNote))
                        {
                            box.Item().Text(t =>
                            {
                                t.Span("Thông tin thẩm định: ").SemiBold();
                                t.Span($"{policy.UnderwrittenBy ?? "—"}");
                                if (policy.UnderwrittenAt.HasValue) t.Span($" ({policy.UnderwrittenAt.Value:dd/MM/yyyy HH:mm})");
                                if (!string.IsNullOrWhiteSpace(policy.UnderwritingNote)) t.Span($" — {policy.UnderwritingNote}");
                            });
                        }

                        if (!string.IsNullOrWhiteSpace(policy.Note))
                        {
                            box.Item().Text(t =>
                            {
                                t.Span("Ghi chú hợp đồng: ").SemiBold();
                                t.Span(policy.Note);
                            });
                        }
                    });

                    col.Item().Text($"3. LỊCH SỬ BIÊN LAI THU PHÍ ({receipts.Count})").FontSize(10.5f).Bold().FontColor(TealHex);
                    col.Item().Border(0.75f).BorderColor(SlateBorderHex).Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(36);
                            c.RelativeColumn(1.4f);
                            c.RelativeColumn(1.8f);
                            c.RelativeColumn(1.4f);
                        });

                        t.Header(h =>
                        {
                            AddTableHeaderCell(h.Cell(), "STT", center: true);
                            AddTableHeaderCell(h.Cell(), "Ngày thu phí");
                            AddTableHeaderCell(h.Cell(), "Hình thức thanh toán");
                            AddTableHeaderCell(h.Cell(), "Số tiền thu (VNĐ)", right: true);
                        });

                        if (receipts.Count == 0)
                        {
                            t.Cell().ColumnSpan(4).Padding(8).AlignCenter().Text("Chưa có biên lai thu phí được ghi nhận.").Italic().FontColor(SlateMutedHex);
                        }
                        else
                        {
                            for (var i = 0; i < receipts.Count; i++)
                            {
                                var rc = receipts[i];
                                var bg = i % 2 == 1 ? "#F8FAFC" : "#FFFFFF";
                                AddTableDataCell(t.Cell(), (i + 1).ToString(), bg, center: true);
                                AddTableDataCell(t.Cell(), rc.PaidAt.ToString("dd/MM/yyyy HH:mm"), bg);
                                AddTableDataCell(t.Cell(), rc.Method, bg);
                                AddTableDataCell(t.Cell(), FmtMoney(rc.Amount), bg, right: true, bold: true);
                            }
                        }
                    });

                    col.Item().PaddingTop(8).Text("4. XÁC NHẬN CỦA CÁC BÊN").FontSize(10.5f).Bold().FontColor(TealHex);
                    col.Item().Row(sig =>
                    {
                        sig.RelativeItem().Border(0.75f).BorderColor(SlateBorderHex).Padding(10).Column(left =>
                        {
                            left.Item().AlignCenter().Text("ĐẠI DIỆN ĐƠN VỊ CẤP ĐƠN / BẢO HIỂM").Bold().FontSize(9.5f);
                            left.Item().AlignCenter().Text("(Ký, ghi rõ họ tên & đóng dấu)").FontSize(8.5f).Italic().FontColor(SlateMutedHex);
                            left.Item().Height(48);
                            left.Item().AlignCenter().Text(policy.UnderwrittenBy ?? "Đại diện MiniInsurance").FontSize(9).SemiBold();
                        });
                        sig.ConstantItem(16);
                        sig.RelativeItem().Border(0.75f).BorderColor(SlateBorderHex).Padding(10).Column(right =>
                        {
                            right.Item().AlignCenter().Text("BÊN MUA BẢO HIỂM / CHỦ XE").Bold().FontSize(9.5f);
                            right.Item().AlignCenter().Text("(Ký & ghi rõ họ tên)").FontSize(8.5f).Italic().FontColor(SlateMutedHex);
                            right.Item().Height(48);
                            right.Item().AlignCenter().Text(policy.CustomerName).FontSize(9).SemiBold();
                        });
                    });
                });

                page.Footer().BorderTop(0.5f).BorderColor(SlateBorderHex).PaddingTop(6).Row(f =>
                {
                    f.RelativeItem().Text($"MiniInsurance • Xuất lúc {DateTime.Now:dd/MM/yyyy HH:mm}").FontSize(8).FontColor(SlateMutedHex);
                    f.RelativeItem().AlignRight().Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(8).FontColor(SlateMutedHex));
                        t.Span("Trang ");
                        t.CurrentPageNumber();
                        t.Span(" / ");
                        t.TotalPages();
                    });
                });
            });
        }).GeneratePdf();
    }

    public byte[] BuildClaimAssessmentPdf(Claim claim)
    {
        var p = claim.Policy;
        var insurerName = p?.Insurer?.Name ?? "—";
        var statusText = Ui.Claim(claim.Status).text;
        var diffText = claim.AssessedAmount.HasValue ? FmtMoney(claim.ClaimAmount - claim.AssessedAmount.Value) : "—";

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.MarginHorizontal(28);
                page.MarginVertical(24);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(x => x.FontFamily(PdfFont).FontSize(9.5f).FontColor(SlateDarkHex));

                page.Header().Column(col =>
                {
                    col.Item().Background(TealHex).Padding(14).Row(row =>
                    {
                        row.RelativeItem(3).Column(left =>
                        {
                            left.Item().Text("BIÊN BẢN GIÁM ĐỊNH & DUYỆT BỒI THƯỜNG BẢO HIỂM").FontSize(13.5f).Bold().FontColor(Colors.White);
                            left.Item().PaddingTop(2).Text("Hồ sơ Giám định Tổn thất & Giải quyết Quyền lợi — MiniInsurance").FontSize(9.5f).FontColor("#CCFBF1");
                        });
                        row.RelativeItem(2).AlignRight().Column(right =>
                        {
                            right.Item().AlignRight().Text($"Mã HSBT: {claim.Code}").FontSize(11).Bold().FontColor(Colors.White);
                            right.Item().AlignRight().PaddingTop(2).Text($"Trạng thái: {statusText}").FontSize(9.5f).SemiBold().FontColor("#FEF3C7");
                        });
                    });
                });

                page.Content().PaddingVertical(12).Column(col =>
                {
                    col.Spacing(10);

                    col.Item().Text("1. THÔNG TIN HỒ SƠ BỒI THƯỜNG & HỢP ĐỒNG LIÊN QUAN").FontSize(10.5f).Bold().FontColor(TealHex);
                    col.Item().Border(0.75f).BorderColor(SlateBorderHex).Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(1.2f);
                            c.RelativeColumn(2f);
                            c.RelativeColumn(1.2f);
                            c.RelativeColumn(2f);
                        });

                        AddInfoPair(t, "Số hồ sơ bồi thường", claim.Code, "Số hợp đồng BH", p?.Code ?? "—");
                        AddInfoPair(t, "Khách hàng / Chủ xe", p?.CustomerName ?? "—", "Số điện thoại", p?.CustomerPhone ?? "—");
                        AddInfoPair(t, "Biển số / Tài sản", p?.VehiclePlate ?? "—", "Mẫu xe", p != null ? $"{p.VehicleModel ?? "—"} ({p.VehicleYear})" : "—");
                        AddInfoPair(t, "Hãng bảo hiểm", insurerName, "Loại hình BH", p != null ? Ui.Type(p.Type) : "—");
                    });

                    col.Item().Text("2. DIỄN BIẾN SỰ CỐ & MÔ TẢ TỔN THẤT").FontSize(10.5f).Bold().FontColor(TealHex);
                    col.Item().Border(0.75f).BorderColor(SlateBorderHex).Padding(10).Column(box =>
                    {
                        box.Spacing(5);
                        box.Item().Row(r =>
                        {
                            r.RelativeItem().Text(t =>
                            {
                                t.Span("Ngày xảy ra sự cố: ").SemiBold();
                                t.Span($"{claim.IncidentDate:dd/MM/yyyy}");
                            });
                            r.RelativeItem().AlignRight().Text(t =>
                            {
                                t.Span("Ngày tiếp nhận hồ sơ: ").SemiBold();
                                t.Span($"{claim.CreatedAt:dd/MM/yyyy HH:mm}");
                            });
                        });
                        box.Item().LineHorizontal(0.5f).LineColor(SlateBorderHex);
                        box.Item().Text("Nội dung tổn thất:").SemiBold().FontColor(SlateMutedHex);
                        box.Item().Text(string.IsNullOrWhiteSpace(claim.Description) ? "—" : claim.Description);
                    });

                    col.Item().Text("3. KẾT QUẢ GIÁM ĐỊNH & ĐỀ XUẤT CHI TRẢ").FontSize(10.5f).Bold().FontColor(TealHex);
                    col.Item().Border(0.75f).BorderColor(SlateBorderHex).Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(2.2f);
                            c.RelativeColumn(1.5f);
                        });

                        t.Header(h =>
                        {
                            AddTableHeaderCell(h.Cell(), "Khoản mục đối chiếu");
                            AddTableHeaderCell(h.Cell(), "Giá trị", right: true);
                        });

                        AddTableDataCell(t.Cell(), "Số tiền khách hàng yêu cầu bồi thường", "#FFFFFF");
                        AddTableDataCell(t.Cell(), FmtMoney(claim.ClaimAmount), "#FFFFFF", right: true, bold: true);

                        AddTableDataCell(t.Cell(), "Số tiền giám định duyệt bồi thường", "#F8FAFC");
                        AddTableDataCell(
                            t.Cell(),
                            claim.AssessedAmount.HasValue ? FmtMoney(claim.AssessedAmount.Value) : "Chưa giám định",
                            "#F8FAFC",
                            right: true,
                            bold: true);

                        AddTableDataCell(t.Cell(), "Chênh lệch / Giảm trừ / Khấu trừ", "#FFFFFF");
                        AddTableDataCell(t.Cell(), diffText, "#FFFFFF", right: true);
                    });

                    col.Item().Background(TealSoftHex).Border(0.75f).BorderColor("#99F6E4").Padding(10).Column(box =>
                    {
                        box.Spacing(4);
                        box.Item().Row(r =>
                        {
                            r.RelativeItem().Text(t =>
                            {
                                t.Span("Giám định viên: ").SemiBold();
                                t.Span(claim.AssessedBy ?? "Chưa phân công");
                            });
                            r.RelativeItem().AlignRight().Text(t =>
                            {
                                t.Span("Thời điểm giám định: ").SemiBold();
                                t.Span(claim.AssessedAt.HasValue ? claim.AssessedAt.Value.ToString("dd/MM/yyyy HH:mm") : "—");
                            });
                        });
                        box.Item().Text(t =>
                        {
                            t.Span("Ghi chú / Kết luận giám định: ").SemiBold();
                            t.Span(string.IsNullOrWhiteSpace(claim.AssessmentNote) ? "—" : claim.AssessmentNote);
                        });
                        box.Item().PaddingTop(2).LineHorizontal(0.5f).LineColor("#99F6E4");
                        box.Item().Row(r =>
                        {
                            r.RelativeItem().Text(t =>
                            {
                                t.Span("Trạng thái chi trả: ").SemiBold();
                                t.Span(statusText);
                            });
                            r.RelativeItem().Text(t =>
                            {
                                t.Span("Số UNC: ").SemiBold();
                                t.Span(claim.PayoutRefNo ?? "Chưa phát hành");
                            });
                            r.RelativeItem().AlignRight().Text(t =>
                            {
                                t.Span("Ngày chi trả: ").SemiBold();
                                t.Span(claim.PaidAt.HasValue ? claim.PaidAt.Value.ToString("dd/MM/yyyy HH:mm") : "—");
                            });
                        });
                    });

                    col.Item().PaddingTop(8).Text("4. XÁC NHẬN BIÊN BẢN GIÁM ĐỊNH").FontSize(10.5f).Bold().FontColor(TealHex);
                    col.Item().Row(sig =>
                    {
                        sig.RelativeItem().Border(0.75f).BorderColor(SlateBorderHex).Padding(10).Column(left =>
                        {
                            left.Item().AlignCenter().Text("GIÁM ĐỊNH VIÊN").Bold().FontSize(9.5f);
                            left.Item().AlignCenter().Text("(Ký & ghi rõ họ tên)").FontSize(8.5f).Italic().FontColor(SlateMutedHex);
                            left.Item().Height(48);
                            left.Item().AlignCenter().Text(claim.AssessedBy ?? "Giám định viên").FontSize(9).SemiBold();
                        });
                        sig.ConstantItem(16);
                        sig.RelativeItem().Border(0.75f).BorderColor(SlateBorderHex).Padding(10).Column(right =>
                        {
                            right.Item().AlignCenter().Text("KHÁCH HÀNG / CHỦ XE").Bold().FontSize(9.5f);
                            right.Item().AlignCenter().Text("(Xác nhận kết quả giám định)").FontSize(8.5f).Italic().FontColor(SlateMutedHex);
                            right.Item().Height(48);
                            right.Item().AlignCenter().Text(p?.CustomerName ?? "Khách hàng").FontSize(9).SemiBold();
                        });
                    });
                });

                page.Footer().BorderTop(0.5f).BorderColor(SlateBorderHex).PaddingTop(6).Row(f =>
                {
                    f.RelativeItem().Text($"MiniInsurance • Xuất lúc {DateTime.Now:dd/MM/yyyy HH:mm}").FontSize(8).FontColor(SlateMutedHex);
                    f.RelativeItem().AlignRight().Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(8).FontColor(SlateMutedHex));
                        t.Span("Trang ");
                        t.CurrentPageNumber();
                        t.Span(" / ");
                        t.TotalPages();
                    });
                });
            });
        }).GeneratePdf();
    }

    public byte[] BuildInsuranceSummaryPdf(IReadOnlyList<Policy> policies, IReadOnlyList<Claim> claims, IReadOnlyList<Insurer> insurers)
    {
        var totalPremium = policies.Sum(p => p.Premium);
        var totalPaid = policies.Sum(p => p.Paid);
        var totalClaimRequested = claims.Sum(c => c.ClaimAmount);

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.MarginHorizontal(28);
                page.MarginVertical(24);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(x => x.FontFamily(PdfFont).FontSize(9.5f).FontColor(SlateDarkHex));

                page.Header().Column(col =>
                {
                    col.Item().Background(TealHex).Padding(14).Row(row =>
                    {
                        row.RelativeItem(3).Column(left =>
                        {
                            left.Item().Text("BÁO CÁO TỔNG HỢP BẢO HIỂM XE CƠ GIỚI").FontSize(14f).Bold().FontColor(Colors.White);
                            left.Item().PaddingTop(2).Text($"MiniInsurance • Hợp đồng: {policies.Count} • Bồi thường: {claims.Count} • Hãng BH: {insurers.Count}").FontSize(9f).FontColor("#CCFBF1");
                        });
                        row.RelativeItem(2).AlignRight().Column(right =>
                        {
                            right.Item().AlignRight().Text($"Tổng phí BH: {FmtMoney(totalPremium)}").FontSize(10.5f).Bold().FontColor(Colors.White);
                            right.Item().AlignRight().PaddingTop(2).Text($"Đã thu: {FmtMoney(totalPaid)}").FontSize(9f).SemiBold().FontColor("#FEF3C7");
                        });
                    });
                });

                page.Content().PaddingVertical(12).Column(col =>
                {
                    col.Spacing(10);

                    col.Item().Text($"1. DANH SÁCH HỢP ĐỒNG BẢO HIỂM ({policies.Count})").FontSize(10.5f).Bold().FontColor(TealHex);
                    col.Item().Border(0.75f).BorderColor(SlateBorderHex).Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(1.1f);
                            c.RelativeColumn(1.7f);
                            c.RelativeColumn(1.1f);
                            c.RelativeColumn(1.3f);
                            c.RelativeColumn(1.1f);
                        });
                        t.Header(h =>
                        {
                            AddTableHeaderCell(h.Cell(), "Mã HĐ");
                            AddTableHeaderCell(h.Cell(), "Khách hàng");
                            AddTableHeaderCell(h.Cell(), "Biển số");
                            AddTableHeaderCell(h.Cell(), "Phí BH", right: true);
                            AddTableHeaderCell(h.Cell(), "Trạng thái", center: true);
                        });

                        if (policies.Count == 0)
                        {
                            t.Cell().ColumnSpan(5).Padding(8).AlignCenter().Text("Chưa có hợp đồng bảo hiểm.").Italic().FontColor(SlateMutedHex);
                        }
                        else
                        {
                            for (var i = 0; i < Math.Min(policies.Count, 12); i++)
                            {
                                var p = policies[i];
                                var bg = i % 2 == 1 ? "#F8FAFC" : "#FFFFFF";
                                AddTableDataCell(t.Cell(), p.Code, bg, bold: true);
                                AddTableDataCell(t.Cell(), p.CustomerName, bg);
                                AddTableDataCell(t.Cell(), p.VehiclePlate, bg);
                                AddTableDataCell(t.Cell(), FmtMoney(p.Premium), bg, right: true);
                                AddTableDataCell(t.Cell(), Ui.Status(p.Status).text, bg, center: true);
                            }
                        }
                    });

                    col.Item().Text($"2. HỒ SƠ BỒI THƯỜNG ({claims.Count} · Yêu cầu: {FmtMoney(totalClaimRequested)})").FontSize(10.5f).Bold().FontColor(TealHex);
                    col.Item().Border(0.75f).BorderColor(SlateBorderHex).Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(1.1f);
                            c.RelativeColumn(2.1f);
                            c.RelativeColumn(1.3f);
                            c.RelativeColumn(1.2f);
                        });
                        t.Header(h =>
                        {
                            AddTableHeaderCell(h.Cell(), "Mã HSBT");
                            AddTableHeaderCell(h.Cell(), "Mô tả tổn thất");
                            AddTableHeaderCell(h.Cell(), "Yêu cầu bồi thường", right: true);
                            AddTableHeaderCell(h.Cell(), "Trạng thái", center: true);
                        });

                        if (claims.Count == 0)
                        {
                            t.Cell().ColumnSpan(4).Padding(8).AlignCenter().Text("Chưa có hồ sơ bồi thường.").Italic().FontColor(SlateMutedHex);
                        }
                        else
                        {
                            for (var i = 0; i < Math.Min(claims.Count, 10); i++)
                            {
                                var c = claims[i];
                                var bg = i % 2 == 1 ? "#F8FAFC" : "#FFFFFF";
                                AddTableDataCell(t.Cell(), c.Code, bg, bold: true);
                                AddTableDataCell(t.Cell(), c.Description, bg);
                                AddTableDataCell(t.Cell(), FmtMoney(c.ClaimAmount), bg, right: true);
                                AddTableDataCell(t.Cell(), Ui.Claim(c.Status).text, bg, center: true);
                            }
                        }
                    });
                });

                page.Footer().BorderTop(0.5f).BorderColor(SlateBorderHex).PaddingTop(6).Row(f =>
                {
                    f.RelativeItem().Text($"MiniInsurance • Xuất lúc {DateTime.Now:dd/MM/yyyy HH:mm}").FontSize(8).FontColor(SlateMutedHex);
                    f.RelativeItem().AlignRight().Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(8).FontColor(SlateMutedHex));
                        t.Span("Trang ");
                        t.CurrentPageNumber();
                        t.Span(" / ");
                        t.TotalPages();
                    });
                });
            });
        }).GeneratePdf();
    }

    private static void AddInfoPair(TableDescriptor table, string k1, string v1, string k2, string v2)
    {
        table.Cell().Background("#F8FAFC").Border(0.5f).BorderColor(SlateBorderHex).Padding(6).Text(k1).FontSize(8.5f).SemiBold().FontColor(SlateMutedHex);
        table.Cell().Border(0.5f).BorderColor(SlateBorderHex).Padding(6).Text(v1).FontSize(9.5f);
        table.Cell().Background("#F8FAFC").Border(0.5f).BorderColor(SlateBorderHex).Padding(6).Text(k2).FontSize(8.5f).SemiBold().FontColor(SlateMutedHex);
        table.Cell().Border(0.5f).BorderColor(SlateBorderHex).Padding(6).Text(v2).FontSize(9.5f);
    }

    private static void AddTableHeaderCell(IContainer cell, string text, bool right = false, bool center = false)
    {
        var styled = cell.Background(TealHex).Border(0.5f).BorderColor("#0D5C56").PaddingVertical(6).PaddingHorizontal(7);
        if (right) styled = styled.AlignRight();
        else if (center) styled = styled.AlignCenter();
        styled.Text(text).FontSize(9).Bold().FontColor(Colors.White);
    }

    private static void AddTableDataCell(IContainer cell, string text, string bgHex, bool right = false, bool center = false, bool bold = false)
    {
        var styled = cell.Background(bgHex).Border(0.5f).BorderColor(SlateBorderHex).PaddingVertical(5.5f).PaddingHorizontal(7);
        if (right) styled = styled.AlignRight();
        else if (center) styled = styled.AlignCenter();
        var t = styled.Text(text).FontSize(9);
        if (bold) t.Bold();
    }

    private static string UnderwritingText(UnderwritingStatus uw) => uw switch
    {
        UnderwritingStatus.Approved => "Đã duyệt TĐ",
        UnderwritingStatus.Rejected => "Từ chối TĐ",
        _ => "Chờ thẩm định"
    };

    private static string FmtMoney(decimal amount) => $"{amount:N0} VNĐ";
}
