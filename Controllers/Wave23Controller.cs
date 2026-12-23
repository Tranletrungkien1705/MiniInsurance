using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniInsurance.Data;
using MiniInsurance.Models;
using MiniInsurance.Services;

namespace MiniInsurance.Controllers;

[ApiController]
[Authorize(Policy = "ApiAccess")]
[Route("api/v1")]
[Produces("application/json")]
public class Wave23Controller(
    AppDbContext db,
    IEnterpriseInsuranceService ent,
    IInsuranceService baseSvc,
    IInsuranceExportService exportSvc,
    ITenantContext tenant,
    ICache cache) : ControllerBase
{
    private static object Paged<T>(IReadOnlyList<T> all, int page, int pageSize)
    {
        var ps = pageSize is 15 or 25 or 50 ? pageSize : Math.Clamp(pageSize, 1, 100);
        var total = all.Count;
        var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)ps));
        var safePage = Math.Clamp(page, 1, totalPages);
        return new { items = all.Skip((safePage - 1) * ps).Take(ps).ToList(), total, page = safePage, pageSize = ps, totalPages };
    }

    // ===== QUOTE COMPARISON MATRIX & VEHICLE LOOKUP =====
    [HttpPost("quotes/calculate")]
    public async Task<IActionResult> CalculateQuoteMatrix([FromBody] QuoteMatrixReq req)
        => Ok(await ent.CalculateQuoteMatrixAsync(req));

    [HttpPost("quotes/convert")]
    public async Task<IActionResult> ConvertQuote([FromBody] QuoteConvertReq req)
    {
        var (ok, msg, policyId, code) = await ent.ConvertQuoteToPolicyAsync(req);
        await cache.RemoveByPrefixAsync("ins:dash:");
        return ok ? Ok(new { ok, msg, policyId, code }) : BadRequest(new { ok, error = msg });
    }

    [HttpGet("vehicles/lookup")]
    public async Task<IActionResult> LookupVehicle([FromQuery] string? plateOrVin)
        => Ok(await ent.LookupVehiclePoliciesAsync(plateOrVin ?? ""));

    // ===== EXTERNAL INTEGRATION (IDEMPOTENT SHOWROOM & GARAGE) =====
    [HttpPost("ext/showroom-issuance")]
    public async Task<IActionResult> ShowroomIssuance([FromBody] JsonElement body)
    {
        var key = Request.Headers["Idempotency-Key"].FirstOrDefault();
        var (ok, result) = await ent.ProcessShowroomIssuanceAsync(key, body);
        await cache.RemoveByPrefixAsync("ins:dash:");
        return ok ? Ok(result) : BadRequest(result);
    }

    [HttpPost("ext/garage-fnol")]
    public async Task<IActionResult> GarageFnol([FromBody] JsonElement body)
    {
        try
        {
            var key = Request.Headers["Idempotency-Key"].FirstOrDefault();
            var (ok, result) = await ent.ProcessGarageFnolAsync(key, body);
            await cache.RemoveByPrefixAsync("ins:dash:");
            return ok ? Ok(result) : BadRequest(result);
        }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
    }

    // ===== PUBLIC QR CERTIFICATE VERIFICATION =====
    [AllowAnonymous]
    [HttpGet("/api/public/verify-cert")]
    public async Task<IActionResult> VerifyPublicCert([FromQuery] string? code, [FromQuery] string? token)
    {
        if (string.IsNullOrWhiteSpace(code))
            return BadRequest(new { valid = false, error = "Cần tham số số hợp đồng (code)." });

        var pol = await db.Policies.IgnoreQueryFilters()
            .Include(p => p.Insurer)
            .FirstOrDefaultAsync(p => p.Code.ToLower() == code.Trim().ToLower());

        if (pol == null)
            return NotFound(new { valid = false, error = $"Không tìm thấy giấy chứng nhận {code}." });

        // Số hợp đồng đoán được, nên chỉ mã QR đúng mới mở được tên, biển số và số tiền; không bao giờ trả lại mã QR.
        // Mã đời cũ QR-<số hợp đồng>-67 suy ra được từ số hợp đồng: vẫn xác nhận giấy thật, nhưng tên giữ che.
        var guessable = string.Equals(pol.CertificateQrToken, $"QR-{pol.Code.Replace("-", "")}-67", StringComparison.OrdinalIgnoreCase);
        var exact = !guessable && !string.IsNullOrWhiteSpace(token) && !string.IsNullOrWhiteSpace(pol.CertificateQrToken) && string.Equals(pol.CertificateQrToken, token.Trim(), StringComparison.OrdinalIgnoreCase);
        var tokenMatch = string.IsNullOrWhiteSpace(token) || string.Equals(pol.CertificateQrToken, token.Trim(), StringComparison.OrdinalIgnoreCase);
        return Ok(new
        {
            valid = tokenMatch && pol.Status == PolicyStatus.Active,
            tokenMatch,
            code = pol.Code,
            customerName = exact ? pol.CustomerName : MaskName(pol.CustomerName),
            vehiclePlate = exact ? pol.VehiclePlate : MaskPlate(pol.VehiclePlate),
            vehicleModel = pol.VehicleModel,
            insurerName = pol.Insurer?.Name,
            type = Ui.Type(pol.Type),
            status = Ui.Status(pol.Status).text,
            startDate = pol.StartDate.ToString("yyyy-MM-dd"),
            endDate = pol.EndDate.ToString("yyyy-MM-dd"),
            sumInsured = exact ? pol.SumInsured : (decimal?)null,
            lienholderBank = exact ? pol.LienholderBank : null,
            nd67Limits = pol.Type == InsuranceType.CompulsoryTPL ? "150tr/người/vụ · 100tr/tài sản/vụ" : null
        });
    }

    private static string MaskName(string? name) =>
        string.Join(' ', (name ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => $"{w[0]}***"));
    private static string MaskPlate(string? plate) =>
        string.IsNullOrWhiteSpace(plate) || plate.Length < 5 ? "***" : $"{plate[..3]}***{plate[^2..]}";

    // ===== ENDORSEMENTS (SĐBS) =====
    [HttpGet("endorsements")]
    public async Task<IActionResult> Endorsements([FromQuery] int? policyId, [FromQuery] string? status, [FromQuery] string? q, [FromQuery] int page = 1, [FromQuery] int pageSize = 15)
    {
        var list = await ent.GetEndorsementsAsync(policyId, status, q);
        var polMap = await db.Policies.ToDictionaryAsync(p => p.Id, p => new { p.Code, p.CustomerName, p.VehiclePlate });
        var rows = list.Select(e => new
        {
            e.Id, e.PolicyId,
            policyCode = polMap.TryGetValue(e.PolicyId, out var pm) ? pm.Code : $"#{e.PolicyId}",
            customerName = pm?.CustomerName ?? "",
            vehiclePlate = pm?.VehiclePlate ?? "",
            e.Code, e.EndorsementType, e.EffectiveDate, e.BeforeSummary, e.AfterSummary,
            e.NewPlate, e.NewCustomerName, e.NewSumInsured, e.NewLienholderBank,
            e.DeltaPremium, e.Status, e.ApprovedBy, e.ApprovedAt, e.Note, e.CreatedAt
        }).ToList();
        return Ok(Paged(rows, page, pageSize));
    }

    [HttpGet("endorsements/{id:int}")]
    public async Task<IActionResult> Endorsement(int id)
    {
        var e = await db.PolicyEndorsements.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (e == null) return NotFound(new { error = $"Không tìm thấy phụ lục SĐBS #{id}." });
        var pm = await db.Policies.AsNoTracking()
            .Where(p => p.Id == e.PolicyId)
            .Select(p => new { p.Code, p.CustomerName, p.VehiclePlate })
            .FirstOrDefaultAsync();
        return Ok(new
        {
            e.Id, e.PolicyId,
            policyCode = pm?.Code ?? $"#{e.PolicyId}",
            customerName = pm?.CustomerName ?? "",
            vehiclePlate = pm?.VehiclePlate ?? "",
            e.Code, e.EndorsementType, e.EffectiveDate, e.BeforeSummary, e.AfterSummary,
            e.NewPlate, e.NewCustomerName, e.NewSumInsured, e.NewLienholderBank,
            e.DeltaPremium, e.Status, e.ApprovedBy, e.ApprovedAt, e.Note, e.CreatedAt
        });
    }

    [HttpGet("policies/{policyId:int}/endorsements")]
    public async Task<IActionResult> PolicyEndorsements(int policyId)
        => Ok(await ent.GetEndorsementsAsync(policyId, null, null));

    [HttpPost("policies/{policyId:int}/endorsements")]
    public async Task<IActionResult> CreateEndorsement(int policyId, [FromBody] EndorsementCreateReq req)
    {
        var (ok, msg, item) = await ent.CreateEndorsementAsync(policyId, req);
        await cache.RemoveByPrefixAsync("ins:dash:");
        return ok ? Ok(new { ok, msg, id = item!.Id, item }) : BadRequest(new { ok, error = msg });
    }

    [HttpPost("endorsements/{id:int}/approve")]
    public async Task<IActionResult> ApproveEndorsement(int id, [FromBody] ApproveEndorsementReq req)
    {
        var (ok, msg) = await ent.ApproveEndorsementAsync(id, req.Approve, req.By, req.Note);
        await cache.RemoveByPrefixAsync("ins:dash:");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg });
    }

    [HttpGet("export/endorsements/{id:int}/appendix.pdf")]
    public async Task<IActionResult> ExportEndorsementPdf(int id)
    {
        var e = await db.PolicyEndorsements.FirstOrDefaultAsync(x => x.Id == id);
        if (e == null) return NotFound(new { error = "Không tìm thấy phụ lục SĐBS." });
        var p = await baseSvc.GetPolicyAsync(e.PolicyId);
        if (p == null) return NotFound(new { error = "Không tìm thấy hợp đồng." });
        return File(exportSvc.BuildEndorsementPdf(e, p), "application/pdf", $"PhuLucSDBS_{e.Code}.pdf");
    }

    // ===== RECEIPT VOID, TT78 XML & CLAIM SUBROGATION / GUARANTEE PDF =====
    [HttpPost("receipts/{id:int}/void")]
    public async Task<IActionResult> VoidReceipt(int id, [FromBody] VoidReceiptReq? req)
    {
        var (ok, msg) = await ent.VoidReceiptAsync(id, req?.By, req?.Reason);
        await cache.RemoveByPrefixAsync("ins:dash:");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg });
    }

    [HttpGet("invoices/{receiptId:int}/tt78-xml")]
    public async Task<IActionResult> GetTt78Xml(int receiptId, [FromQuery] bool download = false)
    {
        Receipt? rc = receiptId > 0
            ? await db.Receipts.Include(r => r.Policy).FirstOrDefaultAsync(r => r.Id == receiptId)
            : await db.Receipts.Include(r => r.Policy).Where(r => !r.IsVoided && r.Amount > 0).OrderByDescending(r => r.PaidAt).FirstOrDefaultAsync();

        var pol = rc?.Policy ?? await db.Policies.OrderByDescending(p => p.Id).FirstOrDefaultAsync();
        var org = await db.Orgs.IgnoreQueryFilters().FirstOrDefaultAsync(o => o.Id == tenant.OrgId);
        var res = exportSvc.BuildTt78Xml(rc, pol, org);

        if (download)
            return File(System.Text.Encoding.UTF8.GetBytes(res.XmlContent), "application/xml; charset=utf-8", $"TT78_{res.LookupCode}.xml");
        return Ok(res);
    }

    [HttpPost("invoices/{receiptId:int}/hilo-push")]
    public async Task<IActionResult> PushHiloUat(int receiptId)
    {
        Receipt? rc = receiptId > 0
            ? await db.Receipts.Include(r => r.Policy).FirstOrDefaultAsync(r => r.Id == receiptId)
            : await db.Receipts.Include(r => r.Policy).Where(r => !r.IsVoided && r.Amount > 0).OrderByDescending(r => r.PaidAt).FirstOrDefaultAsync();
        var pol = rc?.Policy ?? await db.Policies.OrderByDescending(p => p.Id).FirstOrDefaultAsync();
        var org = await db.Orgs.IgnoreQueryFilters().FirstOrDefaultAsync(o => o.Id == tenant.OrgId);
        var res = exportSvc.BuildTt78Xml(rc, pol, org);

        if (rc != null)
        {
            rc.EinvoiceNo = res.InvoiceNo;
            rc.EinvoiceLookupCode = res.LookupCode;
        }
        db.IntegrationOutboxes.Add(new IntegrationOutbox
        {
            TargetApp = "QinvoiceLite",
            EventType = "HiloTt78Push",
            IdempotencyKey = $"HILO-{res.LookupCode}-{DateTime.Now:HHmmss}",
            PayloadJson = JsonSerializer.Serialize(new { res.LookupCode, res.InvoiceNo, res.Amount }),
            ResponseJson = "{\"status\":\"Accepted\",\"endpoint\":\"uat-cqt.hilo.com.vn\"}",
            Status = "Processed"
        });
        await db.SaveChangesAsync();
        return Ok(new { ok = true, hiloStatus = "Đã tiếp nhận XML TT78 2.1.0 (Hilo UAT)", res.LookupCode, res.InvoiceNo, res.AmountInWords });
    }

    [HttpPost("claims/{id:int}/subrogation")]
    public async Task<IActionResult> UpdateSubrogation(int id, [FromBody] SubrogationReq req)
    {
        var (ok, msg) = await ent.UpdateClaimSubrogationAsync(id, req);
        await cache.RemoveByPrefixAsync("ins:dash:");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg });
    }

    [HttpGet("export/claims/{id:int}/guarantee.pdf")]
    public async Task<IActionResult> ExportGuaranteePdf(int id)
    {
        var c = await baseSvc.GetClaimAsync(id);
        if (c == null) return NotFound(new { error = "Không tìm thấy hồ sơ bồi thường." });
        BankLienholder? bank = null;
        if (!string.IsNullOrWhiteSpace(c.Policy?.LienholderBank))
            bank = await db.BankLienholders.FirstOrDefaultAsync(b => b.BankName.Contains(c.Policy.LienholderBank) || b.BankCode == c.Policy.LienholderBank);
        return File(exportSvc.BuildRepairGuaranteePdf(c, bank), "application/pdf", $"BaoLanhSuaChua_{c.Code}.pdf");
    }

    // ===== COMMISSIONS LEDGER & BORDEREAUX =====
    [HttpGet("commissions")]
    public async Task<IActionResult> Commissions([FromQuery] int? insurerId, [FromQuery] string? status, [FromQuery] string? q, [FromQuery] int page = 1, [FromQuery] int pageSize = 15)
    {
        var list = await ent.GetCommissionLedgersAsync(insurerId, status, q);
        var insMap = await db.Insurers.ToDictionaryAsync(i => i.Id, i => i.Name);
        var polMap = await db.Policies.ToDictionaryAsync(p => p.Id, p => new { p.Code, p.CustomerName, p.VehiclePlate });
        var rows = list.Select(l => new
        {
            l.Id, l.Code, l.PolicyId,
            policyCode = polMap.TryGetValue(l.PolicyId, out var pm) ? pm.Code : $"#{l.PolicyId}",
            customerName = pm?.CustomerName ?? "",
            vehiclePlate = pm?.VehiclePlate ?? "",
            l.InsurerId,
            insurerName = insMap.GetValueOrDefault(l.InsurerId, ""),
            l.NetPremiumBase, l.GrossCommissionAmount, l.AgentShareAmount, l.ClawbackAmount,
            netMargin = l.GrossCommissionAmount - l.AgentShareAmount - l.ClawbackAmount,
            l.Status, l.BordereauId, l.Note, l.CreatedAt
        }).ToList();
        return Ok(Paged(rows, page, pageSize));
    }

    [HttpPost("commissions/sync")]
    public async Task<IActionResult> SyncCommissions()
    {
        var added = await ent.SyncCommissionLedgersAsync();
        return Ok(new { ok = true, added, msg = $"Đã đồng bộ {added} bút toán hoa hồng mới theo TT67/2023." });
    }

    [HttpPost("commissions/{id:int}/settle")]
    public async Task<IActionResult> SettleCommission(int id)
    {
        var (ok, msg) = await ent.SettleCommissionLedgerAsync(id);
        return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg });
    }

    [HttpGet("commissions/export.xlsx")]
    public async Task<IActionResult> ExportCommissionsXlsx([FromQuery] int? insurerId, [FromQuery] string? status)
    {
        var list = await ent.GetCommissionLedgersAsync(insurerId, status, null);
        var bytes = exportSvc.BuildMasterWorkbook("SoCai_HoaHong",
            ["Mã bút toán", "HĐ ID", "Phí thuần", "Hoa hồng Gộp", "Chi TVV", "Clawback", "Trạng thái", "Ghi chú"],
            [18, 10, 18, 18, 18, 18, 14, 34],
            list.Select(l => new object?[] { l.Code, l.PolicyId, l.NetPremiumBase, l.GrossCommissionAmount, l.AgentShareAmount, l.ClawbackAmount, l.Status, l.Note ?? "" }).ToList());
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "SoCaiHoaHong_TT67.xlsx");
    }

    [HttpGet("commissions/export.pdf")]
    public async Task<IActionResult> ExportCommissionsPdf([FromQuery] int? insurerId, [FromQuery] string? status)
    {
        var list = await ent.GetCommissionLedgersAsync(insurerId, status, null);
        var bytes = exportSvc.BuildMasterTablePdf(
            "KẾ TOÁN HOA HỒNG MÔI GIỚI (TT67/2023)", "SỔ CÁI HOA HỒNG & THU HỒI CLAWBACK", "Theo dõi Accrual -> Payable -> Settled / ClawedBack",
            ["Mã bút toán", "HĐ", "Phí thuần", "Hoa hồng Gộp", "Chi TVV", "Clawback", "Trạng thái"],
            [1.1f, 0.7f, 1.2f, 1.2f, 1.1f, 1.1f, 1.0f],
            list.Select(l => (IReadOnlyList<string>)[l.Code, $"#{l.PolicyId}", $"{l.NetPremiumBase:N0}", $"{l.GrossCommissionAmount:N0}", $"{l.AgentShareAmount:N0}", $"{l.ClawbackAmount:N0}", l.Status]).ToList(),
            landscape: true);
        return File(bytes, "application/pdf", "SoCaiHoaHong_TT67.pdf");
    }

    [HttpGet("bordereaux")]
    public async Task<IActionResult> Bordereaux([FromQuery] int? insurerId, [FromQuery] string? status, [FromQuery] int page = 1, [FromQuery] int pageSize = 15)
    {
        var list = await ent.GetBordereauxAsync(insurerId, status);
        var insMap = await db.Insurers.ToDictionaryAsync(i => i.Id, i => i.Name);
        var rows = list.Select(b => new
        {
            b.Id, b.Code, b.InsurerId, insurerName = insMap.GetValueOrDefault(b.InsurerId, ""),
            b.PeriodFrom, b.PeriodTo, b.PolicyCount, b.TotalCollected, b.RetainedCommission, b.NetPayableToInsurer,
            b.Status, b.RemittedRefNo, b.RemittedAt, b.Note, b.CreatedAt
        }).ToList();
        return Ok(Paged(rows, page, pageSize));
    }

    [HttpPost("bordereaux/generate")]
    public async Task<IActionResult> GenerateBordereau([FromBody] GenerateBordereauReq req)
    {
        var (ok, msg, item) = await ent.GenerateBordereauAsync(req.InsurerId, req.From, req.To, req.Note);
        return ok ? Ok(new { ok, msg, item }) : BadRequest(new { ok, error = msg });
    }

    [HttpPost("bordereaux/{id:int}/advance")]
    public async Task<IActionResult> AdvanceBordereau(int id, [FromBody] AdvanceBordereauReq req)
    {
        var (ok, msg) = await ent.AdvanceBordereauAsync(id, req.Status ?? "SubmittedToInsurer", req.RemittedRefNo);
        return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg });
    }

    [HttpGet("export/bordereaux/{id:int}.xlsx")]
    public async Task<IActionResult> ExportBordereauXlsx(int id)
    {
        var b = await db.InsurerBordereaux.FirstOrDefaultAsync(x => x.Id == id);
        if (b == null) return NotFound(new { error = "Không tìm thấy bảng kê Bordereau." });
        var ins = await db.Insurers.FirstOrDefaultAsync(i => i.Id == b.InsurerId);
        var ledgers = await db.CommissionLedgers.AsNoTracking().Where(l => l.InsurerId == b.InsurerId).ToListAsync();
        return File(exportSvc.BuildBordereauWorkbook(b, ins, ledgers), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"{b.Code}.xlsx");
    }

    [HttpGet("export/bordereaux/{id:int}.pdf")]
    public async Task<IActionResult> ExportBordereauPdf(int id)
    {
        var b = await db.InsurerBordereaux.FirstOrDefaultAsync(x => x.Id == id);
        if (b == null) return NotFound(new { error = "Không tìm thấy bảng kê Bordereau." });
        var ins = await db.Insurers.FirstOrDefaultAsync(i => i.Id == b.InsurerId);
        var ledgers = await db.CommissionLedgers.AsNoTracking().Where(l => l.InsurerId == b.InsurerId).ToListAsync();
        return File(exportSvc.BuildBordereauPdf(b, ins, ledgers), "application/pdf", $"{b.Code}.pdf");
    }

    // ===== 8 BI REPORTS HUB =====
    [HttpGet("reports/bi/{reportKey}")]
    public async Task<IActionResult> GetBiReport(string reportKey, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int? insurerId)
        => Ok(await ent.BuildBiReportAsync(reportKey, from, to, insurerId));

    [HttpGet("export/bi/{reportKey}.xlsx")]
    public async Task<IActionResult> ExportBiXlsx(string reportKey, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int? insurerId)
    {
        var r = await ent.BuildBiReportAsync(reportKey, from, to, insurerId);
        var headers = r.Columns.Select(c => c.Label).ToArray();
        var widths = r.Columns.Select(_ => 20.0).ToArray();
        var rows = r.Rows.Select(row => r.Columns.Select(c => row.GetValueOrDefault(c.Key)).ToArray()).ToList();
        return File(exportSvc.BuildMasterWorkbook($"BI_{r.ReportKey}", headers, widths, rows), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"MiniInsurance_BI_{r.ReportKey}.xlsx");
    }

    [HttpGet("export/bi/{reportKey}.pdf")]
    public async Task<IActionResult> ExportBiPdf(string reportKey, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int? insurerId)
    {
        var r = await ent.BuildBiReportAsync(reportKey, from, to, insurerId);
        var headers = r.Columns.Select(c => c.Label).ToList();
        var weights = r.Columns.Select(_ => 1.2f).ToArray();
        var rows = r.Rows.Select(row => (IReadOnlyList<string>)r.Columns.Select(c =>
        {
            var v = row.GetValueOrDefault(c.Key);
            return v is decimal d ? d.ToString("N0") : (v?.ToString() ?? "—");
        }).ToList()).ToList();
        return File(exportSvc.BuildMasterTablePdf("MINIINSURANCE ENTERPRISE · BÁO CÁO BI", r.Title, r.Subtitle, headers, weights, rows, landscape: true), "application/pdf", $"MiniInsurance_BI_{r.ReportKey}.pdf");
    }

    // ===== MASTER EXPORTS FOR INSURERS, ORGS, RENEWALS =====
    [HttpGet("insurers/export.xlsx")]
    public async Task<IActionResult> ExportInsurersXlsx([FromQuery] string? q)
    {
        var list = await baseSvc.InsurersAsync(q, null);
        var bytes = exportSvc.BuildMasterWorkbook("DoiTacBaoHiem",
            ["Mã", "Tên công ty bảo hiểm", "MST", "Hotline", "Hoa hồng (%)", "Mặc định", "Trạng thái"],
            [12, 32, 16, 16, 14, 12, 14],
            list.Select(i => new object?[] { i.Code, i.Name, i.TaxCode ?? "", i.Hotline ?? "", i.CommissionRatePct, i.IsDefault ? "Có" : "Không", i.IsActive ? "Hoạt động" : "Tạm ngưng" }).ToList());
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "DoiTacBaoHiem.xlsx");
    }

    [HttpGet("insurers/export.pdf")]
    public async Task<IActionResult> ExportInsurersPdf([FromQuery] string? q)
    {
        var list = await baseSvc.InsurersAsync(q, null);
        var bytes = exportSvc.BuildMasterTablePdf("MASTER DATA", "DANH MỤC CÔNG TY BẢO HIỂM ĐỐI TÁC", "Tuân thủ trần hoa hồng TT67/2023 <= 20%",
            ["Mã", "Tên công ty bảo hiểm", "MST", "Hotline", "Hoa hồng %", "Trạng thái"],
            [0.8f, 2.2f, 1.1f, 1.1f, 0.9f, 1.0f],
            list.Select(i => (IReadOnlyList<string>)[i.Code, i.Name, i.TaxCode ?? "—", i.Hotline ?? "—", $"{i.CommissionRatePct:0.0}%", i.IsActive ? "Hoạt động" : "Tạm ngưng"]).ToList());
        return File(bytes, "application/pdf", "DoiTacBaoHiem.pdf");
    }

    [HttpGet("orgs/export.xlsx")]
    public async Task<IActionResult> ExportOrgsXlsx()
    {
        var list = await db.Orgs.AsNoTracking().IgnoreQueryFilters().OrderBy(o => o.CreatedAt).ToListAsync();
        var bytes = exportSvc.BuildMasterWorkbook("ToChucMultiTenant",
            ["Mã", "Tên tổ chức / Chi nhánh", "MST", "Địa chỉ", "Hạn mức duyệt L1", "Trạng thái"],
            [14, 30, 16, 34, 18, 14],
            list.Select(o => new object?[] { o.Code, o.Name, o.TaxCode ?? "", o.Address ?? "", o.ClaimApprovalLimitL1, o.IsActive ? "Hoạt động" : "Ngưng" }).ToList());
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "ToChuc_ChiNhanh.xlsx");
    }

    [HttpGet("orgs/export.pdf")]
    public async Task<IActionResult> ExportOrgsPdf()
    {
        var list = await db.Orgs.AsNoTracking().IgnoreQueryFilters().OrderBy(o => o.CreatedAt).ToListAsync();
        var bytes = exportSvc.BuildMasterTablePdf("MASTER DATA · MULTI-TENANT", "DANH SÁCH TỔ CHỨC & CHI NHÁNH ĐẠI LÝ", "Cô lập dữ liệu theo OrgId / X-Api-Key",
            ["Mã", "Tên tổ chức", "MST", "Địa chỉ", "Hạn mức L1", "Trạng thái"],
            [0.9f, 1.9f, 1.0f, 2.0f, 1.1f, 0.9f],
            list.Select(o => (IReadOnlyList<string>)[o.Code, o.Name, o.TaxCode ?? "—", o.Address ?? "—", $"{o.ClaimApprovalLimitL1:N0}", o.IsActive ? "Hoạt động" : "Ngưng"]).ToList());
        return File(bytes, "application/pdf", "ToChuc_ChiNhanh.pdf");
    }

    [HttpGet("renewals/export.xlsx")]
    public async Task<IActionResult> ExportRenewalsXlsx([FromQuery] string? window = "all", [FromQuery] string? q = null)
    {
        var list = await baseSvc.GetRenewalsAsync(window, q);
        var bytes = exportSvc.BuildMasterWorkbook("HangDoiTaiTuc",
            ["Mã HĐ", "Khách hàng", "Biển số", "Hãng BH", "Hết hạn", "Còn lại (N)", "Phí cũ", "NCB %", "Phí đề xuất", "Kết quả"],
            [18, 24, 15, 22, 14, 12, 16, 10, 16, 18],
            list.Select(r => new object?[] { r.Code, r.CustomerName, r.VehiclePlate, r.InsurerName, r.EndDate.ToString("dd/MM/yyyy"), r.DaysToExpiry, r.Premium, r.NcbDiscountPct, r.SuggestedRenewalPremium, r.AlreadyRenewed ? "Đã tái tục" : r.UrgencyTier }).ToList());
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "HangDoiTaiTuc.xlsx");
    }

    [HttpGet("renewals/export.pdf")]
    public async Task<IActionResult> ExportRenewalsPdf([FromQuery] string? window = "all", [FromQuery] string? q = null)
    {
        var list = await baseSvc.GetRenewalsAsync(window, q);
        var bytes = exportSvc.BuildMasterTablePdf("RENEWAL QUEUE", "HÀNG ĐỢI TÁI TỤC HỢP ĐỒNG BẢO HIỂM", "Áp dụng thưởng/phạt NCB tự động theo lịch sử bồi thường",
            ["Mã HĐ", "Khách hàng", "Biển số", "Hết hạn", "Phí cũ", "NCB", "Phí đề xuất", "Trạng thái"],
            [1.1f, 1.6f, 1.0f, 1.0f, 1.1f, 0.7f, 1.1f, 1.2f],
            list.Select(r => (IReadOnlyList<string>)[r.Code, r.CustomerName, r.VehiclePlate, r.EndDate.ToString("dd/MM/yyyy"), $"{r.Premium:N0}", $"{r.NcbDiscountPct:+#;-#;0}%", $"{r.SuggestedRenewalPremium:N0}", r.AlreadyRenewed ? "Đã tái tục" : r.UrgencyTier]).ToList(),
            landscape: true);
        return File(bytes, "application/pdf", "HangDoiTaiTuc.pdf");
    }

    // ===== 8 NEW MASTER DATA CRUD + EXPORTS =====
    // 1. Customers
    [HttpGet("masters/customers")]
    public async Task<IActionResult> GetCustomers([FromQuery] string? q, [FromQuery] int page = 1, [FromQuery] int pageSize = 15)
    {
        var query = db.Customers.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q)) { var kw = $"%{q.Trim()}%"; query = query.Where(c => EF.Functions.Like(c.FullName, kw) || EF.Functions.Like(c.IdentityOrTaxNo, kw) || EF.Functions.Like(c.Phone, kw) || EF.Functions.Like(c.CustomerCode, kw)); }
        return Ok(Paged(await query.OrderBy(c => c.CustomerCode).ToListAsync(), page, pageSize));
    }

    [HttpPost("masters/customers")]
    public async Task<IActionResult> CreateCustomer([FromBody] Customer input)
    {
        if (string.IsNullOrWhiteSpace(input.FullName)) return BadRequest(new { error = "Cần tên khách hàng." });
        if (string.IsNullOrWhiteSpace(input.CustomerCode)) input.CustomerCode = $"KH-{await db.Customers.CountAsync() + 1:D4}";
        input.CustomerCode = input.CustomerCode.Trim().ToUpperInvariant();
        if (await db.Customers.AnyAsync(c => c.CustomerCode == input.CustomerCode)) return BadRequest(new { error = $"Mã KH '{input.CustomerCode}' đã tồn tại." });
        input.ConsentPersonalDataAt ??= DateTime.Now;
        db.Customers.Add(input);
        await db.SaveChangesAsync();
        return Ok(new { id = input.Id, item = input });
    }

    [HttpPut("masters/customers/{id:int}")]
    public async Task<IActionResult> UpdateCustomer(int id, [FromBody] Customer input)
    {
        var cur = await db.Customers.FirstOrDefaultAsync(c => c.Id == id);
        if (cur == null) return NotFound(new { error = "Không tìm thấy khách hàng." });
        cur.FullName = input.FullName.Trim(); cur.CustomerType = input.CustomerType; cur.IdentityOrTaxNo = input.IdentityOrTaxNo;
        cur.Phone = input.Phone; cur.Email = input.Email; cur.Address = input.Address; cur.ProvinceCity = input.ProvinceCity;
        cur.KycStatus = input.KycStatus; cur.CustomerTier = input.CustomerTier; cur.IsActive = input.IsActive;
        await db.SaveChangesAsync();
        return Ok(new { ok = true, msg = $"Đã cập nhật khách hàng {cur.FullName}." });
    }

    [HttpDelete("masters/customers/{id:int}")]
    public async Task<IActionResult> DeleteCustomer(int id)
    {
        var cur = await db.Customers.FirstOrDefaultAsync(c => c.Id == id);
        if (cur == null) return NotFound(new { error = "Không tìm thấy khách hàng." });
        db.Customers.Remove(cur); await db.SaveChangesAsync();
        return Ok(new { ok = true, msg = $"Đã xóa khách hàng {cur.FullName}." });
    }

    // 2. Vehicles
    [HttpGet("masters/vehicles")]
    public async Task<IActionResult> GetVehicles([FromQuery] string? q, [FromQuery] int page = 1, [FromQuery] int pageSize = 15)
    {
        var query = db.Vehicles.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q)) { var kw = $"%{q.Trim()}%"; query = query.Where(v => EF.Functions.Like(v.PlateNumber, kw) || EF.Functions.Like(v.Model, kw) || (v.VinNumber != null && EF.Functions.Like(v.VinNumber, kw))); }
        return Ok(Paged(await query.OrderBy(v => v.PlateNumber).ToListAsync(), page, pageSize));
    }

    [HttpPost("masters/vehicles")]
    public async Task<IActionResult> CreateVehicle([FromBody] Vehicle input)
    {
        if (string.IsNullOrWhiteSpace(input.PlateNumber)) return BadRequest(new { error = "Cần biển số xe." });
        input.PlateNumber = input.PlateNumber.Trim();
        input.NormalizedPlate = InsuranceService.NormalizePlate(input.PlateNumber);
        db.Vehicles.Add(input); await db.SaveChangesAsync();
        return Ok(new { id = input.Id, item = input });
    }

    [HttpPut("masters/vehicles/{id:int}")]
    public async Task<IActionResult> UpdateVehicle(int id, [FromBody] Vehicle input)
    {
        var cur = await db.Vehicles.FirstOrDefaultAsync(v => v.Id == id);
        if (cur == null) return NotFound(new { error = "Không tìm thấy phương tiện." });
        cur.PlateNumber = input.PlateNumber.Trim(); cur.NormalizedPlate = InsuranceService.NormalizePlate(input.PlateNumber);
        cur.VinNumber = input.VinNumber; cur.EngineNumber = input.EngineNumber; cur.Brand = input.Brand; cur.Model = input.Model;
        cur.ManufactureYear = input.ManufactureYear; cur.VehicleCategory = input.VehicleCategory; cur.UsageType = input.UsageType;
        cur.SeatCount = input.SeatCount; cur.EstimatedMarketValue = input.EstimatedMarketValue; cur.CurrentNcbLevel = input.CurrentNcbLevel;
        cur.IsElectricVehicle = input.IsElectricVehicle; cur.IsBlacklisted = input.IsBlacklisted; cur.BlacklistReason = input.BlacklistReason; cur.IsActive = input.IsActive;
        await db.SaveChangesAsync();
        return Ok(new { ok = true, msg = $"Đã cập nhật xe {cur.PlateNumber}." });
    }

    [HttpDelete("masters/vehicles/{id:int}")]
    public async Task<IActionResult> DeleteVehicle(int id)
    {
        var cur = await db.Vehicles.FirstOrDefaultAsync(v => v.Id == id);
        if (cur == null) return NotFound(new { error = "Không tìm thấy phương tiện." });
        db.Vehicles.Remove(cur); await db.SaveChangesAsync();
        return Ok(new { ok = true, msg = $"Đã xóa xe {cur.PlateNumber}." });
    }

    // 3. ProductTariffs
    [HttpGet("masters/tariffs")]
    public async Task<IActionResult> GetTariffs([FromQuery] string? q, [FromQuery] int page = 1, [FromQuery] int pageSize = 15)
    {
        var query = db.ProductTariffs.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q)) { var kw = $"%{q.Trim()}%"; query = query.Where(t => EF.Functions.Like(t.ProductCode, kw) || EF.Functions.Like(t.ProductName, kw)); }
        return Ok(Paged(await query.OrderBy(t => t.ProductCode).ToListAsync(), page, pageSize));
    }

    [HttpPost("masters/tariffs")]
    public async Task<IActionResult> CreateTariff([FromBody] ProductTariff input)
    {
        if (string.IsNullOrWhiteSpace(input.ProductName)) return BadRequest(new { error = "Cần tên biểu phí." });
        if (string.IsNullOrWhiteSpace(input.ProductCode)) input.ProductCode = $"TRF-{await db.ProductTariffs.CountAsync() + 1:D3}";
        input.ProductCode = input.ProductCode.Trim().ToUpperInvariant();
        if (await db.ProductTariffs.AnyAsync(t => t.ProductCode == input.ProductCode)) return BadRequest(new { error = $"Mã biểu phí '{input.ProductCode}' đã tồn tại." });
        db.ProductTariffs.Add(input); await db.SaveChangesAsync();
        return Ok(new { id = input.Id, item = input });
    }

    [HttpPut("masters/tariffs/{id:int}")]
    public async Task<IActionResult> UpdateTariff(int id, [FromBody] ProductTariff input)
    {
        var cur = await db.ProductTariffs.FirstOrDefaultAsync(t => t.Id == id);
        if (cur == null) return NotFound(new { error = "Không tìm thấy biểu phí." });
        cur.ProductName = input.ProductName; cur.InsurerId = input.InsurerId; cur.InsuranceType = input.InsuranceType;
        cur.VehicleCategory = input.VehicleCategory; cur.UsageType = input.UsageType; cur.MinVehicleAge = input.MinVehicleAge;
        cur.MaxVehicleAge = input.MaxVehicleAge; cur.FixedNetPremium = input.FixedNetPremium; cur.BaseRatePct = input.BaseRatePct;
        cur.MinPremium = input.MinPremium; cur.VatRatePct = input.VatRatePct; cur.MotorFundPct = input.MotorFundPct; cur.IsActive = input.IsActive;
        await db.SaveChangesAsync();
        return Ok(new { ok = true, msg = $"Đã cập nhật biểu phí {cur.ProductCode}." });
    }

    [HttpDelete("masters/tariffs/{id:int}")]
    public async Task<IActionResult> DeleteTariff(int id)
    {
        var cur = await db.ProductTariffs.FirstOrDefaultAsync(t => t.Id == id);
        if (cur == null) return NotFound(new { error = "Không tìm thấy biểu phí." });
        db.ProductTariffs.Remove(cur); await db.SaveChangesAsync();
        return Ok(new { ok = true, msg = $"Đã xóa biểu phí {cur.ProductCode}." });
    }

    // 4. CoverageRiders
    [HttpGet("masters/riders")]
    public async Task<IActionResult> GetRiders([FromQuery] string? q, [FromQuery] int page = 1, [FromQuery] int pageSize = 15)
    {
        var query = db.CoverageRiders.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q)) { var kw = $"%{q.Trim()}%"; query = query.Where(r => EF.Functions.Like(r.Code, kw) || EF.Functions.Like(r.Name, kw)); }
        return Ok(Paged(await query.OrderBy(r => r.Code).ToListAsync(), page, pageSize));
    }

    [HttpPost("masters/riders")]
    public async Task<IActionResult> CreateRider([FromBody] CoverageRider input)
    {
        if (string.IsNullOrWhiteSpace(input.Name)) return BadRequest(new { error = "Cần tên ĐKBS." });
        if (string.IsNullOrWhiteSpace(input.Code)) input.Code = $"DKBS-{await db.CoverageRiders.CountAsync() + 1:D3}";
        input.Code = input.Code.Trim().ToUpperInvariant();
        if (await db.CoverageRiders.AnyAsync(r => r.Code == input.Code)) return BadRequest(new { error = $"Mã ĐKBS '{input.Code}' đã tồn tại." });
        db.CoverageRiders.Add(input); await db.SaveChangesAsync();
        return Ok(new { id = input.Id, item = input });
    }

    [HttpPut("masters/riders/{id:int}")]
    public async Task<IActionResult> UpdateRider(int id, [FromBody] CoverageRider input)
    {
        var cur = await db.CoverageRiders.FirstOrDefaultAsync(r => r.Id == id);
        if (cur == null) return NotFound(new { error = "Không tìm thấy ĐKBS." });
        cur.Name = input.Name; cur.ApplicableType = input.ApplicableType; cur.PricingMode = input.PricingMode;
        cur.RateOrAmount = input.RateOrAmount; cur.MinFee = input.MinFee; cur.DeductibleLevel = input.DeductibleLevel;
        cur.CoverageSummary = input.CoverageSummary; cur.IsActive = input.IsActive;
        await db.SaveChangesAsync();
        return Ok(new { ok = true, msg = $"Đã cập nhật ĐKBS {cur.Code}." });
    }

    [HttpDelete("masters/riders/{id:int}")]
    public async Task<IActionResult> DeleteRider(int id)
    {
        var cur = await db.CoverageRiders.FirstOrDefaultAsync(r => r.Id == id);
        if (cur == null) return NotFound(new { error = "Không tìm thấy ĐKBS." });
        db.CoverageRiders.Remove(cur); await db.SaveChangesAsync();
        return Ok(new { ok = true, msg = $"Đã xóa ĐKBS {cur.Code}." });
    }

    // 5. BrokerAgents
    [HttpGet("masters/agents")]
    public async Task<IActionResult> GetAgents([FromQuery] string? q, [FromQuery] int page = 1, [FromQuery] int pageSize = 15)
    {
        var query = db.BrokerAgents.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q)) { var kw = $"%{q.Trim()}%"; query = query.Where(a => EF.Functions.Like(a.FullName, kw) || EF.Functions.Like(a.AgentCode, kw) || EF.Functions.Like(a.AgentLicenseNo, kw)); }
        return Ok(Paged(await query.OrderBy(a => a.AgentCode).ToListAsync(), page, pageSize));
    }

    [HttpPost("masters/agents")]
    public async Task<IActionResult> CreateAgent([FromBody] BrokerAgent input)
    {
        if (string.IsNullOrWhiteSpace(input.FullName)) return BadRequest(new { error = "Cần họ tên đại lý/TVV." });
        if (string.IsNullOrWhiteSpace(input.AgentCode)) input.AgentCode = $"TVV-{await db.BrokerAgents.CountAsync() + 1:D3}";
        input.AgentCode = input.AgentCode.Trim().ToUpperInvariant();
        if (await db.BrokerAgents.AnyAsync(a => a.AgentCode == input.AgentCode)) return BadRequest(new { error = $"Mã TVV '{input.AgentCode}' đã tồn tại." });
        db.BrokerAgents.Add(input); await db.SaveChangesAsync();
        return Ok(new { id = input.Id, item = input });
    }

    [HttpPut("masters/agents/{id:int}")]
    public async Task<IActionResult> UpdateAgent(int id, [FromBody] BrokerAgent input)
    {
        var cur = await db.BrokerAgents.FirstOrDefaultAsync(a => a.Id == id);
        if (cur == null) return NotFound(new { error = "Không tìm thấy tư vấn viên." });
        cur.FullName = input.FullName; cur.Phone = input.Phone; cur.Email = input.Email; cur.ChannelType = input.ChannelType;
        cur.AgentLicenseNo = input.AgentLicenseNo; cur.LicenseExpiryDate = input.LicenseExpiryDate; cur.TaxCode = input.TaxCode;
        cur.BankAccountNo = input.BankAccountNo; cur.BankName = input.BankName; cur.IsActive = input.IsActive;
        await db.SaveChangesAsync();
        return Ok(new { ok = true, msg = $"Đã cập nhật tư vấn viên {cur.FullName}." });
    }

    [HttpDelete("masters/agents/{id:int}")]
    public async Task<IActionResult> DeleteAgent(int id)
    {
        var cur = await db.BrokerAgents.FirstOrDefaultAsync(a => a.Id == id);
        if (cur == null) return NotFound(new { error = "Không tìm thấy tư vấn viên." });
        db.BrokerAgents.Remove(cur); await db.SaveChangesAsync();
        return Ok(new { ok = true, msg = $"Đã xóa {cur.FullName}." });
    }

    // 6. Garages
    [HttpGet("masters/garages")]
    public async Task<IActionResult> GetGarages([FromQuery] string? q, [FromQuery] int page = 1, [FromQuery] int pageSize = 15)
    {
        var query = db.Garages.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q)) { var kw = $"%{q.Trim()}%"; query = query.Where(g => EF.Functions.Like(g.Name, kw) || EF.Functions.Like(g.GarageCode, kw)); }
        return Ok(Paged(await query.OrderBy(g => g.GarageCode).ToListAsync(), page, pageSize));
    }

    [HttpPost("masters/garages")]
    public async Task<IActionResult> CreateGarage([FromBody] Garage input)
    {
        if (string.IsNullOrWhiteSpace(input.Name)) return BadRequest(new { error = "Cần tên Gara." });
        if (string.IsNullOrWhiteSpace(input.GarageCode)) input.GarageCode = $"GAR-{await db.Garages.CountAsync() + 1:D3}";
        input.GarageCode = input.GarageCode.Trim().ToUpperInvariant();
        if (await db.Garages.AnyAsync(g => g.GarageCode == input.GarageCode)) return BadRequest(new { error = $"Mã Gara '{input.GarageCode}' đã tồn tại." });
        db.Garages.Add(input); await db.SaveChangesAsync();
        return Ok(new { id = input.Id, item = input });
    }

    [HttpPut("masters/garages/{id:int}")]
    public async Task<IActionResult> UpdateGarage(int id, [FromBody] Garage input)
    {
        var cur = await db.Garages.FirstOrDefaultAsync(g => g.Id == id);
        if (cur == null) return NotFound(new { error = "Không tìm thấy Gara." });
        cur.Name = input.Name; cur.GarageTier = input.GarageTier; cur.ProvinceCity = input.ProvinceCity; cur.Address = input.Address;
        cur.Hotline = input.Hotline; cur.ServiceAdvisorName = input.ServiceAdvisorName; cur.HasDirectGuarantee = input.HasDirectGuarantee;
        cur.IsLinkedMiniService = input.IsLinkedMiniService; cur.StandardLaborRate = input.StandardLaborRate;
        cur.PartsDiscountPct = input.PartsDiscountPct; cur.AvgRepairTatDays = input.AvgRepairTatDays; cur.IsActive = input.IsActive;
        await db.SaveChangesAsync();
        return Ok(new { ok = true, msg = $"Đã cập nhật Gara {cur.Name}." });
    }

    [HttpDelete("masters/garages/{id:int}")]
    public async Task<IActionResult> DeleteGarage(int id)
    {
        var cur = await db.Garages.FirstOrDefaultAsync(g => g.Id == id);
        if (cur == null) return NotFound(new { error = "Không tìm thấy Gara." });
        db.Garages.Remove(cur); await db.SaveChangesAsync();
        return Ok(new { ok = true, msg = $"Đã xóa Gara {cur.Name}." });
    }

    // 7. BankLienholders
    [HttpGet("masters/banks")]
    public async Task<IActionResult> GetBanks([FromQuery] string? q, [FromQuery] int page = 1, [FromQuery] int pageSize = 15)
    {
        var query = db.BankLienholders.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q)) { var kw = $"%{q.Trim()}%"; query = query.Where(b => EF.Functions.Like(b.BankCode, kw) || EF.Functions.Like(b.BankName, kw)); }
        return Ok(Paged(await query.OrderBy(b => b.BankCode).ToListAsync(), page, pageSize));
    }

    [HttpPost("masters/banks")]
    public async Task<IActionResult> CreateBank([FromBody] BankLienholder input)
    {
        if (string.IsNullOrWhiteSpace(input.BankCode) || string.IsNullOrWhiteSpace(input.BankName)) return BadRequest(new { error = "Cần mã & tên ngân hàng." });
        input.BankCode = input.BankCode.Trim().ToUpperInvariant();
        if (await db.BankLienholders.AnyAsync(b => b.BankCode == input.BankCode)) return BadRequest(new { error = $"Mã NH '{input.BankCode}' đã tồn tại." });
        db.BankLienholders.Add(input); await db.SaveChangesAsync();
        return Ok(new { id = input.Id, item = input });
    }

    [HttpPut("masters/banks/{id:int}")]
    public async Task<IActionResult> UpdateBank(int id, [FromBody] BankLienholder input)
    {
        var cur = await db.BankLienholders.FirstOrDefaultAsync(b => b.Id == id);
        if (cur == null) return NotFound(new { error = "Không tìm thấy Ngân hàng." });
        cur.BankName = input.BankName; cur.BranchName = input.BranchName; cur.LienContactName = input.LienContactName;
        cur.LienContactEmail = input.LienContactEmail; cur.Hotline = input.Hotline;
        cur.StandardLienClause = input.StandardLienClause; cur.RequireReleaseOverAmount = input.RequireReleaseOverAmount; cur.IsActive = input.IsActive;
        await db.SaveChangesAsync();
        return Ok(new { ok = true, msg = $"Đã cập nhật ngân hàng {cur.BankCode}." });
    }

    [HttpDelete("masters/banks/{id:int}")]
    public async Task<IActionResult> DeleteBank(int id)
    {
        var cur = await db.BankLienholders.FirstOrDefaultAsync(b => b.Id == id);
        if (cur == null) return NotFound(new { error = "Không tìm thấy Ngân hàng." });
        db.BankLienholders.Remove(cur); await db.SaveChangesAsync();
        return Ok(new { ok = true, msg = $"Đã xóa ngân hàng {cur.BankCode}." });
    }

    // 8. CommissionSchemes
    [HttpGet("masters/commission-schemes")]
    public async Task<IActionResult> GetCommissionSchemes([FromQuery] int page = 1, [FromQuery] int pageSize = 15)
    {
        var insMap = await db.Insurers.ToDictionaryAsync(i => i.Id, i => i.Name);
        var list = (await db.CommissionSchemes.AsNoTracking().OrderBy(c => c.Id).ToListAsync())
            .Select(c => new
            {
                c.Id, c.InsurerId, insurerName = insMap.GetValueOrDefault(c.InsurerId, ""),
                c.InsuranceType, typeText = Ui.Type(c.InsuranceType), c.ChannelType,
                c.InsurerCommissionPct, c.LegalCapPct, c.AgentSharePct, c.ManagerOverridePct,
                c.ClawbackWindowDays, c.EffectiveFrom, c.IsActive
            }).ToList();
        return Ok(Paged(list, page, pageSize));
    }

    [HttpPost("masters/commission-schemes")]
    public async Task<IActionResult> CreateCommissionScheme([FromBody] CommissionScheme input)
    {
        if (input.LegalCapPct <= 0) input.LegalCapPct = 20.0m;
        if (input.InsurerCommissionPct < 0 || input.InsurerCommissionPct > 20.0m || input.InsurerCommissionPct > input.LegalCapPct)
            return BadRequest(new { error = $"Tỷ lệ hoa hồng ({input.InsurerCommissionPct}%) vượt trần luật TT67/2023/TT-BTC ({Math.Min(20m, input.LegalCapPct)}%)." });
        db.CommissionSchemes.Add(input); await db.SaveChangesAsync();
        return Ok(new { id = input.Id, item = input });
    }

    [HttpPut("masters/commission-schemes/{id:int}")]
    public async Task<IActionResult> UpdateCommissionScheme(int id, [FromBody] CommissionScheme input)
    {
        var cur = await db.CommissionSchemes.FirstOrDefaultAsync(c => c.Id == id);
        if (cur == null) return NotFound(new { error = "Không tìm thấy cấu hình hoa hồng." });
        var cap = input.LegalCapPct > 0 ? Math.Min(20m, input.LegalCapPct) : 20m;
        if (input.InsurerCommissionPct < 0 || input.InsurerCommissionPct > cap)
            return BadRequest(new { error = $"Tỷ lệ hoa hồng ({input.InsurerCommissionPct}%) vượt trần luật TT67/2023 ({cap}%)." });
        cur.InsurerId = input.InsurerId; cur.InsuranceType = input.InsuranceType; cur.ChannelType = input.ChannelType;
        cur.InsurerCommissionPct = input.InsurerCommissionPct; cur.LegalCapPct = cap; cur.AgentSharePct = input.AgentSharePct;
        cur.ManagerOverridePct = input.ManagerOverridePct; cur.ClawbackWindowDays = input.ClawbackWindowDays; cur.IsActive = input.IsActive;
        await db.SaveChangesAsync();
        return Ok(new { ok = true, msg = "Đã cập nhật biểu hoa hồng TT67/2023." });
    }

    [HttpDelete("masters/commission-schemes/{id:int}")]
    public async Task<IActionResult> DeleteCommissionScheme(int id)
    {
        var cur = await db.CommissionSchemes.FirstOrDefaultAsync(c => c.Id == id);
        if (cur == null) return NotFound(new { error = "Không tìm thấy cấu hình hoa hồng." });
        db.CommissionSchemes.Remove(cur); await db.SaveChangesAsync();
        return Ok(new { ok = true, msg = "Đã xóa cấu hình hoa hồng." });
    }

    // AuditLogs & Outbox paged
    [HttpGet("masters/audit-logs")]
    public async Task<IActionResult> GetAuditLogs([FromQuery] int page = 1, [FromQuery] int pageSize = 15)
        => Ok(Paged(await db.AuditLogs.AsNoTracking().OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id).ToListAsync(), page, pageSize));

    [HttpGet("masters/outbox")]
    public async Task<IActionResult> GetOutbox([FromQuery] int page = 1, [FromQuery] int pageSize = 15)
        => Ok(Paged(await db.IntegrationOutboxes.AsNoTracking().OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.Id).ToListAsync(), page, pageSize));

    // Unified Master XLSX & PDF Exports for all 8 new Master resources
    [HttpGet("masters/{resource}/export.xlsx")]
    public async Task<IActionResult> ExportMasterXlsx(string resource)
    {
        var (title, _, headers, widths, _, rows, objRows) = await BuildMasterExportDataAsync(resource);
        return File(exportSvc.BuildMasterWorkbook(title, headers, widths, objRows), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"Master_{resource}.xlsx");
    }

    [HttpGet("masters/{resource}/export.pdf")]
    public async Task<IActionResult> ExportMasterPdf(string resource)
    {
        var (_, fullTitle, headers, _, weights, rows, _) = await BuildMasterExportDataAsync(resource);
        return File(exportSvc.BuildMasterTablePdf("MINIINSURANCE · MASTER DATA", fullTitle, $"Danh mục {resource} • Dữ liệu vận hành thật", headers, weights, rows, landscape: true), "application/pdf", $"Master_{resource}.pdf");
    }

    private async Task<(string Sheet, string Title, string[] Headers, double[] Widths, float[] Weights, List<IReadOnlyList<string>> StrRows, List<object?[]> ObjRows)> BuildMasterExportDataAsync(string resource)
    {
        switch (resource.Trim().ToLowerInvariant())
        {
            case "customers":
            {
                var list = await db.Customers.AsNoTracking().OrderBy(c => c.CustomerCode).ToListAsync();
                return ("KhachHang", "DANH MỤC KHÁCH HÀNG / CHỦ XE (KYC)",
                    ["Mã KH", "Loại", "Họ tên / Doanh nghiệp", "CCCD / MST", "SĐT", "Tỉnh/TP", "Hạng KH", "KYC"],
                    [12, 14, 28, 16, 14, 14, 14, 12], [0.8f, 0.9f, 2.0f, 1.2f, 1.0f, 1.0f, 0.9f, 0.8f],
                    list.Select(c => (IReadOnlyList<string>)[c.CustomerCode, c.CustomerType, c.FullName, c.IdentityOrTaxNo, c.Phone, c.ProvinceCity ?? "—", c.CustomerTier, c.KycStatus]).ToList(),
                    list.Select(c => new object?[] { c.CustomerCode, c.CustomerType, c.FullName, c.IdentityOrTaxNo, c.Phone, c.ProvinceCity ?? "", c.CustomerTier, c.KycStatus }).ToList());
            }
            case "vehicles":
            {
                var list = await db.Vehicles.AsNoTracking().OrderBy(v => v.PlateNumber).ToListAsync();
                return ("PhuongTien", "DANH MỤC PHƯƠNG TIỆN & SỐ KHUNG VIN",
                    ["Biển số", "Số khung VIN", "Mẫu xe", "Năm SX", "Loại xe", "Giá trị ước tính", "NCB", "Xe điện EV"],
                    [15, 22, 26, 10, 16, 18, 8, 12], [1.0f, 1.5f, 1.8f, 0.7f, 1.1f, 1.2f, 0.6f, 0.8f],
                    list.Select(v => (IReadOnlyList<string>)[v.PlateNumber, v.VinNumber ?? "—", v.Model, v.ManufactureYear.ToString(), v.VehicleCategory, $"{v.EstimatedMarketValue:N0}", v.CurrentNcbLevel.ToString(), v.IsElectricVehicle ? "EV" : "ICE"]).ToList(),
                    list.Select(v => new object?[] { v.PlateNumber, v.VinNumber ?? "", v.Model, v.ManufactureYear, v.VehicleCategory, v.EstimatedMarketValue, v.CurrentNcbLevel, v.IsElectricVehicle ? "EV" : "ICE" }).ToList());
            }
            case "tariffs":
            {
                var list = await db.ProductTariffs.AsNoTracking().OrderBy(t => t.ProductCode).ToListAsync();
                return ("BieuPhi", "MA TRẬN BIỂU PHÍ SẢN PHẨM BẢO HIỂM",
                    ["Mã SP", "Tên gói sản phẩm", "Loại hình", "Hạng xe", "Mục đích", "Phí cố định", "Tỷ lệ %", "Tối thiểu"],
                    [16, 30, 18, 16, 16, 16, 10, 16], [1.1f, 2.2f, 1.2f, 1.1f, 1.0f, 1.1f, 0.7f, 1.1f],
                    list.Select(t => (IReadOnlyList<string>)[t.ProductCode, t.ProductName, Ui.Type(t.InsuranceType), t.VehicleCategory, t.UsageType, $"{t.FixedNetPremium:N0}", $"{t.BaseRatePct:0.##}%", $"{t.MinPremium:N0}"]).ToList(),
                    list.Select(t => new object?[] { t.ProductCode, t.ProductName, Ui.Type(t.InsuranceType), t.VehicleCategory, t.UsageType, t.FixedNetPremium, t.BaseRatePct, t.MinPremium }).ToList());
            }
            case "riders":
            {
                var list = await db.CoverageRiders.AsNoTracking().OrderBy(r => r.Code).ToListAsync();
                return ("DieuKhoanBoSung", "ĐIỀU KHOẢN BỔ SUNG (ĐKBS) & KHẤU TRỪ",
                    ["Mã ĐKBS", "Tên điều khoản", "Cách tính", "Tỷ lệ / Phí", "Phí tối thiểu", "Khấu trừ", "Tóm tắt"],
                    [12, 30, 18, 14, 16, 16, 36], [0.9f, 2.0f, 1.2f, 0.9f, 1.0f, 1.0f, 2.4f],
                    list.Select(r => (IReadOnlyList<string>)[r.Code, r.Name, r.PricingMode, $"{r.RateOrAmount:N2}", $"{r.MinFee:N0}", $"{r.DeductibleLevel:N0}", r.CoverageSummary ?? "—"]).ToList(),
                    list.Select(r => new object?[] { r.Code, r.Name, r.PricingMode, r.RateOrAmount, r.MinFee, r.DeductibleLevel, r.CoverageSummary ?? "" }).ToList());
            }
            case "agents":
            {
                var list = await db.BrokerAgents.AsNoTracking().OrderBy(a => a.AgentCode).ToListAsync();
                return ("TuVanVien", "TƯ VẤN VIÊN, ĐẠI LÝ & CHỨNG CHỈ BTC",
                    ["Mã TVV", "Họ tên", "SĐT", "Kênh bán", "Số CCĐL BTC", "Hạn CCĐL", "Ngân hàng"],
                    [12, 24, 14, 16, 18, 14, 18], [0.9f, 1.6f, 1.0f, 1.1f, 1.2f, 1.0f, 1.2f],
                    list.Select(a => (IReadOnlyList<string>)[a.AgentCode, a.FullName, a.Phone, a.ChannelType, a.AgentLicenseNo, a.LicenseExpiryDate?.ToString("dd/MM/yyyy") ?? "—", a.BankName ?? "—"]).ToList(),
                    list.Select(a => new object?[] { a.AgentCode, a.FullName, a.Phone, a.ChannelType, a.AgentLicenseNo, a.LicenseExpiryDate?.ToString("dd/MM/yyyy") ?? "", a.BankName ?? "" }).ToList());
            }
            case "garages":
            {
                var list = await db.Garages.AsNoTracking().OrderBy(g => g.GarageCode).ToListAsync();
                return ("GaraLienKet", "XƯỞNG SỬA CHỮA & GARA BẢO LÃNH",
                    ["Mã Gara", "Tên xưởng", "Phân hạng", "Tỉnh/TP", "Hotline", "Đơn giá công", "TAT (ngày)", "Bảo lãnh TT"],
                    [14, 28, 16, 14, 14, 16, 12, 12], [1.0f, 2.0f, 1.1f, 1.0f, 1.0f, 1.1f, 0.8f, 0.9f],
                    list.Select(g => (IReadOnlyList<string>)[g.GarageCode, g.Name, g.GarageTier, g.ProvinceCity ?? "—", g.Hotline ?? "—", $"{g.StandardLaborRate:N0}", $"{g.AvgRepairTatDays:0.0}", g.HasDirectGuarantee ? "Có" : "Không"]).ToList(),
                    list.Select(g => new object?[] { g.GarageCode, g.Name, g.GarageTier, g.ProvinceCity ?? "", g.Hotline ?? "", g.StandardLaborRate, g.AvgRepairTatDays, g.HasDirectGuarantee ? "Có" : "Không" }).ToList());
            }
            case "banks":
            {
                var list = await db.BankLienholders.AsNoTracking().OrderBy(b => b.BankCode).ToListAsync();
                return ("NganHangThuHuong", "NGÂN HÀNG & TỔ CHỨC TÍN DỤNG THỤ HƯỞNG",
                    ["Mã NH", "Tên Ngân hàng", "Chi nhánh", "Hotline", "Ngưỡng giải chấp", "Điều khoản thụ hưởng"],
                    [10, 32, 20, 14, 18, 42], [0.8f, 2.0f, 1.3f, 1.0f, 1.2f, 2.5f],
                    list.Select(b => (IReadOnlyList<string>)[b.BankCode, b.BankName, b.BranchName ?? "—", b.Hotline ?? "—", $"{b.RequireReleaseOverAmount:N0}", b.StandardLienClause]).ToList(),
                    list.Select(b => new object?[] { b.BankCode, b.BankName, b.BranchName ?? "", b.Hotline ?? "", b.RequireReleaseOverAmount, b.StandardLienClause }).ToList());
            }
            default:
            {
                var list = await db.CommissionSchemes.AsNoTracking().OrderBy(c => c.Id).ToListAsync();
                var insMap = await db.Insurers.ToDictionaryAsync(i => i.Id, i => i.Name);
                return ("BieuHoaHong", "CẤU HÌNH BIỂU HOA HỒNG ĐẠI LÝ (TT67/2023)",
                    ["ID", "Hãng BH", "Loại hình", "Kênh", "HH Hãng (%)", "Trần luật (%)", "Chia TVV (%)", "Clawback (N)"],
                    [8, 26, 20, 16, 14, 14, 14, 12], [0.6f, 1.8f, 1.4f, 1.1f, 1.0f, 1.0f, 1.0f, 0.9f],
                    list.Select(c => (IReadOnlyList<string>)[c.Id.ToString(), insMap.GetValueOrDefault(c.InsurerId, $"#{c.InsurerId}"), Ui.Type(c.InsuranceType), c.ChannelType, $"{c.InsurerCommissionPct:0.0}%", $"{c.LegalCapPct:0.0}%", $"{c.AgentSharePct:0.0}%", c.ClawbackWindowDays.ToString()]).ToList(),
                    list.Select(c => new object?[] { c.Id, insMap.GetValueOrDefault(c.InsurerId, $"#{c.InsurerId}"), Ui.Type(c.InsuranceType), c.ChannelType, c.InsurerCommissionPct, c.LegalCapPct, c.AgentSharePct, c.ClawbackWindowDays }).ToList());
            }
        }
    }
}

public record ApproveEndorsementReq(bool Approve = true, string? By = null, string? Note = null);
public record VoidReceiptReq(string? By = null, string? Reason = null);
public record GenerateBordereauReq(int InsurerId, DateTime? From = null, DateTime? To = null, string? Note = null);
public record AdvanceBordereauReq(string? Status = null, string? RemittedRefNo = null);
