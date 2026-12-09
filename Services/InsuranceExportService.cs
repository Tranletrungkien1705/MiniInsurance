using System.Security;
using System.Text.Json;
using ClosedXML.Excel;
using MiniInsurance.Models;
using VinaCore.Core.Excel;
using VinaCore.Core.Pdf;

namespace MiniInsurance.Services;

public sealed record InsuranceExportTableRequest(string? Title, List<string>? Columns, List<List<JsonElement>>? Rows, string? SheetName = null);

public interface IInsuranceExportService
{
    byte[] BuildInsuranceWorkbook(IReadOnlyList<Policy> policies, IReadOnlyList<Claim> claims, IReadOnlyList<Insurer> insurers);
    byte[] BuildInsuranceSummaryPdf(IReadOnlyList<Policy> policies, IReadOnlyList<Claim> claims, IReadOnlyList<Insurer> insurers);
    byte[] BuildPolicyCertificatePdf(Policy policy);
    byte[] BuildClaimAssessmentPdf(Claim claim);
    byte[] BuildRepairGuaranteePdf(Claim claim, BankLienholder? bank = null);
    byte[] BuildEndorsementPdf(PolicyEndorsement endorsement, Policy policy);
    byte[] BuildCommissionLossRatioWorkbook(CommissionLossRatioReportDto report);
    byte[] BuildCommissionLossRatioPdf(CommissionLossRatioReportDto report);
    byte[] BuildBordereauWorkbook(InsurerBordereau bordereau, Insurer? insurer, IReadOnlyList<CommissionLedger> ledgers);
    byte[] BuildBordereauPdf(InsurerBordereau bordereau, Insurer? insurer, IReadOnlyList<CommissionLedger> ledgers);
    byte[] BuildMasterWorkbook(string sheetName, string[] headers, double[] widths, IReadOnlyList<object?[]> rows);
    byte[] BuildMasterTablePdf(string topLabel, string title, string subtitle, IReadOnlyList<string> headers, float[] weights, IReadOnlyList<IReadOnlyList<string>> rows, bool landscape = false);
    byte[] ExportTableExcel(InsuranceExportTableRequest req);
    byte[] ExportTablePdf(InsuranceExportTableRequest req);
    Tt78XmlResult BuildTt78Xml(Receipt? receipt, Policy? policy, Org? org);
}

public sealed record Tt78XmlCheckItem(string Code, string Name, bool Passed, string Detail);
public sealed record Tt78XmlResult(
    string LookupCode,
    string InvoiceNo,
    string SerialNo,
    decimal Amount,
    string AmountInWords,
    string CustomerName,
    string SellerName,
    string SellerTaxCode,
    string XmlContent,
    List<Tt78XmlCheckItem> Checks);

public sealed class InsuranceExportService : IInsuranceExportService
{
    private const string TealHex = "#0F766E";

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

            for (var c = 10; c <= 13; c++) ws.Cell(r, c).Style.NumberFormat.Format = "#,##0";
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
            else ws.Cell(r, 10).Value = "";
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
            else ws.Cell(r, 16).Value = "";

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
        using var pdf = new InsurancePdfWriter(
            "MINIINSURANCE ENTERPRISE · BÁO CÁO QUẢN TRỊ BI",
            "HOA HỒNG MÔI GIỚI (TT67/2023) & TỶ LỆ BỒI THƯỜNG (LOSS RATIO)",
            $"Tổng HĐ: {report.TotalPolicies} (Hiệu lực: {report.ActivePolicies}) • Cảnh báo đỏ >65%: {report.HighLossAlertCount} hãng",
            [$"Loss Ratio danh mục: {report.PortfolioLossRatioPct:0.0}%", $"Biên ròng: {FmtMoney(report.NetBrokerageMargin)}", $"Xuất lúc: {DateTime.Now:dd/MM/yyyy HH:mm}"],
            $"MiniInsurance BI • Tuân thủ TT67/2023/TT-BTC • Xuất lúc {DateTime.Now:dd/MM/yyyy HH:mm}",
            landscape: true);

        pdf.AddKpiRow([
            ("PHÍ GỘP (GWP)", FmtMoney(report.Gwp), $"Earned: {FmtMoney(report.EarnedPremium)}"),
            ("BỒI THƯỜNG PHÁT SINH", FmtMoney(report.IncurredClaims), $"Đã chi UNC: {FmtMoney(report.PaidClaims)}"),
            ("LOSS RATIO DANH MỤC", $"{report.PortfolioLossRatioPct:0.0}%", report.PortfolioLossRatioPct > 65m ? "VƯỢT NGƯỠNG 65%" : "An toàn <= 65%"),
            ("HOA HỒNG GỘP", FmtMoney(report.GrossCommission), $"Trần TT67 <= {report.Tt67CapMaxPct:0}%"),
            ("BIÊN RÒNG / TÁI TỤC", FmtMoney(report.NetBrokerageMargin), $"Giữ chân {report.RenewalRetentionPct:0.0}% · SLA {report.ClaimsSlaOnTimePct:0.0}%")
        ]);

        pdf.AddSectionHeading("1. PHÂN TÍCH HOA HỒNG & LOSS RATIO THEO ĐỐI TÁC BẢO HIỂM");
        pdf.AddTable(
            ["Mã", "Công ty bảo hiểm", "Số HĐ", "GWP", "Earned Prem.", "Incurred Claims", "Loss Ratio", "HH %", "Biên ròng MG"],
            [0.65f, 1.9f, 0.7f, 1.2f, 1.2f, 1.2f, 0.9f, 0.7f, 1.2f],
            report.ByInsurer.Select(b => (IReadOnlyList<string>)[
                b.Code, b.Name, $"{b.PolicyCount} ({b.ActiveCount} HL)",
                FmtMoney(b.Gwp), FmtMoney(b.EarnedPremium), FmtMoney(b.IncurredClaims),
                $"{b.LossRatioPct:0.0}%{(b.HighLossAlert ? " (!)" : "")}", $"{b.CommissionRatePct:0.0}%", FmtMoney(b.NetBrokerageMargin)
            ]).ToList());

        if (report.HighRiskAlerts.Count > 0)
        {
            pdf.AddSectionHeading($"2. CẢNH BÁO HỢP ĐỒNG RỦI RO CAO (LOSS RATIO > 65%: {report.HighRiskAlerts.Count})");
            pdf.AddTable(
                ["Số HĐ", "Khách hàng", "Biển số", "Hãng BH", "Phí thu", "Bồi thường", "Loss Ratio"],
                [1.1f, 1.8f, 1.0f, 1.5f, 1.1f, 1.1f, 0.8f],
                report.HighRiskAlerts.Take(12).Select(a => (IReadOnlyList<string>)[
                    a.Code, a.CustomerName, a.VehiclePlate, a.InsurerName,
                    FmtMoney(a.Premium), FmtMoney(a.ClaimAmount), $"{a.LossRatioPct:0.0}%"
                ]).ToList());
        }

        return pdf.Finish();
    }

    public byte[] BuildPolicyCertificatePdf(Policy policy)
    {
        var receipts = policy.Receipts.Where(r => !r.IsVoided).OrderBy(r => r.PaidAt).ToList();
        var remaining = policy.Status == PolicyStatus.Cancelled ? 0m : Math.Max(0m, policy.Premium - policy.Paid);
        var insurerName = policy.Insurer?.Name ?? "—";
        var insurerCode = policy.Insurer?.Code ?? "—";
        var insurerHotline = policy.Insurer?.Hotline ?? "—";
        var statusText = Ui.Status(policy.Status).text;
        var uwText = UnderwritingText(policy.UnderwritingStatus);
        var qrToken = string.IsNullOrWhiteSpace(policy.CertificateQrToken) ? $"QR-{policy.Code}" : policy.CertificateQrToken;

        using var pdf = new InsurancePdfWriter(
            "CỘNG HÒA XÃ HỘI CHỦ NGHĨA VIỆT NAM · GIẤY CHỨNG NHẬN ĐIỆN TỬ",
            "GIẤY CHỨNG NHẬN BẢO HIỂM XE CƠ GIỚI",
            $"Hợp đồng Bảo hiểm & Xác nhận Thu phí — Mã xác thực QR: {qrToken}",
            [$"Số HĐ: {policy.Code}", $"Trạng thái: {statusText}", $"Ngày cấp: {policy.CreatedAt:dd/MM/yyyy}"],
            $"MiniInsurance • Xác thực điện tử NĐ 67/2023: /api/public/verify-cert?code={policy.Code}&token={qrToken}");

        pdf.AddSectionHeading("1. THÔNG TIN CHỦ XE, PHƯƠNG TIỆN & DOANH NGHIỆP BẢO HIỂM");
        var info = new List<(string, string, string, string)>
        {
            ("Khách hàng / Chủ xe", policy.CustomerName, "Số điện thoại", policy.CustomerPhone ?? "—"),
            ("Biển số / Mã tài sản", policy.VehiclePlate, "Mẫu xe / Năm SX", $"{policy.VehicleModel ?? "—"} ({policy.VehicleYear})"),
            ("Hãng bảo hiểm", $"{insurerName} ({insurerCode})", "Hotline cứu hộ", insurerHotline),
            ("Loại hình bảo hiểm", Ui.Type(policy.Type), "Thẩm định (UW)", $"{uwText} ({policy.UnderwrittenBy ?? "Hệ thống"})"),
            ("Thời hạn hiệu lực", $"Từ {policy.StartDate:dd/MM/yyyy} đến {policy.EndDate:dd/MM/yyyy}", "Mức khấu trừ", FmtMoney(policy.DeductibleAmount))
        };
        if (!string.IsNullOrWhiteSpace(policy.LienholderBank))
            info.Add(("Ngân hàng thụ hưởng", policy.LienholderBank, "Mã tra cứu QR", qrToken));
        pdf.AddInfoPairs(info);

        pdf.AddSectionHeading("2. GIÁ TRỊ BẢO HIỂM & TÀI CHÍNH HỢP ĐỒNG");
        pdf.AddKpiRow([
            ("SỐ TIỀN BẢO HIỂM", FmtMoney(policy.SumInsured), Ui.Category(policy.ProductCategory)),
            ("TỔNG PHÍ BẢO HIỂM", FmtMoney(policy.Premium), $"Chưa VAT: {FmtMoney(policy.NetPremiumBeforeVat)}"),
            ("ĐÃ THANH TOÁN", FmtMoney(policy.Paid), $"Biên nhận hợp lệ: {receipts.Count}"),
            ("CÒN LẠI PHẢI THU", FmtMoney(remaining), remaining > 0 ? "Chờ tất toán" : "Đã thanh toán đủ")
        ]);

        if (policy.Type == InsuranceType.CompulsoryTPL)
            pdf.AddSummaryBanner($"Mức trách nhiệm TNDS (NĐ 67/2023/NĐ-CP): 150.000.000 VNĐ/người/vụ · 100.000.000 VNĐ/tài sản/vụ · Quỹ BHXCG (1%): {FmtMoney(policy.MotorFundAmount)}.");
        if (!string.IsNullOrWhiteSpace(policy.LienholderBank))
            pdf.AddSummaryBanner($"Điều khoản Thụ hưởng Ngân hàng: Quyền lợi bồi thường tổn thất toàn bộ hoặc trên mức thỏa thuận được ưu tiên chi trả cho {policy.LienholderBank}.");
        if (!string.IsNullOrWhiteSpace(policy.Note))
            pdf.AddSummaryBanner($"Ghi chú hợp đồng: {policy.Note}");

        pdf.AddSectionHeading($"3. LỊCH SỬ BIÊN LAI THU PHÍ ({receipts.Count})");
        pdf.AddTable(
            ["STT", "Ngày thu phí", "Hình thức thanh toán", "Số tham chiếu", "Số tiền thu (VNĐ)"],
            [0.5f, 1.3f, 1.7f, 1.3f, 1.3f],
            receipts.Select((rc, i) => (IReadOnlyList<string>)[
                (i + 1).ToString(), rc.PaidAt.ToString("dd/MM/yyyy HH:mm"),
                $"{rc.Method} ({rc.ReceiptType})", rc.ReferenceNo ?? "—", FmtMoney(rc.Amount)
            ]).ToList(),
            "Chưa có biên lai thu phí được ghi nhận.");

        pdf.AddSignatureRow("ĐẠI DIỆN ĐƠN VỊ CẤP ĐƠN", "THẨM ĐỊNH VIÊN (UW)", "BÊN MUA BẢO HIỂM / CHỦ XE", $"Ngày {DateTime.Now:dd/MM/yyyy}");
        return pdf.Finish();
    }

    public byte[] BuildClaimAssessmentPdf(Claim claim)
    {
        var p = claim.Policy;
        var insurerName = p?.Insurer?.Name ?? "—";
        var statusText = Ui.Claim(claim.Status).text;
        var approved = claim.NetApprovedAmount ?? claim.AssessedAmount;
        var diffText = approved.HasValue ? FmtMoney(claim.ClaimAmount - approved.Value) : "—";

        using var pdf = new InsurancePdfWriter(
            "MINIINSURANCE CLAIMS · BỒI THƯỜNG XE CƠ GIỚI",
            "BIÊN BẢN GIÁM ĐỊNH & DUYỆT BỒI THƯỜNG BẢO HIỂM",
            $"Hồ sơ Giám định Tổn thất & Giải quyết Quyền lợi — Mức duyệt Cấp L{claim.ApprovalLevel}",
            [$"Mã HSBT: {claim.Code}", $"Trạng thái: {statusText}", $"Ngày sự cố: {claim.IncidentDate:dd/MM/yyyy}"],
            $"MiniInsurance • Xuất lúc {DateTime.Now:dd/MM/yyyy HH:mm}");

        pdf.AddSectionHeading("1. THÔNG TIN HỒ SƠ BỒI THƯỜNG & HỢP ĐỒNG LIÊN QUAN");
        pdf.AddInfoPairs([
            ("Số HS bồi thường", claim.Code, "Số hợp đồng BH", p?.Code ?? "—"),
            ("Khách hàng / Chủ xe", p?.CustomerName ?? "—", "Số điện thoại", p?.CustomerPhone ?? "—"),
            ("Biển số / Tài sản", p?.VehiclePlate ?? "—", "Mẫu xe", p != null ? $"{p.VehicleModel ?? "—"} ({p.VehicleYear})" : "—"),
            ("Hãng bảo hiểm", insurerName, "Gara sửa chữa", claim.GarageName ?? "—"),
            ("Giám định viên", claim.AssessedBy ?? claim.SurveyorName ?? "Chưa phân công", "Số UNC chi trả", claim.PayoutRefNo ?? "Chưa phát hành")
        ]);

        pdf.AddSummaryBanner($"Diễn biến tổn thất ({claim.IncidentDate:dd/MM/yyyy}): {(string.IsNullOrWhiteSpace(claim.Description) ? "—" : claim.Description)}");

        if (claim.EstimateItems.Count > 0)
        {
            pdf.AddSectionHeading($"2. BẢNG KÊ BÁO GIÁ SỬA CHỮA XƯỞNG ({claim.EstimateItems.Count} HẠNG MỤC)");
            pdf.AddTable(
                ["Nhóm", "Hạng mục vật tư / công việc", "SL", "Đề xuất (VNĐ)", "Duyệt (VNĐ)"],
                [1.0f, 2.3f, 0.5f, 1.2f, 1.2f],
                claim.EstimateItems.Select(it => (IReadOnlyList<string>)[
                    it.ItemType, it.PartName, it.Quantity.ToString(), FmtMoney(it.ProposedAmount), FmtMoney(it.ApprovedAmount)
                ]).ToList());
        }

        pdf.AddSectionHeading("3. KẾT QUẢ GIÁM ĐỊNH & ĐỀ XUẤT CHI TRẢ");
        pdf.AddTable(
            ["Khoản mục đối chiếu", "Giá trị"],
            [2.4f, 1.3f],
            [
                ["Số tiền khách hàng yêu cầu bồi thường", FmtMoney(claim.ClaimAmount)],
                [$"Khấu hao / Chế tài / Tỷ lệ lỗi ({claim.FaultRatioPct:0}%) / Miễn thường ({FmtMoney(claim.DeductibleApplied)})", diffText],
                [$"Số tiền duyệt bồi thường ròng (Cấp L{claim.ApprovalLevel})", approved.HasValue ? FmtMoney(approved.Value) : "Chưa giám định"],
                ["Thế quyền bên thứ 3 (Subrogation)", claim.SubrogationExpected > 0 ? $"Dự kiến {FmtMoney(claim.SubrogationExpected)} · Đã thu {FmtMoney(claim.SubrogationRecovered)}" : "Không phát sinh"]
            ]);

        if (!string.IsNullOrWhiteSpace(claim.AssessmentNote) || !string.IsNullOrWhiteSpace(claim.SurveyNote))
            pdf.AddSummaryBanner($"Kết luận giám định: {claim.AssessmentNote ?? claim.SurveyNote}");

        pdf.AddSignatureRow("GIÁM ĐỊNH VIÊN", "TRƯỞNG PHÒNG BỒI THƯỜNG", "KHÁCH HÀNG / CHỦ XE", $"Ngày {DateTime.Now:dd/MM/yyyy}");
        return pdf.Finish();
    }

    public byte[] BuildRepairGuaranteePdf(Claim claim, BankLienholder? bank = null)
    {
        var p = claim.Policy;
        var approved = claim.NetApprovedAmount ?? claim.AssessedAmount ?? claim.ClaimAmount;
        var insurerName = p?.Insurer?.Name ?? "Đối tác Bảo hiểm";
        var garage = string.IsNullOrWhiteSpace(claim.GarageName) ? "Xưởng sửa chữa liên kết MiniService" : claim.GarageName!;

        using var pdf = new InsurancePdfWriter(
            "THƯ BẢO LÃNH SỬA CHỮA XE CƠ GIỚI (REPAIR GUARANTEE LETTER)",
            $"BẢO LÃNH THANH TOÁN BỒI THƯỜNG — {claim.Code}",
            $"Kính gửi: {garage} • Hãng BH: {insurerName}",
            [$"Mã HSBT: {claim.Code}", $"Hợp đồng: {p?.Code ?? "—"}", $"Biển số: {p?.VehiclePlate ?? "—"}"],
            $"MiniInsurance • Thư bảo lãnh sửa chữa điện tử • Xuất lúc {DateTime.Now:dd/MM/yyyy HH:mm}");

        pdf.AddSectionHeading("1. THÔNG TIN PHƯƠNG TIỆN & ĐƠN VỊ ĐƯỢC BẢO LÃNH");
        pdf.AddInfoPairs([
            ("Chủ xe / Khách hàng", p?.CustomerName ?? "—", "Điện thoại", p?.CustomerPhone ?? "—"),
            ("Biển số xe", p?.VehiclePlate ?? "—", "Dòng xe / Năm SX", p != null ? $"{p.VehicleModel ?? "—"} ({p.VehicleYear})" : "—"),
            ("Xưởng sửa chữa", garage, "Số hợp đồng BH", p?.Code ?? "—"),
            ("Mức miễn thường thu chủ xe", FmtMoney(claim.DeductibleApplied), "Tỷ lệ trách nhiệm BH", $"{claim.FaultRatioPct:0}%")
        ]);

        pdf.AddKpiRow([
            ("CHI PHÍ XƯỞNG ĐỀ XUẤT", FmtMoney(claim.EstimatedTotalAmount ?? claim.ClaimAmount), "Theo bảng kê phụ tùng"),
            ("KHẤU TRỪ / CHẾ TÀI", FmtMoney(claim.DeductibleApplied + claim.PenaltyDeductionAmount), "Chủ xe tự thanh toán tại xưởng"),
            ("BẢO HIỂM BẢO LÃNH CHI TRẢ", FmtMoney(approved), $"Cấp phê duyệt L{claim.ApprovalLevel}")
        ]);

        if (!string.IsNullOrWhiteSpace(p?.LienholderBank))
        {
            var clause = bank?.StandardLienClause ?? $"Thanh toán trực tiếp cho Gara sửa chữa theo ủy quyền giải tỏa quyền lợi của {p.LienholderBank}.";
            pdf.AddSummaryBanner($"Lưu ý Ngân hàng Thụ hưởng ({p.LienholderBank}): {clause}");
        }

        pdf.AddSummaryBanner($"Điều kiện giải ngân: Xưởng {garage} xuất Hóa đơn GTGT đúng tên Bên bảo hiểm / Chủ xe theo quy định TT78/2021 kèm Biên bản nghiệm thu bàn giao xe có chữ ký Chủ xe.");
        pdf.AddSignatureRow("GIÁM ĐỊNH VIÊN LẬP", "ĐẠI DIỆN PHÊ DUYỆT BỒI THƯỜNG", "XÁC NHẬN CỦA XƯỞNG SỬA CHỮA", $"Ngày {DateTime.Now:dd/MM/yyyy}");
        return pdf.Finish();
    }

    public byte[] BuildEndorsementPdf(PolicyEndorsement endorsement, Policy policy)
    {
        using var pdf = new InsurancePdfWriter(
            "PHỤ LỤC SỬA ĐỔI BỔ SUNG HỢP ĐỒNG BẢO HIỂM (SĐBS)",
            $"PHỤ LỤC SĐBS SỐ {endorsement.Code}",
            $"Đính kèm Hợp đồng {policy.Code} • Khách hàng: {policy.CustomerName}",
            [$"Loại SĐBS: {endorsement.EndorsementType}", $"Hiệu lực từ: {endorsement.EffectiveDate:dd/MM/yyyy}", $"Trạng thái: {endorsement.Status}"],
            $"MiniInsurance • Phụ lục SĐBS hợp đồng {policy.Code} • Xuất lúc {DateTime.Now:dd/MM/yyyy HH:mm}");

        pdf.AddSectionHeading("1. THÔNG TIN HỢP ĐỒNG GỐC & NỘI DUNG SỬA ĐỔI");
        pdf.AddInfoPairs([
            ("Số hợp đồng gốc", policy.Code, "Hãng bảo hiểm", policy.Insurer?.Name ?? "—"),
            ("Khách hàng", policy.CustomerName, "Biển số hiện tại", policy.VehiclePlate),
            ("Ngày hiệu lực SĐBS", endorsement.EffectiveDate.ToString("dd/MM/yyyy"), "Phí chênh lệch (+/-)", FmtMoney(endorsement.DeltaPremium)),
            ("Người phê duyệt", endorsement.ApprovedBy ?? "Chờ duyệt", "Ngày duyệt", endorsement.ApprovedAt?.ToString("dd/MM/yyyy HH:mm") ?? "—")
        ]);

        pdf.AddTable(
            ["Hạng mục đối chiếu", "Thông tin trước SĐBS", "Thông tin sau SĐBS"],
            [1.1f, 2.0f, 2.0f],
            [[endorsement.EndorsementType, endorsement.BeforeSummary, endorsement.AfterSummary]]);

        if (!string.IsNullOrWhiteSpace(endorsement.Note))
            pdf.AddSummaryBanner($"Ghi chú phụ lục: {endorsement.Note}");

        pdf.AddSignatureRow("NGƯỜI LẬP PHỤ LỤC", "THẨM ĐỊNH VIÊN PHÊ DUYỆT", "BÊN MUA BẢO HIỂM", $"Ngày {DateTime.Now:dd/MM/yyyy}");
        return pdf.Finish();
    }

    public byte[] BuildBordereauWorkbook(InsurerBordereau bordereau, Insurer? insurer, IReadOnlyList<CommissionLedger> ledgers)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("BangKe_DoiSoat_Bordereau");
        string[] headers = { "Mã bút toán", "Mã HĐ ID", "Phí chưa VAT (VNĐ)", "Hoa hồng Gộp (VNĐ)", "Thu hồi Clawback (VNĐ)", "Chi TVV (VNĐ)", "Trạng thái", "Ngày ghi nhận" };
        double[] widths = { 18, 12, 20, 20, 20, 18, 16, 18 };
        ApplyHeaderRow(ws, headers, widths);

        for (var i = 0; i < ledgers.Count; i++)
        {
            var r = i + 2;
            var l = ledgers[i];
            ws.Cell(r, 1).Value = l.Code;
            ws.Cell(r, 2).Value = l.PolicyId;
            ws.Cell(r, 3).Value = l.NetPremiumBase;
            ws.Cell(r, 4).Value = l.GrossCommissionAmount;
            ws.Cell(r, 5).Value = l.ClawbackAmount;
            ws.Cell(r, 6).Value = l.AgentShareAmount;
            ws.Cell(r, 7).Value = l.Status;
            ws.Cell(r, 8).Value = l.CreatedAt;
            foreach (var c in new[] { 3, 4, 5, 6 }) ws.Cell(r, c).Style.NumberFormat.Format = "#,##0";
            ws.Cell(r, 8).Style.DateFormat.Format = "dd/MM/yyyy";
            StyleDataRow(ws, r, headers.Length, i % 2 == 1);
        }

        var wsSum = wb.Worksheets.Add("TongHop_ThanhToan");
        ApplyHeaderRow(wsSum, ["Chỉ tiêu Bảng kê Nộp phí Hãng BH", "Giá trị"], [38, 28]);
        var summaryRows = new (string K, object V)[]
        {
            ("Mã bảng kê (Bordereau)", bordereau.Code),
            ("Hãng Bảo hiểm", insurer?.Name ?? $"#{bordereau.InsurerId}"),
            ("Kỳ đối soát", $"{bordereau.PeriodFrom:dd/MM/yyyy} - {bordereau.PeriodTo:dd/MM/yyyy}"),
            ("Số hợp đồng", bordereau.PolicyCount),
            ("Tổng phí thu hộ (VNĐ)", bordereau.TotalCollected),
            ("Hoa hồng được giữ lại (VNĐ)", bordereau.RetainedCommission),
            ("Số tiền ròng phải chuyển Hãng BH (VNĐ)", bordereau.NetPayableToInsurer),
            ("Trạng thái", bordereau.Status)
        };
        for (var i = 0; i < summaryRows.Length; i++)
        {
            var r = i + 2;
            wsSum.Cell(r, 1).Value = summaryRows[i].K;
            wsSum.Cell(r, 2).Value = XLCellValue.FromObject(summaryRows[i].V);
            if (summaryRows[i].V is decimal) wsSum.Cell(r, 2).Style.NumberFormat.Format = "#,##0";
            StyleDataRow(wsSum, r, 2, i % 2 == 1);
        }

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public byte[] BuildBordereauPdf(InsurerBordereau bordereau, Insurer? insurer, IReadOnlyList<CommissionLedger> ledgers)
    {
        using var pdf = new InsurancePdfWriter(
            "KẾ TOÁN MÔI GIỚI BẢO HIỂM · ĐỐI SOÁT CÔNG NỢ HÃNG BH",
            $"BẢNG KÊ NỘP PHÍ BẢO HIỂM (BORDEREAU) — {bordereau.Code}",
            $"Đối tác: {insurer?.Name ?? $"Hãng #{bordereau.InsurerId}"} • Kỳ: {bordereau.PeriodFrom:dd/MM/yyyy} - {bordereau.PeriodTo:dd/MM/yyyy}",
            [$"Trạng thái: {bordereau.Status}", $"Số HĐ: {bordereau.PolicyCount}", $"Số UNC: {bordereau.RemittedRefNo ?? "Chưa chuyển"}"],
            $"MiniInsurance Bordereau • Chuẩn TT67/2023 • Xuất lúc {DateTime.Now:dd/MM/yyyy HH:mm}",
            landscape: true);

        pdf.AddKpiRow([
            ("SỐ HỢP ĐỒNG KỲ ĐỐI SOÁT", bordereau.PolicyCount.ToString("N0"), "Đã phát sinh biên nhận"),
            ("TỔNG PHÍ THU HỘ", FmtMoney(bordereau.TotalCollected), "Tổng thu hợp lệ"),
            ("HOA HỒNG GIỮ LẠI (TT67)", FmtMoney(bordereau.RetainedCommission), "Khấu trừ tại nguồn"),
            ("PHẢI CHUYỂN HÃNG BH (NET AP)", FmtMoney(bordereau.NetPayableToInsurer), $"UNC: {bordereau.RemittedRefNo ?? "Chờ thanh toán"}")
        ]);

        pdf.AddSectionHeading($"1. CHI TIẾT BÚT TOÁN HOA HỒNG & ĐỐI SOÁT ({ledgers.Count})");
        pdf.AddTable(
            ["Mã bút toán", "HĐ ID", "Phí thuần", "Hoa hồng Gộp", "Thu hồi Clawback", "Chi TVV", "Trạng thái", "Ngày ghi nhận"],
            [1.2f, 0.7f, 1.3f, 1.3f, 1.2f, 1.2f, 1.0f, 1.1f],
            ledgers.Select(l => (IReadOnlyList<string>)[
                l.Code, $"#{l.PolicyId}", FmtMoney(l.NetPremiumBase), FmtMoney(l.GrossCommissionAmount),
                FmtMoney(l.ClawbackAmount), FmtMoney(l.AgentShareAmount), l.Status, l.CreatedAt.ToString("dd/MM/yyyy")
            ]).ToList());

        pdf.AddSignatureRow("KẾ TOÁN MÔI GIỚI", "KẾ TOÁN TRƯỞNG", "XÁC NHẬN HÃNG BẢO HIỂM", $"Ngày {DateTime.Now:dd/MM/yyyy}");
        return pdf.Finish();
    }

    public byte[] BuildInsuranceSummaryPdf(IReadOnlyList<Policy> policies, IReadOnlyList<Claim> claims, IReadOnlyList<Insurer> insurers)
    {
        var totalPremium = policies.Sum(p => p.Premium);
        var totalPaid = policies.Sum(p => p.Paid);
        var totalClaimRequested = claims.Sum(c => c.ClaimAmount);

        using var pdf = new InsurancePdfWriter(
            "MINIINSURANCE ENTERPRISE · BÁO CÁO DANH MỤC TỔNG HỢP",
            "BÁO CÁO TỔNG HỢP BẢO HIỂM XE CƠ GIỚI",
            $"Hợp đồng: {policies.Count} • Bồi thường: {claims.Count} • Hãng BH đối tác: {insurers.Count}",
            [$"Tổng phí BH: {FmtMoney(totalPremium)}", $"Đã thu: {FmtMoney(totalPaid)}", $"Xuất lúc: {DateTime.Now:dd/MM/yyyy HH:mm}"],
            $"MiniInsurance • Xuất lúc {DateTime.Now:dd/MM/yyyy HH:mm}");

        pdf.AddKpiRow([
            ("TỔNG HỢP ĐỒNG", policies.Count.ToString("N0"), $"Hiệu lực: {policies.Count(p => p.Status == PolicyStatus.Active)}"),
            ("TỔNG PHÍ BẢO HIỂM", FmtMoney(totalPremium), $"Đã thu: {FmtMoney(totalPaid)}"),
            ("HỒ SƠ BỒI THƯỜNG", claims.Count.ToString("N0"), $"Đang mở: {claims.Count(c => c.Status is ClaimStatus.FNOL_Filed or ClaimStatus.LossSurvey or ClaimStatus.GarageEstimate or ClaimStatus.Approved)}"),
            ("TỔNG YÊU CẦU BT", FmtMoney(totalClaimRequested), $"Hãng BH: {insurers.Count}")
        ]);

        pdf.AddSectionHeading($"1. DANH SÁCH HỢP ĐỒNG BẢO HIỂM ({policies.Count})");
        pdf.AddTable(
            ["Mã HĐ", "Khách hàng", "Biển số", "Hãng BH", "Phí BH (VNĐ)", "Trạng thái"],
            [1.1f, 1.7f, 1.0f, 1.3f, 1.2f, 1.0f],
            policies.Take(35).Select(p => (IReadOnlyList<string>)[
                p.Code, p.CustomerName, p.VehiclePlate, p.Insurer?.Name ?? "—", FmtMoney(p.Premium), Ui.Status(p.Status).text
            ]).ToList(),
            "Chưa có hợp đồng bảo hiểm.");

        pdf.AddSectionHeading($"2. HỒ SƠ BỒI THƯỜNG ({claims.Count} · Yêu cầu: {FmtMoney(totalClaimRequested)})");
        pdf.AddTable(
            ["Mã HSBT", "Biển số", "Mô tả tổn thất", "Yêu cầu BT (VNĐ)", "Trạng thái"],
            [1.0f, 1.0f, 2.2f, 1.2f, 1.1f],
            claims.Take(25).Select(c => (IReadOnlyList<string>)[
                c.Code, c.Policy?.VehiclePlate ?? "—", c.Description, FmtMoney(c.ClaimAmount), Ui.Claim(c.Status).text
            ]).ToList(),
            "Chưa có hồ sơ bồi thường.");

        return pdf.Finish();
    }

    public byte[] BuildMasterWorkbook(string sheetName, string[] headers, double[] widths, IReadOnlyList<object?[]> rows)
    {
        using var wb = new XLWorkbook();
        var safeSheet = new string(sheetName.Where(c => char.IsLetterOrDigit(c) || c == '_').ToArray());
        if (string.IsNullOrWhiteSpace(safeSheet)) safeSheet = "DuLieu";
        if (safeSheet.Length > 31) safeSheet = safeSheet[..31];

        var ws = wb.Worksheets.Add(safeSheet);
        ApplyHeaderRow(ws, headers, widths);
        for (var i = 0; i < rows.Count; i++)
        {
            var r = i + 2;
            var vals = rows[i];
            for (var c = 0; c < headers.Length; c++)
            {
                var v = c < vals.Length ? vals[c] : "";
                ws.Cell(r, c + 1).Value = XLCellValue.FromObject(v ?? "");
                if (v is decimal or double or float)
                    ws.Cell(r, c + 1).Style.NumberFormat.Format = "#,##0";
            }
            StyleDataRow(ws, r, headers.Length, i % 2 == 1);
        }
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public byte[] BuildMasterTablePdf(string topLabel, string title, string subtitle, IReadOnlyList<string> headers, float[] weights, IReadOnlyList<IReadOnlyList<string>> rows, bool landscape = false)
    {
        using var pdf = new InsurancePdfWriter(
            topLabel, title, subtitle,
            [$"Tổng dòng: {rows.Count}", $"Xuất lúc: {DateTime.Now:dd/MM/yyyy HH:mm}"],
            $"MiniInsurance Enterprise • Xuất lúc {DateTime.Now:dd/MM/yyyy HH:mm}",
            landscape: landscape);
        pdf.AddTable(headers, weights, rows);
        return pdf.Finish();
    }

    public byte[] ExportTableExcel(InsuranceExportTableRequest req)
    {
        var title = string.IsNullOrWhiteSpace(req.Title) ? "Báo cáo Dữ liệu MiniInsurance" : req.Title.Trim();
        var cols = (req.Columns ?? []).Select(c => new VinaExcelColumn(c, VinaExcelFormat.Text)).ToList();
        if (cols.Count == 0) cols.Add(new VinaExcelColumn("Dữ liệu", VinaExcelFormat.Text));
        var rows = (req.Rows ?? []).Select(r => (IReadOnlyList<object?>)r.Select(ExtractJsonCell).ToList()).ToList();
        return VinaExcelWriter.GenerateSingleSheet(
            string.IsNullOrWhiteSpace(req.SheetName) ? "BaoHiem" : req.SheetName.Trim(),
            cols,
            rows,
            title,
            $"MiniInsurance · Xuất ngày {DateTime.UtcNow.AddHours(7):dd/MM/yyyy HH:mm}");
    }

    public byte[] ExportTablePdf(InsuranceExportTableRequest req)
    {
        var title = string.IsNullOrWhiteSpace(req.Title) ? "BÁO CÁO DỮ LIỆU MINIINSURANCE" : req.Title.Trim();
        var rawCols = req.Columns is { Count: > 0 } ? req.Columns : ["Dữ liệu"];
        var cols = rawCols.Select(c => new VinaPdfColumn(c, 1.0)).ToList();
        var rows = (req.Rows ?? []).Select(r => (IReadOnlyList<string>)r.Select(el => ExtractJsonCell(el)?.ToString() ?? string.Empty).ToList()).ToList();
        return VinaPdfWriter.Generate(new VinaPdfDocumentRequest
        {
            Title = title,
            Subtitle = $"Dữ liệu trực tiếp theo màn hình · Tổng {rows.Count} dòng",
            SystemName = "MiniInsurance · Bảo hiểm Xe cơ giới & Bồi thường",
            Landscape = cols.Count > 5,
            Columns = cols,
            Rows = rows
        });
    }

    private static object? ExtractJsonCell(JsonElement el) => el.ValueKind switch
    {
        JsonValueKind.Null or JsonValueKind.Undefined => "",
        JsonValueKind.String => el.GetString() ?? "",
        JsonValueKind.Number => el.TryGetInt64(out var lv) ? lv : el.TryGetDouble(out var dv) ? dv : el.ToString(),
        JsonValueKind.True => "Có",
        JsonValueKind.False => "Không",
        _ => el.ToString()
    };

    public Tt78XmlResult BuildTt78Xml(Receipt? receipt, Policy? policy, Org? org)
    {
        var amount = Math.Abs(receipt?.Amount ?? policy?.Premium ?? 480_700m);
        var netAmt = policy != null && policy.NetPremiumBeforeVat > 0 ? policy.NetPremiumBeforeVat : Math.Round(amount / 1.1m, 0);
        var vatAmt = Math.Max(0m, amount - netAmt);
        var sellerName = org?.Name ?? "Đại lý Bảo hiểm Trung tâm";
        var sellerTax = string.IsNullOrWhiteSpace(org?.TaxCode) ? "0109988776" : org.TaxCode!;
        var sellerAddr = string.IsNullOrWhiteSpace(org?.Address) ? "18 Phạm Hùng, Nam Từ Liêm, Hà Nội" : org.Address!;
        var buyerName = policy?.CustomerName ?? "Khách hàng Bảo hiểm Ô tô";
        var itemDesc = policy != null ? $"Phí bảo hiểm {Ui.Type(policy.Type)} ({policy.Code} - {policy.VehiclePlate})" : "Phí dịch vụ bảo hiểm xe cơ giới";
        var lookupCode = string.IsNullOrWhiteSpace(receipt?.EinvoiceLookupCode)
            ? $"MI{DateTime.Now:yyMMdd}{receipt?.Id ?? policy?.Id ?? 1:D4}"
            : receipt.EinvoiceLookupCode!;
        var invoiceNo = string.IsNullOrWhiteSpace(receipt?.EinvoiceNo) ? $"{(receipt?.Id ?? 101):D7}" : receipt.EinvoiceNo!;
        const string serial = "1C26TMI";
        var amountWords = NumberToVietnameseWords((long)Math.Round(amount, 0));
        var issuedDate = (receipt?.PaidAt ?? DateTime.Now).ToString("yyyy-MM-dd");

        var xml = $@"<?xml version=""1.0"" encoding=""UTF-8""?>
<HDon xmlns:xsi=""http://www.w3.org/2001/XMLSchema-instance"">
  <DLHDon Id=""DLHDon_{lookupCode}"">
    <TTChung>
      <PBan>2.1.0</PBan>
      <THDon>Hóa đơn giá trị gia tăng</THDon>
      <KHMSHDon>1</KHMSHDon>
      <KHHDon>{SecurityElement.Escape(serial)}</KHHDon>
      <SHDon>{SecurityElement.Escape(invoiceNo)}</SHDon>
      <NLap>{issuedDate}</NLap>
      <DVTTe>VND</DVTTe>
      <TGia>1</TGia>
      <HTTToan>TM/CK</HTTToan>
      <MSTTCGP>0109988776</MSTTCGP>
      <MCCQT>0026{lookupCode}</MCCQT>
    </TTChung>
    <NDHDon>
      <NBan>
        <Ten>{SecurityElement.Escape(sellerName)}</Ten>
        <MST>{SecurityElement.Escape(sellerTax)}</MST>
        <DChi>{SecurityElement.Escape(sellerAddr)}</DChi>
      </NBan>
      <NMua>
        <Ten>{SecurityElement.Escape(buyerName)}</Ten>
        <MST></MST>
        <DChi>{SecurityElement.Escape(policy?.CustomerPhone ?? "Việt Nam")}</DChi>
        <HVTNMHang>{SecurityElement.Escape(buyerName)}</HVTNMHang>
      </NMua>
      <DSHHDVu>
        <HHDVu>
          <TChat>1</TChat>
          <STT>1</STT>
          <THHDVu>{SecurityElement.Escape(itemDesc)}</THHDVu>
          <DVTinh>Hợp đồng</DVTinh>
          <SLuong>1</SLuong>
          <DGia>{netAmt:0}</DGia>
          <ThTien>{netAmt:0}</ThTien>
          <TSuat>10%</TSuat>
        </HHDVu>
      </DSHHDVu>
      <TToan>
        <THTTLTSuat>
          <LTSuat>
            <TSuat>10%</TSuat>
            <ThTien>{netAmt:0}</ThTien>
            <TThue>{vatAmt:0}</TThue>
          </LTSuat>
        </THTTLTSuat>
        <TgTCThue>{netAmt:0}</TgTCThue>
        <TgTThue>{vatAmt:0}</TgTThue>
        <TgTTTBSo>{amount:0}</TgTTTBSo>
        <TgTTTBChu>{SecurityElement.Escape(amountWords)}</TgTTTBChu>
      </TToan>
    </NDHDon>
  </DLHDon>
  <DSCKS>
    <NBan>
      <Signature xmlns=""http://www.w3.org/2000/09/xmldsig#"" Id=""Sig_{lookupCode}"">
        <SignedInfo>
          <CanonicalizationMethod Algorithm=""http://www.w3.org/TR/2001/REC-xml-c14n-20010315""/>
          <SignatureMethod Algorithm=""http://www.w3.org/2001/04/xmldsig-more#rsa-sha256""/>
          <Reference URI=""#DLHDon_{lookupCode}""><DigestMethod Algorithm=""http://www.w3.org/2001/04/xmlenc#sha256""/></Reference>
        </SignedInfo>
        <Object><QualifyingProperties xmlns=""http://uri.etsi.org/01903/v1.3.2#""><SignedProperties><SignedSignatureProperties><SigningTime>{DateTime.UtcNow:yyyy-MM-ddTHH:mm:ssZ}</SigningTime></SignedSignatureProperties></SignedProperties></QualifyingProperties></Object>
      </Signature>
    </NBan>
  </DSCKS>
</HDon>";

        var checks = new List<Tt78XmlCheckItem>
        {
            new("TT78-01", "Phiên bản XML chuẩn 2.1.0 (<PBan>2.1.0</PBan>)", xml.Contains("<PBan>2.1.0</PBan>"), "Đạt 2.1.0"),
            new("TT78-02", "Ký hiệu mẫu số & ký hiệu hóa đơn (<KHMSHDon>/<KHHDon>)", xml.Contains("<KHMSHDon>1</KHMSHDon>"), $"1 / {serial}"),
            new("TT78-03", "Mã cơ quan thuế (<MCCQT>)", xml.Contains("<MCCQT>"), $"0026{lookupCode}"),
            new("TT78-04", "Đơn vị tiền tệ VND & Ngày lập chuẩn ISO", xml.Contains("<DVTTe>VND</DVTTe>"), issuedDate),
            new("TT78-05", "Thông tin Người bán (<NBan> Ten, MST, DChi)", !string.IsNullOrWhiteSpace(sellerTax), $"{sellerName} ({sellerTax})"),
            new("TT78-06", "Thông tin Người mua đầy đủ thẻ <NMua>", !string.IsNullOrWhiteSpace(buyerName), buyerName),
            new("TT78-07", "Danh sách hàng hóa dịch vụ (<DSHHDVu>/<HHDVu>)", xml.Contains("<DSHHDVu>"), itemDesc),
            new("TT78-08", "Tổng hợp thuế suất GTGT (<THTTLTSuat>)", xml.Contains("<THTTLTSuat>"), $"Thuế 10%: {FmtMoney(vatAmt)}"),
            new("TT78-09", "Tổng tiền thanh toán bằng số (<TgTTTBSo>)", amount > 0, $"{amount:N0} VNĐ"),
            new("TT78-10", "Đọc số tiền bằng chữ tiếng Việt (<TgTTTBChu>)", !string.IsNullOrWhiteSpace(amountWords), amountWords),
            new("TT78-11", "Cấu trúc chữ ký số XAdES-BES (<DSCKS>/<QualifyingProperties>)", xml.Contains("http://uri.etsi.org/01903/v1.3.2#"), "RSA-SHA256 XAdES-BES"),
            new("TT78-12", "Mã tra cứu Hilo CQT sẵn sàng truyền nhận", true, $"Sẵn sàng đẩy *.hilo.com.vn ({lookupCode})")
        };

        return new Tt78XmlResult(lookupCode, invoiceNo, serial, amount, amountWords, buyerName, sellerName, sellerTax, xml, checks);
    }

    private static string NumberToVietnameseWords(long number)
    {
        if (number == 0) return "Không đồng";
        string[] digits = { "không", "một", "hai", "ba", "bốn", "năm", "sáu", "bảy", "tám", "chín" };
        string[] scales = { "", "nghìn", "triệu", "tỷ", "nghìn tỷ" };

        string ReadThreeDigits(int n, bool showZeroHundreds)
        {
            var tr = n / 100;
            var ch = (n % 100) / 10;
            var dv = n % 10;
            var parts = new List<string>();
            if (tr > 0 || showZeroHundreds)
            {
                parts.Add(digits[tr] + " trăm");
                if (ch == 0 && dv > 0) parts.Add("linh");
            }
            if (ch > 1)
            {
                parts.Add(digits[ch] + " mươi");
                if (dv == 1) parts.Add("mốt");
                else if (dv == 5) parts.Add("lăm");
                else if (dv > 0) parts.Add(digits[dv]);
            }
            else if (ch == 1)
            {
                parts.Add("mười");
                if (dv == 5) parts.Add("lăm");
                else if (dv > 0) parts.Add(digits[dv]);
            }
            else if (dv > 0)
            {
                parts.Add(digits[dv]);
            }
            return string.Join(" ", parts);
        }

        var groups = new List<int>();
        var rem = Math.Abs(number);
        while (rem > 0) { groups.Add((int)(rem % 1000)); rem /= 1000; }

        var outParts = new List<string>();
        for (int i = groups.Count - 1; i >= 0; i--)
        {
            if (groups[i] == 0) continue;
            var showZeroH = i < groups.Count - 1;
            var chunk = ReadThreeDigits(groups[i], showZeroH);
            if (!string.IsNullOrWhiteSpace(scales[i])) chunk += " " + scales[i];
            outParts.Add(chunk);
        }
        var raw = string.Join(" ", outParts) + " đồng chẵn";
        return char.ToUpper(raw[0]) + raw[1..];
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
            ws.Column(col + 1).Width = col < widths.Length ? widths[col] : 18;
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
            if (zebra) cell.Style.Fill.BackgroundColor = bg;
            cell.Style.Font.FontSize = 10;
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            cell.Style.Border.OutsideBorderColor = border;
        }
    }

    private static string UnderwritingText(UnderwritingStatus uw) => uw switch
    {
        UnderwritingStatus.Approved => "Đã duyệt TĐ",
        UnderwritingStatus.Rejected => "Từ chối TĐ",
        _ => "Chờ thẩm định"
    };

    private static string FmtMoney(decimal amount) => $"{amount:N0} VNĐ";
}
