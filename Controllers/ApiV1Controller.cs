using Microsoft.AspNetCore.Mvc;
using MiniInsurance.Data;
using MiniInsurance.Models;
using MiniInsurance.Services;

namespace MiniInsurance.Controllers;

[ApiController]
[Route("api/v1")]
[Produces("application/json")]
public class ApiV1Controller(IInsuranceService svc, IInsuranceExportService exportSvc, ICache cache, ITenantContext tenant) : ControllerBase
{
    [HttpGet("dashboard")]
    public async Task<IActionResult> Dashboard()
    {
        var key = $"ins:dash:{tenant.OrgId}";
        var hit = await cache.GetAsync<DashDto>(key);
        if (hit != null) { Response.Headers["X-Cache"] = "HIT"; return Ok(hit); }
        var d = await svc.DashboardAsync();
        var dto = new DashDto(d.Active, d.ExpiringSoon, d.OpenClaims, d.PremiumMonth, d.Policies,
            d.ByType.Select(x => new ByTypeDto(Ui.Type(x.Item1), x.Item2)).ToList());
        await cache.SetAsync(key, dto, TimeSpan.FromSeconds(30));
        Response.Headers["X-Cache"] = "MISS";
        return Ok(dto);
    }

    [HttpGet("calculate-premium")]
    public IActionResult CalculatePremium([FromQuery] int type, [FromQuery] decimal sumInsured, [FromQuery] int vehicleYear = 2026, [FromQuery] int termMonths = 12)
        => Ok(svc.CalculatePremium((InsuranceType)type, sumInsured, vehicleYear, termMonths));

    [HttpGet("insurers")]
    public async Task<IActionResult> Insurers()
        => Ok((await svc.InsurersAsync()).Select(i => new { i.Id, i.Code, i.Name, i.Hotline }));

    [HttpPost("insurers")]
    public async Task<IActionResult> CreateInsurer([FromBody] InsurerReq r)
    {
        if (string.IsNullOrWhiteSpace(r.Name)) return BadRequest(new { error = "Cần tên công ty BH." });
        var id = await svc.CreateInsurerAsync(new Insurer { Name = r.Name.Trim(), Code = r.Code ?? "", Hotline = r.Hotline });
        return Ok(new { id });
    }

    [HttpGet("policies")]
    public async Task<IActionResult> Policies([FromQuery] PolicyStatus? status, [FromQuery] string? q)
        => Ok((await svc.PoliciesAsync(status, q)).Select(ToListDto));

    [HttpGet("policies/{id:int}")]
    public async Task<IActionResult> Policy(int id)
    {
        var p = await svc.GetPolicyAsync(id);
        return p == null ? NotFound(new { error = "Không tìm thấy hợp đồng." }) : Ok(ToDetailDto(p));
    }

    [HttpPost("policies")]
    public async Task<IActionResult> CreatePolicy([FromBody] PolicyReq r)
    {
        if (string.IsNullOrWhiteSpace(r.CustomerName) || string.IsNullOrWhiteSpace(r.VehiclePlate))
            return BadRequest(new { error = "Cần tên khách và biển số xe." });
        if (r.InsurerId <= 0) return BadRequest(new { error = "Cần chọn công ty BH." });
        var id = await svc.CreatePolicyAsync(new Policy
        {
            CustomerName = r.CustomerName.Trim(), CustomerPhone = r.CustomerPhone, VehiclePlate = r.VehiclePlate.Trim(),
            VehicleModel = r.VehicleModel, VehicleYear = r.VehicleYear > 1990 ? r.VehicleYear : DateTime.Today.Year,
            InsurerId = r.InsurerId, Type = (InsuranceType)r.Type, SumInsured = r.SumInsured, Premium = r.Premium,
            StartDate = r.StartDate == default ? DateTime.Today : r.StartDate,
            EndDate = r.EndDate == default ? DateTime.Today.AddYears(1) : r.EndDate, Note = r.Note
        });
        await cache.RemoveByPrefixAsync("ins:dash:");
        return Ok(new { id });
    }

    [HttpPost("policies/{id:int}/underwrite")]
    public async Task<IActionResult> Underwrite(int id, [FromBody] UnderwriteReq r)
    {
        var (ok, msg) = await svc.UnderwriteAsync(id, r.Approve, r.By, r.Note);
        await cache.RemoveByPrefixAsync("ins:dash:");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg });
    }

    [HttpPost("policies/{id:int}/receipt")]
    public async Task<IActionResult> Receipt(int id, [FromBody] ReceiptReq r)
    {
        var (ok, msg) = await svc.AddReceiptAsync(id, r.Amount, string.IsNullOrWhiteSpace(r.Method) ? "Tiền mặt" : r.Method!);
        await cache.RemoveByPrefixAsync("ins:dash:");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg });
    }

    [HttpPost("policies/{id:int}/cancel")]
    public async Task<IActionResult> Cancel(int id)
    {
        await svc.CancelPolicyAsync(id);
        await cache.RemoveByPrefixAsync("ins:dash:");
        return Ok(new { ok = true });
    }

    [HttpGet("claims")]
    public async Task<IActionResult> Claims([FromQuery] ClaimStatus? status, [FromQuery] string? q)
    {
        var rows = await svc.ClaimsAsync(status, q);
        return Ok(rows.Select(c => new
        {
            c.Id, c.Code, c.PolicyId, policyCode = c.Policy?.Code, customerName = c.Policy?.CustomerName,
            vehiclePlate = c.Policy?.VehiclePlate, insurer = c.Policy?.Insurer?.Name,
            c.IncidentDate, c.Description, c.ClaimAmount, c.AssessedAmount, c.AssessmentNote, c.AssessedBy, c.AssessedAt,
            c.PaidAt, c.PayoutRefNo,
            status = (int)c.Status, statusText = Ui.Claim(c.Status).text, statusCss = Ui.Claim(c.Status).css, c.CreatedAt
        }));
    }

    [HttpPost("policies/{id:int}/claims")]
    public async Task<IActionResult> FileClaim(int id, [FromBody] ClaimReq r)
    {
        try
        {
            var cid = await svc.FileClaimAsync(id, r.IncidentDate == default ? DateTime.Today : r.IncidentDate, r.Description ?? "", r.ClaimAmount);
            await cache.RemoveByPrefixAsync("ins:dash:");
            return Ok(new { id = cid });
        }
        catch (KeyNotFoundException) { return NotFound(new { error = "Không tìm thấy hợp đồng." }); }
        catch (InvalidOperationException e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpPost("claims/{id:int}/assess")]
    public async Task<IActionResult> AssessClaim(int id, [FromBody] AssessClaimReq r)
    {
        var (ok, msg) = await svc.AssessClaimAsync(id, r.Approve, r.AssessedAmount, r.Note, r.By);
        await cache.RemoveByPrefixAsync("ins:dash:");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg });
    }

    [HttpPost("claims/{id:int}/payout")]
    public async Task<IActionResult> PayoutClaim(int id, [FromBody] PayoutClaimReq? r)
    {
        var (ok, msg) = await svc.PayoutClaimAsync(id, r?.RefNo);
        await cache.RemoveByPrefixAsync("ins:dash:");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg });
    }

    [HttpPost("claims/{id:int}/status")]
    public async Task<IActionResult> ClaimStatus(int id, [FromBody] ClaimStatusReq r)
    {
        var (ok, msg) = await svc.SetClaimStatusAsync(id, (ClaimStatus)r.Status);
        await cache.RemoveByPrefixAsync("ins:dash:");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg });
    }

    [HttpGet("export/insurance.xlsx")]
    public async Task<IActionResult> ExportInsuranceWorkbook()
    {
        var policies = await svc.PoliciesAsync(null, null);
        var claims = await svc.ClaimsAsync(null, null);
        var insurers = await svc.InsurersAsync();
        var bytes = exportSvc.BuildInsuranceWorkbook(policies, claims, insurers);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"MiniInsurance_{DateTime.Now:yyyyMMdd}.xlsx");
    }

    [HttpGet("export/insurance.pdf")]
    public async Task<IActionResult> ExportInsurancePdf()
    {
        var policies = await svc.PoliciesAsync(null, null);
        var claims = await svc.ClaimsAsync(null, null);
        var insurers = await svc.InsurersAsync();
        var bytes = exportSvc.BuildInsuranceSummaryPdf(policies, claims, insurers);
        return File(bytes, "application/pdf", $"MiniInsurance_BaoCao_{DateTime.Now:yyyyMMdd}.pdf");
    }

    [HttpGet("export/policies/{id:int}/certificate.pdf")]
    public async Task<IActionResult> ExportPolicyCertificate(int id)
    {
        var policy = await svc.GetPolicyAsync(id);
        if (policy == null) return NotFound(new { error = "Không tìm thấy hợp đồng." });
        var bytes = exportSvc.BuildPolicyCertificatePdf(policy);
        return File(bytes, "application/pdf", $"GiayChungNhan_{policy.Code}.pdf");
    }

    [HttpGet("export/claims/{id:int}/assessment.pdf")]
    public async Task<IActionResult> ExportClaimAssessment(int id)
    {
        var claim = await svc.GetClaimAsync(id);
        if (claim == null) return NotFound(new { error = "Không tìm thấy hồ sơ bồi thường." });
        var bytes = exportSvc.BuildClaimAssessmentPdf(claim);
        return File(bytes, "application/pdf", $"BienBanGiamDinh_{claim.Code}.pdf");
    }

    private static string UwText(UnderwritingStatus uw) => uw switch
    {
        UnderwritingStatus.Approved => "Đã duyệt TĐ",
        UnderwritingStatus.Rejected => "Từ chối TĐ",
        _ => "Chờ thẩm định"
    };

    private static object ToListDto(Policy p) => new
    {
        p.Id, p.Code, p.CustomerName, p.VehiclePlate, p.VehicleModel, p.VehicleYear, insurer = p.Insurer?.Name,
        type = Ui.Type(p.Type), p.SumInsured, p.Premium, paid = p.Paid, p.StartDate, p.EndDate,
        status = (int)p.Status, statusText = Ui.Status(p.Status).text, statusCss = Ui.Status(p.Status).css,
        underwritingStatus = (int)p.UnderwritingStatus, underwritingText = UwText(p.UnderwritingStatus),
        expiringSoon = p.IsExpiringSoon, daysToExpiry = p.DaysToExpiry
    };

    private static object ToDetailDto(Policy p) => new
    {
        p.Id, p.Code, p.CustomerName, p.CustomerPhone, p.VehiclePlate, p.VehicleModel, p.VehicleYear, insurerId = p.InsurerId, insurer = p.Insurer?.Name,
        type = (int)p.Type, typeText = Ui.Type(p.Type), p.SumInsured, p.Premium, paid = p.Paid,
        p.StartDate, p.EndDate, status = (int)p.Status, statusText = Ui.Status(p.Status).text, statusCss = Ui.Status(p.Status).css,
        underwritingStatus = (int)p.UnderwritingStatus, underwritingText = UwText(p.UnderwritingStatus),
        p.UnderwrittenBy, p.UnderwrittenAt, p.UnderwritingNote, p.Note,
        receipts = p.Receipts.OrderByDescending(r => r.PaidAt).Select(r => new { r.Amount, r.Method, r.PaidAt }),
        claims = p.Claims.OrderByDescending(c => c.CreatedAt).Select(c => new
        {
            c.Id, c.Code, c.IncidentDate, c.Description, c.ClaimAmount, c.AssessedAmount, c.AssessmentNote,
            c.AssessedBy, c.AssessedAt, c.PaidAt, c.PayoutRefNo,
            status = (int)c.Status, statusText = Ui.Claim(c.Status).text, statusCss = Ui.Claim(c.Status).css
        })
    };
}

public record DashDto(int Active, int ExpiringSoon, int OpenClaims, decimal PremiumMonth, int Policies, List<ByTypeDto> ByType);
public record ByTypeDto(string Type, int Count);

public class InsurerReq { public string Name { get; set; } = ""; public string? Code { get; set; } public string? Hotline { get; set; } }
public class PolicyReq
{
    public string CustomerName { get; set; } = ""; public string? CustomerPhone { get; set; }
    public string VehiclePlate { get; set; } = ""; public string? VehicleModel { get; set; } public int VehicleYear { get; set; } = DateTime.Today.Year;
    public int InsurerId { get; set; } public int Type { get; set; } public decimal SumInsured { get; set; } public decimal Premium { get; set; }
    public DateTime StartDate { get; set; } public DateTime EndDate { get; set; } public string? Note { get; set; }
}
public class UnderwriteReq { public bool Approve { get; set; } = true; public string? By { get; set; } public string? Note { get; set; } }
public class ReceiptReq { public decimal Amount { get; set; } public string? Method { get; set; } }
public class ClaimReq { public DateTime IncidentDate { get; set; } public string? Description { get; set; } public decimal ClaimAmount { get; set; } }
public class AssessClaimReq { public bool Approve { get; set; } = true; public decimal? AssessedAmount { get; set; } public string? Note { get; set; } public string? By { get; set; } }
public class PayoutClaimReq { public string? RefNo { get; set; } }
public class ClaimStatusReq { public int Status { get; set; } }
