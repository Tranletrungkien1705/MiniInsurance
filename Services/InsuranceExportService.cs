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
    byte[] BuildCommissionLossRatioWorkbook(CommissionLossRatioReportDto report);
    byte[] BuildCommissionLossRatioPdf(CommissionLossRatioReportDto report);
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
            "Mã HĐ", "Phân loại", "Khách hàng", "SĐT", "Biển số xe", "Mẫu xe", "Năm SX",
            "Công ty bảo hiểm", "Loại hình bảo hiểm", "Số tiền bảo hiểm (VNĐ)",
            "Phí bảo hiểm (VNĐ)", "Đã thanh toán (VNĐ)", "Còn lại (VNĐ)",
            "Hiệu lực từ", "Hiệu lực đến", "Ngân hàng thụ hưởng", "Thẩm định", "Trạng thái", "Ghi chú"
        };
        double[] widths = { 18, 18, 26, 14, 16, 28, 9, 26, 20, 22, 20, 20, 18, 14, 14, 22, 16, 15, 38 };

        ApplyHeaderRow(ws, headers, widths);

        for (var i = 0; i < policies.Count; i++)
        {
            var r = i + 2;
            var p = policies[i];
            var remaining = p.Status == PolicyStatus.Cancelled ? 0m : Math.Max(0m, p.Premium - p.Paid);

            ws.Cell(r, 1).Value = p.Code;
            ws.Cell(r, 2).Value = Ui.Category(p.ProductCategory);
            ws.Cell(r, 3).Value = p.CustomerName;
            ws.Cell(r, 4).Value = p.CustomerPhone ?? "";
            ws.Cell(r, 5).Value = p.VehiclePlate;
            ws.Cell(r, 6).Value = p.VehicleModel ?? "";
            ws.Cell(r, 7).Value = p.VehicleYear;
            ws.Cell(r, 8).Value = p.Insurer?.Name ?? "";
            ws.Cell(r, 9).Value = Ui.Type(p.Type);
            ws.Cell(r, 10).Value = p.SumInsured;
            ws.Cell(r, 11).Value = p.Premium;
            ws.Cell(r, 12).Value = p.Paid;
            ws.Cell(r, 13).Value = remaining;
            ws.Cell(r, 14).Value = p.StartDate;
            ws.Cell(r, 15).Value = p.EndDate;
            ws.Cell(r, 16).Value = p.LienholderBank ?? "";
            ws.Cell(r, 17).Value = UnderwritingText(p.UnderwritingStatus);
            ws.Cell(r, 18).Value = Ui.Status(p.Status).text;
            ws.Cell(r, 19).Value = p.Note ?? "";

            for (var c = 10; c <= 13; c++)
                ws.Cell(r, c).Style.NumberFormat.Format = "#,##0";

            ws.Cell(r, 14).Style.DateFormat.Format = "dd/MM/yyyy";
            ws.Cell(r, 15).Style.DateFormat.Format = "dd/MM/yyyy";
            ws.Cell(r, 7).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            StyleDataRow(ws, r, headers.Length, i % 2 == 1);
        }
    }

    private static void BuildClaimsSheet(XLWorkbook wb, IReadOnlyList<Claim> claims)
    {
        var ws = wb.Worksheets.Add("HoSoBoiThuong_Claims");
        string[] headers =
        {
            "Mã hồ sơ", "Mã HĐ", "Khách hàng", "Biển số xe", "Công ty bảo hiểm",
            "Ngày sự cố", "Mô tả tổn thất", "Gara sửa chữa", "Tiền yêu cầu (VNĐ)", "Duyệt ròng (VNĐ)",
            "Giám định viên", "Cấp duyệt", "Ghi chú giám định",
            "Trạng thái", "Số UNC chi trả", "Ngày chi trả"
        };
        double[] widths = { 16, 18, 24, 16, 24, 14, 34, 22, 20, 20, 20, 12, 30, 18, 18, 16 };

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
            ws.Cell(r, 8).Value = c.GarageName ?? "";
            ws.Cell(r, 9).Value = c.ClaimAmount;
            var approvedVal = c.NetApprovedAmount ?? c.AssessedAmount;
            if (approvedVal.HasValue)
            {
                ws.Cell(r, 10).Value = approvedVal.Value;
                ws.Cell(r, 10).Style.NumberFormat.Format = "#,##0";
            }
            else
            {
                ws.Cell(r, 10).Value = "";
            }
            ws.Cell(r, 11).Value = c.AssessedBy ?? c.SurveyorName ?? "";
            ws.Cell(r, 12).Value = $"L{c.ApprovalLevel}";
            ws.Cell(r, 13).Value = c.AssessmentNote ?? c.SurveyNote ?? "";
            ws.Cell(r, 14).Value = Ui.Claim(c.Status).text;
            ws.Cell(r, 15).Value = c.PayoutRefNo ?? "";
            if (c.PaidAt.HasValue)
            {
                ws.Cell(r, 16).Value = c.PaidAt.Value;
                ws.Cell(r, 16).Style.DateFormat.Format = "dd/MM/yyyy";
            }
            else
            {
                ws.Cell(r, 16).Value = "";
            }

            ws.Cell(r, 6).Style.DateFormat.Format = "dd/MM/yyyy";
            ws.Cell(r, 9).Style.NumberFormat.Format = "#,##0";
            ws.Cell(r, 12).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            StyleDataRow(ws, r, headers.Length, i % 2 == 1);
        }
    }

    private static void BuildInsurersSheet(XLWorkbook wb, IReadOnlyList<Insurer> insurers, IReadOnlyList<Policy> policies)
    {
        var ws = wb.Worksheets.Add("HangBaoHiem_Insurers");
        string[] headers = { "ID", "Mã hãng", "Tên công ty bảo hiểm", "Mã số thuế", "Hotline cứu hộ", "Hotline bồi thường", "Hoa hồng (%)", "Mặc định", "Hoạt động", "Số lượng HĐ", "Tổng phí BH (VNĐ)" };
        double[] widths = { 8, 12, 32, 16, 16, 18, 14, 12, 12, 14, 22 };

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
            ws.Cell(r, 4).Value = ins.TaxCode ?? "";
            ws.Cell(r, 5).Value = ins.Hotline ?? "";
            ws.Cell(r, 6).Value = ins.ClaimsHotline ?? "";
            ws.Cell(r, 7).Value = ins.CommissionRatePct / 100m;
            ws.Cell(r, 8).Value = ins.IsDefault ? "Có" : "Không";
            ws.Cell(r, 9).Value = ins.IsActive ? "Hoạt động" : "Tạm ngưng";
            ws.Cell(r, 10).Value = stat.Count;
            ws.Cell(r, 11).Value = stat.TotalPremium;

            ws.Cell(r, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            ws.Cell(r, 7).Style.NumberFormat.Format = "0.0%";
            ws.Cell(r, 10).Style.NumberFormat.Format = "#,##0";
            ws.Cell(r, 11).Style.NumberFormat.Format = "#,##0";
            StyleDataRow(ws, r, headers.Length, i % 2 == 1);
        }
    }

    public byte[] BuildCommissionLossRatioWorkbook(CommissionLossRatioReportDto report)
    {
        using var wb = new XLWorkbook();

        // Sheet 1: KPI Tổng hợp BI
        var wsKpi = wb.Worksheets.Add("TongQuan_BI_Summary");
        ApplyHeaderRow(wsKpi, ["Chỉ tiêu Quản trị BI & Tuân thủ TT67/2023", "Giá trị", "Ghi chú chuẩn mực"], [42, 24, 48]);
        var kpis = new (string Label, string Val, string Note)[]
        {
            ("Tổng số Hợp đồng", report.TotalPolicies.ToString("N0"), $"Đang hiệu lực: {report.ActivePolicies}"),
            ("Phí gộp cấp đơn (GWP)", FmtMoney(report.Gwp), "Tổng phí các hợp đồng đã kích hoạt/hết hạn"),
            ("Phí thực thu (Collected)", FmtMoney(report.CollectedPremium), $"Hoàn phí hủy đơn: {FmtMoney(report.RefundedAmount)}"),
            ("Phí thực hưởng theo thời gian (Earned Premium)", FmtMoney(report.EarnedPremium), "Phân bổ pro-rata theo số ngày đã trôi qua"),
            ("Tổng bồi thường phát sinh (Incurred Claims)", FmtMoney(report.IncurredClaims), $"Đã chi trả UNC: {FmtMoney(report.PaidClaims)}"),
            ("Tỷ lệ Bồi thường danh mục (Loss Ratio %)", $"{report.PortfolioLossRatioPct:0.0}%", report.PortfolioLossRatioPct > 65m ? "CẢNH BÁO ĐỎ (> 65%)" : "Ngưỡng an toàn <= 65%"),
            ("Hoa hồng môi giới gộp (Gross Commission)", FmtMoney(report.GrossCommission), $"Trần luật TT67/2023: <= {report.Tt67CapMaxPct:0}%"),
            ("Chi hoa hồng Đại lý/TVV (40%)", FmtMoney(report.AgentShareCommission), "Tỷ lệ phân bổ mạng lưới"),
            ("Biên lợi nhuận Môi giới ròng (Net Margin)", FmtMoney(report.NetBrokerageMargin), "Gross Commission - Agent Share"),
            ("Tỷ lệ Giữ chân Tái tục (Renewal Retention)", $"{report.RenewalRetentionPct:0.0}%", "Số HĐ đã tái tục nối tiếp / pool đến hạn"),
            ("Tỷ lệ Bồi thường đúng SLA (<= 5 ngày)", $"{report.ClaimsSlaOnTimePct:0.0}%", $"Thời gian xử lý bình quân: {report.AvgSettlementDays:0.0} ngày")
        };
        for (var i = 0; i < kpis.Length; i++)
        {
            var r = i + 2;
            wsKpi.Cell(r, 1).Value = kpis[i].Label;
            wsKpi.Cell(r, 2).Value = kpis[i].Val;
            wsKpi.Cell(r, 3).Value = kpis[i].Note;
            wsKpi.Cell(r, 2).Style.Font.Bold = true;
            StyleDataRow(wsKpi, r, 3, i % 2 == 1);
        }

        // Sheet 2: Hoa hồng & Loss Ratio theo Hãng BH
        var wsIns = wb.Worksheets.Add("HoaHong_LossRatio_HangBH");
        string[] insHeaders =
        {
            "Mã hãng", "Công ty bảo hiểm", "Số HĐ", "Hiệu lực",
            "GWP (VNĐ)", "Thực thu (VNĐ)", "Earned Premium (VNĐ)",
            "Số vụ BT", "Incurred Claims (VNĐ)", "Loss Ratio (%)", "Cảnh báo >65%",
            "Hoa hồng (%)", "Chuẩn TT67", "Hoa hồng Gộp (VNĐ)", "Chi TVV (VNĐ)", "Biên ròng (VNĐ)"
        };
        double[] insWidths = { 10, 28, 10, 10, 18, 18, 20, 10, 20, 14, 16, 14, 16, 18, 18, 18 };
        ApplyHeaderRow(wsIns, insHeaders, insWidths);

        for (var i = 0; i < report.ByInsurer.Count; i++)
        {
            var r = i + 2;
            var row = report.ByInsurer[i];
            wsIns.Cell(r, 1).Value = row.Code;
            wsIns.Cell(r, 2).Value = row.Name;
            wsIns.Cell(r, 3).Value = row.PolicyCount;
            wsIns.Cell(r, 4).Value = row.ActiveCount;
            wsIns.Cell(r, 5).Value = row.Gwp;
            wsIns.Cell(r, 6).Value = row.CollectedPremium;
            wsIns.Cell(r, 7).Value = row.EarnedPremium;
            wsIns.Cell(r, 8).Value = row.ClaimCount;
            wsIns.Cell(r, 9).Value = row.IncurredClaims;
            wsIns.Cell(r, 10).Value = row.LossRatioPct / 100m;
            wsIns.Cell(r, 11).Value = row.HighLossAlert ? "VƯỢT NGƯỠNG >65%" : "An toàn";
            wsIns.Cell(r, 12).Value = row.CommissionRatePct / 100m;
            wsIns.Cell(r, 13).Value = row.Tt67Compliant ? "Đạt TT67" : "Vượt trần";
            wsIns.Cell(r, 14).Value = row.GrossCommission;
            wsIns.Cell(r, 15).Value = row.AgentShareCommission;
            wsIns.Cell(r, 16).Value = row.NetBrokerageMargin;

            foreach (var c in new[] { 3, 4, 5, 6, 7, 8, 9, 14, 15, 16 })
                wsIns.Cell(r, c).Style.NumberFormat.Format = "#,##0";
            wsIns.Cell(r, 10).Style.NumberFormat.Format = "0.0%";
            wsIns.Cell(r, 12).Style.NumberFormat.Format = "0.0%";
            StyleDataRow(wsIns, r, insHeaders.Length, i % 2 == 1);
            if (row.HighLossAlert)
            {
                wsIns.Cell(r, 10).Style.Font.FontColor = XLColor.FromHtml("#DC2626");
                wsIns.Cell(r, 10).Style.Font.Bold = true;
                wsIns.Cell(r, 11).Style.Fill.BackgroundColor = XLColor.FromHtml("#FEE2E2");
                wsIns.Cell(r, 11).Style.Font.FontColor = XLColor.FromHtml("#991B1B");
                wsIns.Cell(r, 11).Style.Font.Bold = true;
            }
        }

        // Sheet 3: Theo Loại hình & Cảnh báo Hợp đồng rủi ro cao
        var wsType = wb.Worksheets.Add("LoaiHinh_CanhBaoRuiRo");
        ApplyHeaderRow(wsType, ["Loại hình bảo hiểm", "Số HĐ", "GWP (VNĐ)", "Earned Premium (VNĐ)", "Incurred Claims (VNĐ)", "Loss Ratio (%)"], [26, 10, 20, 20, 20, 16]);
        for (var i = 0; i < report.ByType.Count; i++)
        {
            var r = i + 2;
            var t = report.ByType[i];
            wsType.Cell(r, 1).Value = t.TypeText;
            wsType.Cell(r, 2).Value = t.PolicyCount;
            wsType.Cell(r, 3).Value = t.Gwp;
            wsType.Cell(r, 4).Value = t.EarnedPremium;
            wsType.Cell(r, 5).Value = t.IncurredClaims;
            wsType.Cell(r, 6).Value = t.LossRatioPct / 100m;
            foreach (var c in new[] { 2, 3, 4, 5 }) wsType.Cell(r, c).Style.NumberFormat.Format = "#,##0";
            wsType.Cell(r, 6).Style.NumberFormat.Format = "0.0%";
            StyleDataRow(wsType, r, 6, i % 2 == 1);
        }

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public byte[] BuildCommissionLossRatioPdf(CommissionLossRatioReportDto report)
    {
        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.MarginHorizontal(24);
                page.MarginVertical(20);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(x => x.FontFamily(PdfFont).FontSize(9f).FontColor(SlateDarkHex));

                page.Header().Column(col =>
                {
                    col.Item().Background(TealHex).Padding(12).Row(row =>
                    {
                        row.RelativeItem(3).Column(left =>
                        {
                            left.Item().Text("BÁO CÁO BI HOA HỒNG MÔI GIỚI (TT67/2023) & TỶ LỆ BỒI THƯỜNG (LOSS RATIO)").FontSize(13f).Bold().FontColor(Colors.White);
                            left.Item().PaddingTop(2).Text($"MiniInsurance • Tổng HĐ: {report.TotalPolicies} (Hiệu lực: {report.ActivePolicies}) • Cảnh báo đỏ >65%: {report.HighLossAlertCount} hãng").FontSize(9f).FontColor("#CCFBF1");
                        });
                        row.RelativeItem(2).AlignRight().Column(right =>
                        {
                            right.Item().AlignRight().Text($"Loss Ratio danh mục: {report.PortfolioLossRatioPct:0.0}%").FontSize(11f).Bold().FontColor(report.PortfolioLossRatioPct > 65m ? "#FECACA" : Colors.White);
                            right.Item().AlignRight().PaddingTop(2).Text($"Biên môi giới ròng: {FmtMoney(report.NetBrokerageMargin)}").FontSize(9f).SemiBold().FontColor("#FEF3C7");
                        });
                    });
                });

                page.Content().PaddingVertical(10).Column(col =>
                {
                    col.Spacing(9);

                    col.Item().Background(TealSoftHex).Border(0.75f).BorderColor("#99F6E4").Padding(9).Row(r =>
                    {
                        void KpiBox(string label, string val, string colorHex = SlateDarkHex)
                        {
                            r.RelativeItem().Column(c =>
                            {
                                c.Item().Text(label).FontSize(8f).FontColor(SlateMutedHex);
                                c.Item().Text(val).FontSize(10.5f).Bold().FontColor(colorHex);
                            });
                        }
                        KpiBox("Phí gộp (GWP)", FmtMoney(report.Gwp));
                        KpiBox("Earned Premium", FmtMoney(report.EarnedPremium), TealHex);
                        KpiBox("Incurred Claims", FmtMoney(report.IncurredClaims), "#D97706");
                        KpiBox("Hoa hồng gộp", FmtMoney(report.GrossCommission), "#059669");
                        KpiBox("Giữ chân tái tục", $"{report.RenewalRetentionPct:0.0}%");
                        KpiBox("Claims SLA (<=5N)", $"{report.ClaimsSlaOnTimePct:0.0}%");
                    });

                    col.Item().Text("1. PHÂN TÍCH HOA HỒNG & LOSS RATIO THEO ĐỐI TÁC BẢO HIỂM").FontSize(10f).Bold().FontColor(TealHex);
                    col.Item().Border(0.75f).BorderColor(SlateBorderHex).Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(0.7f);
                            c.RelativeColumn(1.8f);
                            c.RelativeColumn(0.7f);
                            c.RelativeColumn(1.2f);
                            c.RelativeColumn(1.2f);
                            c.RelativeColumn(1.2f);
                            c.RelativeColumn(0.9f);
                            c.RelativeColumn(0.8f);
                            c.RelativeColumn(1.2f);
                        });
                        t.Header(h =>
                        {
                            AddTableHeaderCell(h.Cell(), "Mã");
                            AddTableHeaderCell(h.Cell(), "Hãng bảo hiểm");
                            AddTableHeaderCell(h.Cell(), "HĐ", center: true);
                            AddTableHeaderCell(h.Cell(), "GWP", right: true);
                            AddTableHeaderCell(h.Cell(), "Earned Prem.", right: true);
                            AddTableHeaderCell(h.Cell(), "Incurred Claims", right: true);
                            AddTableHeaderCell(h.Cell(), "Loss Ratio", right: true);
                            AddTableHeaderCell(h.Cell(), "HH %", right: true);
                            AddTableHeaderCell(h.Cell(), "Biên ròng", right: true);
                        });

                        for (var i = 0; i < report.ByInsurer.Count; i++)
                        {
                            var b = report.ByInsurer[i];
                            var bg = b.HighLossAlert ? "#FEF2F2" : (i % 2 == 1 ? "#F8FAFC" : "#FFFFFF");
                            AddTableDataCell(t.Cell(), b.Code, bg, bold: true);
                            AddTableDataCell(t.Cell(), b.Name, bg);
                            AddTableDataCell(t.Cell(), b.PolicyCount.ToString(), bg, center: true);
                            AddTableDataCell(t.Cell(), FmtMoney(b.Gwp), bg, right: true);
                            AddTableDataCell(t.Cell(), FmtMoney(b.EarnedPremium), bg, right: true);
                            AddTableDataCell(t.Cell(), FmtMoney(b.IncurredClaims), bg, right: true);
                            AddTableDataCell(t.Cell(), $"{b.LossRatioPct:0.0}%{(b.HighLossAlert ? " (!)" : "")}", bg, right: true, bold: b.HighLossAlert);
                            AddTableDataCell(t.Cell(), $"{b.CommissionRatePct:0.0}%", bg, right: true);
                            AddTableDataCell(t.Cell(), FmtMoney(b.NetBrokerageMargin), bg, right: true, bold: true);
                        }
                    });

                    if (report.HighRiskAlerts.Count > 0)
                    {
                        col.Item().Text($"2. CẢNH BÁO HỢP ĐỒNG CÓ TỶ LỆ BỒI THƯỜNG CAO (> 65%) — {report.HighRiskAlerts.Count} HỢP ĐỒNG").FontSize(10f).Bold().FontColor("#DC2626");
                        col.Item().Border(0.75f).BorderColor(SlateBorderHex).Table(t =>
                        {
                            t.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn(1.1f);
                                c.RelativeColumn(1.6f);
                                c.RelativeColumn(1f);
                                c.RelativeColumn(1.2f);
                                c.RelativeColumn(1.2f);
                                c.RelativeColumn(0.9f);
                            });
                            t.Header(h =>
                            {
                                AddTableHeaderCell(h.Cell(), "Số HĐ");
                                AddTableHeaderCell(h.Cell(), "Khách hàng");
                                AddTableHeaderCell(h.Cell(), "Biển số");
                                AddTableHeaderCell(h.Cell(), "Phí thu", right: true);
                                AddTableHeaderCell(h.Cell(), "Bồi thường", right: true);
                                AddTableHeaderCell(h.Cell(), "Loss Ratio", right: true);
                            });
                            foreach (var a in report.HighRiskAlerts.Take(8))
                            {
                                AddTableDataCell(t.Cell(), a.Code, "#FEF2F2", bold: true);
                                AddTableDataCell(t.Cell(), a.CustomerName, "#FEF2F2");
                                AddTableDataCell(t.Cell(), a.VehiclePlate, "#FEF2F2");
                                AddTableDataCell(t.Cell(), FmtMoney(a.Premium), "#FEF2F2", right: true);
                                AddTableDataCell(t.Cell(), FmtMoney(a.ClaimAmount), "#FEF2F2", right: true);
                                AddTableDataCell(t.Cell(), $"{a.LossRatioPct:0.0}%", "#FEF2F2", right: true, bold: true);
                            }
                        });
                    }
                });

                page.Footer().BorderTop(0.5f).BorderColor(SlateBorderHex).PaddingTop(5).Row(f =>
                {
                    f.RelativeItem().Text($"MiniInsurance BI • Tuân thủ TT67/2023/TT-BTC • Xuất lúc {DateTime.Now:dd/MM/yyyy HH:mm}").FontSize(8).FontColor(SlateMutedHex);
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
        var remaining = policy.Status == PolicyStatus.Cancelled ? 0m : Math.Max(0m, policy.Premium - policy.Paid);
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
                        AddInfoPair(t, "Biển số / Mã tài sản", policy.VehiclePlate, "Mẫu xe / Năm SX", $"{policy.VehicleModel ?? "—"} ({policy.VehicleYear})");
                        AddInfoPair(t, "Hãng bảo hiểm", $"{insurerName} ({insurerCode})", "Hotline cứu hộ", insurerHotline);
                        AddInfoPair(t, "Loại hình bảo hiểm", Ui.Type(policy.Type), "Thẩm định (UW)", uwText);
                        if (!string.IsNullOrWhiteSpace(policy.LienholderBank))
                            AddInfoPair(t, "Ngân hàng thụ hưởng", policy.LienholderBank, "Mức khấu trừ", FmtMoney(policy.DeductibleAmount));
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

                        if (policy.Type == InsuranceType.CompulsoryTPL)
                        {
                            box.Item().Text("Mức trách nhiệm TNDS (NĐ 67/2023/NĐ-CP): 150.000.000 VNĐ/người/vụ · 100.000.000 VNĐ/tài sản/vụ.")
                                .FontSize(8.5f).FontColor(TealHex).SemiBold();
                        }

                        if (!string.IsNullOrWhiteSpace(policy.LienholderBank))
                        {
                            box.Item().Text($"Điều khoản Thụ hưởng Ngân hàng: Quyền lợi bồi thường tổn thất toàn bộ hoặc trên mức thỏa thuận được ưu tiên chi trả cho {policy.LienholderBank} theo hợp đồng tín dụng.")
                                .FontSize(8.5f).FontColor("#B45309").SemiBold();
                        }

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
                                AddTableDataCell(t.Cell(), $"{rc.Method} ({rc.ReceiptType})", bg);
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
        var approved = claim.NetApprovedAmount ?? claim.AssessedAmount;
        var diffText = approved.HasValue ? FmtMoney(claim.ClaimAmount - approved.Value) : "—";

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
                        AddInfoPair(t, "Hãng bảo hiểm", insurerName, "Gara sửa chữa", claim.GarageName ?? "—");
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

                    if (claim.EstimateItems.Count > 0)
                    {
                        col.Item().Text($"3A. BẢNG KÊ BÁO GIÁ SỬA CHỮA XƯỞNG ({claim.EstimateItems.Count} HẠNG MỤC)").FontSize(10.5f).Bold().FontColor(TealHex);
                        col.Item().Border(0.75f).BorderColor(SlateBorderHex).Table(t =>
                        {
                            t.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn(1f);
                                c.RelativeColumn(2.2f);
                                c.RelativeColumn(0.6f);
                                c.RelativeColumn(1.2f);
                                c.RelativeColumn(1.2f);
                            });
                            t.Header(h =>
                            {
                                AddTableHeaderCell(h.Cell(), "Nhóm");
                                AddTableHeaderCell(h.Cell(), "Hạng mục");
                                AddTableHeaderCell(h.Cell(), "SL", center: true);
                                AddTableHeaderCell(h.Cell(), "Đề xuất", right: true);
                                AddTableHeaderCell(h.Cell(), "Duyệt", right: true);
                            });
                            for (var i = 0; i < claim.EstimateItems.Count; i++)
                            {
                                var it = claim.EstimateItems[i];
                                var bg = i % 2 == 1 ? "#F8FAFC" : "#FFFFFF";
                                AddTableDataCell(t.Cell(), it.ItemType, bg);
                                AddTableDataCell(t.Cell(), it.PartName, bg);
                                AddTableDataCell(t.Cell(), it.Quantity.ToString(), bg, center: true);
                                AddTableDataCell(t.Cell(), FmtMoney(it.ProposedAmount), bg, right: true);
                                AddTableDataCell(t.Cell(), FmtMoney(it.ApprovedAmount), bg, right: true, bold: true);
                            }
                        });
                    }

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

                        AddTableDataCell(t.Cell(), $"Khấu hao / Tỷ lệ lỗi ({claim.FaultRatioPct:0}%) / Miễn thường ({FmtMoney(claim.DeductibleApplied)})", "#F8FAFC");
                        AddTableDataCell(t.Cell(), diffText, "#F8FAFC", right: true);

                        AddTableDataCell(t.Cell(), $"Số tiền duyệt bồi thường ròng (Cấp L{claim.ApprovalLevel})", "#FFFFFF");
                        AddTableDataCell(t.Cell(), approved.HasValue ? FmtMoney(approved.Value) : "Chưa giám định", "#FFFFFF", right: true, bold: true);
                    });

                    col.Item().Background(TealSoftHex).Border(0.75f).BorderColor("#99F6E4").Padding(10).Column(box =>
                    {
                        box.Spacing(4);
                        box.Item().Row(r =>
                        {
                            r.RelativeItem().Text(t =>
                            {
                                t.Span("Giám định viên: ").SemiBold();
                                t.Span(claim.AssessedBy ?? claim.SurveyorName ?? "Chưa phân công");
                            });
                            r.RelativeItem().AlignRight().Text(t =>
                            {
                                t.Span("Thời điểm duyệt: ").SemiBold();
                                t.Span(claim.AssessedAt.HasValue ? claim.AssessedAt.Value.ToString("dd/MM/yyyy HH:mm") : "—");
                            });
                        });
                        box.Item().Text(t =>
                        {
                            t.Span("Ghi chú / Kết luận giám định: ").SemiBold();
                            t.Span(string.IsNullOrWhiteSpace(claim.AssessmentNote) ? (claim.SurveyNote ?? "—") : claim.AssessmentNote);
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
                            left.Item().AlignCenter().Text(claim.AssessedBy ?? claim.SurveyorName ?? "Giám định viên").FontSize(9).SemiBold();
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
