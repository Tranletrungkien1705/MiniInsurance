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
public class ApiV1Controller(
    IInsuranceService svc,
    IInsuranceExportService exportSvc,
    ICache cache,
    ITenantContext tenant,
    AppDbContext db) : ControllerBase
{
    private static object ToPagedResult<T>(IReadOnlyList<T> all, int page, int pageSize)
    {
        var ps = pageSize is 15 or 25 or 50 ? pageSize : Math.Clamp(pageSize, 1, 100);
        var total = all.Count;
        var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)ps));
        var safePage = Math.Clamp(page, 1, totalPages);
        var items = all.Skip((safePage - 1) * ps).Take(ps).ToList();
        return new { items, total, page = safePage, pageSize = ps, totalPages };
    }

    // ===== ORGS / MULTI-TENANT SWITCHER =====
    [HttpGet("orgs")]
    public async Task<IActionResult> Orgs([FromQuery] string? q, [FromQuery] int? page, [FromQuery] int pageSize = 15)
    {
        var query = db.Orgs.AsNoTracking().IgnoreQueryFilters().AsQueryable();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var kw = $"%{q.Trim()}%";
            query = query.Where(o => EF.Functions.Like(o.Name, kw) || EF.Functions.Like(o.Code, kw));
        }
        // Khóa API chỉ trả cho quản trị viên và chỉ của tổ chức đang chọn.
        var showKey = TenantContext.IsAdmin(User);
        var rows = (await query.AsNoTracking().OrderBy(o => o.CreatedAt).ToListAsync())
            .Select(o => new
            {
                o.Id, o.Name, o.Code, o.TaxCode, o.Address, ApiKey = showKey && o.Id == tenant.OrgId ? o.ApiKey : null,
                o.ClaimApprovalLimitL1, o.AutoUwMaxSumInsured, o.RenewalLeadDays, o.IsActive, o.CreatedAt,
                isCurrent = o.Id == tenant.OrgId,
                isDefault = o.Id == TenantContext.DefaultOrgId
            })
            .ToList();

        return page.HasValue ? Ok(ToPagedResult(rows, page.Value, pageSize)) : Ok(rows);
    }

    [HttpPost("orgs/switch")]
    public async Task<IActionResult> SwitchOrg([FromBody] SwitchOrgReq r)
    {
        // Chọn theo mã tổ chức cần quyền quản trị; người giữ khóa API thì chỉ vào được tổ chức của khóa đó.
        if (r.OrgId is null && string.IsNullOrWhiteSpace(r.ApiKey))
            return BadRequest(new { error = "Cần chọn tổ chức." });
        if (r.OrgId is not null && !TenantContext.IsAdmin(User))
            return StatusCode(403, new { error = "Chỉ quản trị viên được chuyển tổ chức." });
        var key = r.ApiKey?.Trim();
        var org = await db.Orgs.IgnoreQueryFilters().FirstOrDefaultAsync(o => r.OrgId != null ? o.Id == r.OrgId : o.ApiKey == key);
        if (org == null) return NotFound(new { error = "Không tìm thấy tổ chức đã chọn." });
        if (!org.IsActive) return BadRequest(new { error = "Tổ chức đang tạm ngưng hoạt động." });

        Response.Cookies.Append(TenantContext.CookieName, org.ApiKey, new CookieOptions
        {
            IsEssential = true,
            HttpOnly = true, // cookie mang khóa API
            SameSite = SameSiteMode.Lax,
            Path = "/",
            Expires = DateTimeOffset.UtcNow.AddDays(30)
        });
        await cache.RemoveByPrefixAsync("ins:dash:");
        return Ok(new { ok = true, orgId = org.Id, name = org.Name, code = org.Code });
    }

    [HttpPut("orgs/{id:guid}")]
    public async Task<IActionResult> UpdateOrg(Guid id, [FromBody] OrgReq r)
    {
        if (!TenantContext.IsAdmin(User)) return StatusCode(403, new { error = "Chỉ quản trị viên được sửa hoặc xóa tổ chức." });
        var org = await db.Orgs.IgnoreQueryFilters().FirstOrDefaultAsync(o => o.Id == id);
        if (org == null) return NotFound(new { error = "Không tìm thấy tổ chức." });
        if (string.IsNullOrWhiteSpace(r.Name)) return BadRequest(new { error = "Cần tên tổ chức." });

        org.Name = r.Name.Trim();
        if (r.Code != null) org.Code = r.Code.Trim().ToUpperInvariant();
        if (r.TaxCode != null) org.TaxCode = string.IsNullOrWhiteSpace(r.TaxCode) ? null : r.TaxCode.Trim();
        if (r.Address != null) org.Address = string.IsNullOrWhiteSpace(r.Address) ? null : r.Address.Trim();
        if (r.ClaimApprovalLimitL1.HasValue && r.ClaimApprovalLimitL1.Value > 0)
            org.ClaimApprovalLimitL1 = r.ClaimApprovalLimitL1.Value;
        if (r.AutoUwMaxSumInsured.HasValue && r.AutoUwMaxSumInsured.Value > 0)
            org.AutoUwMaxSumInsured = r.AutoUwMaxSumInsured.Value;
        if (r.RenewalLeadDays.HasValue && r.RenewalLeadDays.Value > 0)
            org.RenewalLeadDays = r.RenewalLeadDays.Value;
        if (r.IsActive.HasValue) org.IsActive = r.IsActive.Value;

        await db.SaveChangesAsync();
        return Ok(new { ok = true, msg = $"Đã cập nhật chi nhánh/tổ chức {org.Name}." });
    }

    [HttpDelete("orgs/{id:guid}")]
    public async Task<IActionResult> DeleteOrg(Guid id)
    {
        if (!TenantContext.IsAdmin(User)) return StatusCode(403, new { error = "Chỉ quản trị viên được sửa hoặc xóa tổ chức." });
        if (id == TenantContext.DefaultOrgId)
            return BadRequest(new { error = "Không thể xóa Tổ chức Mặc định của hệ thống." });
        var org = await db.Orgs.IgnoreQueryFilters().FirstOrDefaultAsync(o => o.Id == id);
        if (org == null) return NotFound(new { error = "Không tìm thấy tổ chức." });

        var hasPolicies = await db.Policies.IgnoreQueryFilters().AnyAsync(p => p.OrgId == id);
        if (hasPolicies)
            return BadRequest(new { error = "Tổ chức đã phát sinh hợp đồng bảo hiểm — không thể xóa." });

        db.Orgs.Remove(org);
        await db.SaveChangesAsync();
        return Ok(new { ok = true, msg = $"Đã xóa tổ chức {org.Name}." });
    }

    // ===== DASHBOARD & PRICING =====
    [HttpGet("dashboard")]
    public async Task<IActionResult> Dashboard()
    {
        var key = $"ins:dash:{tenant.OrgId}";
        var hit = await cache.GetAsync<DashDto>(key);
        if (hit != null) { Response.Headers["X-Cache"] = "HIT"; return Ok(hit); }
        var d = await svc.DashboardAsync();
        var dto = new DashDto(
            d.Active, d.ExpiringSoon, d.OpenClaims, d.PremiumMonth, d.Policies,
            d.ByType.Select(x => new ByTypeDto(Ui.Type(x.Item1), x.Item2)).ToList(),
            d.Expiring60Days, d.PendingUw, d.MotorCount, d.CargoCount);
        await cache.SetAsync(key, dto, TimeSpan.FromSeconds(30));
        Response.Headers["X-Cache"] = "MISS";
        return Ok(dto);
    }

    [HttpGet("calculate-premium")]
    public IActionResult CalculatePremium(
        [FromQuery] int type,
        [FromQuery] decimal sumInsured,
        [FromQuery] int vehicleYear = 2026,
        [FromQuery] int termMonths = 12,
        [FromQuery] int seatCount = 5,
        [FromQuery] bool isCommercial = false,
        [FromQuery] decimal deductible = 500_000m,
        [FromQuery] int ncbLevel = 0,
        [FromQuery] bool flood = false,
        [FromQuery] bool theft = false,
        [FromQuery] bool genuineGarage = false)
        => Ok(svc.CalculatePremium((InsuranceType)type, sumInsured, vehicleYear, termMonths, seatCount, isCommercial, deductible, ncbLevel, flood, theft, genuineGarage));

    // ===== INSURERS MASTER CRUD =====
    [HttpGet("insurers")]
    public async Task<IActionResult> Insurers([FromQuery] string? q, [FromQuery] bool? isActive, [FromQuery] int? page, [FromQuery] int pageSize = 15)
    {
        var list = await svc.InsurersAsync(q, isActive);
        var policyCounts = await db.Policies
            .GroupBy(p => p.InsurerId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count);

        var rows = list.Select(i => new
        {
            i.Id, i.Code, i.Name, i.Hotline, i.TaxCode, i.ClaimsHotline,
            i.CommissionRatePct, i.IsDefault, i.IsActive, i.UpdatedAt,
            policyCount = policyCounts.GetValueOrDefault(i.Id, 0)
        }).ToList();

        return page.HasValue ? Ok(ToPagedResult(rows, page.Value, pageSize)) : Ok(rows);
    }

    [HttpPost("insurers")]
    public async Task<IActionResult> CreateInsurer([FromBody] InsurerReq r)
    {
        if (string.IsNullOrWhiteSpace(r.Name)) return BadRequest(new { error = "Cần tên công ty BH." });
        try
        {
            var id = await svc.CreateInsurerAsync(new Insurer
            {
                Name = r.Name.Trim(),
                Code = r.Code ?? "",
                Hotline = r.Hotline?.Trim(),
                TaxCode = r.TaxCode?.Trim(),
                ClaimsHotline = r.ClaimsHotline?.Trim(),
                CommissionRatePct = r.CommissionRatePct ?? 15.0m,
                IsDefault = r.IsDefault ?? false,
                IsActive = r.IsActive ?? true
            });
            await cache.RemoveByPrefixAsync("ins:dash:");
            return Ok(new { id });
        }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpPut("insurers/{id:int}")]
    public async Task<IActionResult> UpdateInsurer(int id, [FromBody] InsurerReq r)
    {
        var (ok, msg) = await svc.UpdateInsurerAsync(id, new Insurer
        {
            Name = r.Name ?? "",
            Code = r.Code ?? "",
            Hotline = r.Hotline,
            TaxCode = r.TaxCode,
            ClaimsHotline = r.ClaimsHotline,
            CommissionRatePct = r.CommissionRatePct ?? 15.0m,
            IsDefault = r.IsDefault ?? false,
            IsActive = r.IsActive ?? true
        });
        await cache.RemoveByPrefixAsync("ins:dash:");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg });
    }

    [HttpDelete("insurers/{id:int}")]
    public async Task<IActionResult> DeleteInsurer(int id)
    {
        var (ok, msg) = await svc.DeleteInsurerAsync(id);
        await cache.RemoveByPrefixAsync("ins:dash:");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg });
    }

    // ===== POLICIES CRUD & LIFECYCLE =====
    [HttpGet("policies")]
    public async Task<IActionResult> Policies(
        [FromQuery] PolicyStatus? status,
        [FromQuery] string? q,
        [FromQuery] string? category,
        [FromQuery] int? page,
        [FromQuery] int pageSize = 15)
    {
        var rows = (await svc.PoliciesAsync(status, q, category)).Select(ToListDto).ToList();
        return page.HasValue ? Ok(ToPagedResult(rows, page.Value, pageSize)) : Ok(rows);
    }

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
            CustomerId = r.CustomerId,
            VehicleId = r.VehicleId,
            AgentId = r.AgentId,
            CustomerName = r.CustomerName.Trim(),
            CustomerPhone = r.CustomerPhone?.Trim(),
            VehiclePlate = r.VehiclePlate.Trim(),
            VehicleModel = r.VehicleModel?.Trim(),
            VehicleYear = r.VehicleYear > 1990 ? r.VehicleYear : DateTime.Today.Year,
            InsurerId = r.InsurerId,
            Type = (InsuranceType)r.Type,
            SumInsured = r.SumInsured,
            Premium = r.Premium,
            StartDate = r.StartDate == default ? DateTime.Today : r.StartDate,
            EndDate = r.EndDate == default ? DateTime.Today.AddYears(1) : r.EndDate,
            Note = r.Note?.Trim(),
            LienholderBank = string.IsNullOrWhiteSpace(r.LienholderBank) ? null : r.LienholderBank.Trim(),
            IsCommercialUse = r.IsCommercialUse ?? false,
            SeatCount = r.SeatCount ?? 5,
            DeductibleAmount = r.DeductibleAmount ?? 500_000m,
            NcbLevel = r.NcbLevel ?? 0,
            IncludesFloodClause = r.IncludesFloodClause ?? false,
            IncludesTheftClause = r.IncludesTheftClause ?? false,
            IncludesGenuineGarage = r.IncludesGenuineGarage ?? false,
            ProductCategory = string.IsNullOrWhiteSpace(r.ProductCategory) ? "Motor" : r.ProductCategory.Trim()
        });

        // Cho phép Auto-UW tường minh với đơn TNDS bắt buộc khi khách/showroom bật cờ
        if (r.AutoUw == true && (InsuranceType)r.Type == InsuranceType.CompulsoryTPL)
            await svc.UnderwriteAsync(id, true, "Auto-UW TNDS", "Đơn TNDS bắt buộc đạt chuẩn Auto-UW");

        await cache.RemoveByPrefixAsync("ins:dash:");
        return Ok(new { id });
    }

    [HttpPut("policies/{id:int}")]
    public async Task<IActionResult> UpdatePolicy(int id, [FromBody] PolicyReq r)
    {
        var (ok, msg) = await svc.UpdatePolicyAsync(id, new Policy
        {
            CustomerId = r.CustomerId,
            VehicleId = r.VehicleId,
            AgentId = r.AgentId,
            CustomerName = r.CustomerName ?? "",
            CustomerPhone = r.CustomerPhone,
            VehiclePlate = r.VehiclePlate ?? "",
            VehicleModel = r.VehicleModel,
            VehicleYear = r.VehicleYear,
            InsurerId = r.InsurerId,
            Type = (InsuranceType)r.Type,
            SumInsured = r.SumInsured,
            Premium = r.Premium,
            StartDate = r.StartDate,
            EndDate = r.EndDate,
            Note = r.Note,
            LienholderBank = r.LienholderBank,
            IsCommercialUse = r.IsCommercialUse ?? false,
            SeatCount = r.SeatCount ?? 5,
            DeductibleAmount = r.DeductibleAmount ?? 500_000m,
            IncludesFloodClause = r.IncludesFloodClause ?? false,
            IncludesTheftClause = r.IncludesTheftClause ?? false,
            IncludesGenuineGarage = r.IncludesGenuineGarage ?? false,
            ProductCategory = r.ProductCategory ?? "Motor"
        });
        await cache.RemoveByPrefixAsync("ins:dash:");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg });
    }

    [HttpDelete("policies/{id:int}")]
    public async Task<IActionResult> DeletePolicy(int id)
    {
        var (ok, msg) = await svc.DeletePolicyAsync(id);
        await cache.RemoveByPrefixAsync("ins:dash:");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg });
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
        var (ok, msg) = await svc.AddReceiptAsync(id, r.Amount, string.IsNullOrWhiteSpace(r.Method) ? "Tiền mặt" : r.Method!, r.ReferenceNo);
        await cache.RemoveByPrefixAsync("ins:dash:");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg });
    }

    [HttpGet("policies/{id:int}/cancel-preview")]
    public async Task<IActionResult> CancelPreview(int id, [FromQuery] DateTime? cancelDate)
    {
        var preview = await svc.CancelPreviewAsync(id, cancelDate);
        return preview == null ? NotFound(new { error = "Không tìm thấy hợp đồng." }) : Ok(preview);
    }

    [HttpPost("policies/{id:int}/cancel")]
    public async Task<IActionResult> Cancel(int id, [FromBody] CancelPolicyReq? r = null)
    {
        var (ok, msg, refundAmount) = await svc.CancelPolicyAsync(id, r?.Reason, r?.CancelDate);
        await cache.RemoveByPrefixAsync("ins:dash:");
        return ok ? Ok(new { ok, msg, refundAmount }) : BadRequest(new { ok, error = msg });
    }

    [HttpPost("policies/sweep-expired")]
    public async Task<IActionResult> SweepExpired()
    {
        var sweptCount = await svc.RunExpirySweepAsync();
        await cache.RemoveByPrefixAsync("ins:dash:");
        return Ok(new { ok = true, sweptCount });
    }

    // ===== RENEWALS QUEUE =====
    [HttpGet("renewals")]
    public async Task<IActionResult> Renewals([FromQuery] string? window = "all", [FromQuery] string? q = null, [FromQuery] int? page = null, [FromQuery] int pageSize = 15)
    {
        var rows = await svc.GetRenewalsAsync(window, q);
        return page.HasValue ? Ok(ToPagedResult(rows, page.Value, pageSize)) : Ok(rows);
    }

    [HttpPost("policies/{id:int}/renew")]
    public async Task<IActionResult> RenewPolicy(int id, [FromBody] RenewPolicyReq? r = null)
    {
        var (ok, msg, newPolicyId) = await svc.RenewPolicyAsync(
            id, r?.InsurerId, r?.StartDate, r?.EndDate, r?.SumInsured, r?.Premium, r?.AutoApproveUw ?? false, r?.Note);
        await cache.RemoveByPrefixAsync("ins:dash:");
        return ok ? Ok(new { ok, msg, newPolicyId }) : BadRequest(new { ok, error = msg });
    }

    [HttpPost("policies/{id:int}/renewal-contact")]
    public async Task<IActionResult> LogRenewalContact(int id, [FromBody] RenewalContactReq r)
    {
        var (ok, msg) = await svc.LogRenewalContactAsync(id, r.Note, r.Outcome);
        return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg });
    }

    // ===== CLAIMS 5-STAGE STATE MACHINE & CRUD =====
    [HttpGet("claims")]
    public async Task<IActionResult> Claims([FromQuery] ClaimStatus? status, [FromQuery] string? q, [FromQuery] int? page, [FromQuery] int pageSize = 15)
    {
        var rows = (await svc.ClaimsAsync(status, q)).Select(ToClaimDto).ToList();
        return page.HasValue ? Ok(ToPagedResult(rows, page.Value, pageSize)) : Ok(rows);
    }

    [HttpGet("claims/{id:int}")]
    public async Task<IActionResult> ClaimDetail(int id)
    {
        var c = await svc.GetClaimAsync(id);
        return c == null ? NotFound(new { error = "Không tìm thấy hồ sơ bồi thường." }) : Ok(ToClaimDto(c));
    }

    [HttpPost("policies/{id:int}/claims")]
    public async Task<IActionResult> FileClaim(int id, [FromBody] ClaimReq r)
    {
        try
        {
            var cid = await svc.FileClaimAsync(id, r.IncidentDate == default ? DateTime.Today : r.IncidentDate, r.Description ?? "", r.ClaimAmount, r.GarageName);
            await cache.RemoveByPrefixAsync("ins:dash:");
            return Ok(new { id = cid });
        }
        catch (KeyNotFoundException) { return NotFound(new { error = "Không tìm thấy hợp đồng." }); }
        catch (InvalidOperationException e) { return BadRequest(new { error = e.Message }); }
    }

    [HttpPut("claims/{id:int}")]
    public async Task<IActionResult> UpdateClaim(int id, [FromBody] ClaimReq r)
    {
        var (ok, msg) = await svc.UpdateClaimAsync(id, r.IncidentDate == default ? null : r.IncidentDate, r.Description, r.ClaimAmount > 0 ? r.ClaimAmount : null, r.GarageName);
        await cache.RemoveByPrefixAsync("ins:dash:");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg });
    }

    [HttpGet("claims/{id:int}/photos")]
    public async Task<IActionResult> ClaimPhotos(int id)
    {
        var row = await db.Claims.AsNoTracking().Where(c => c.Id == id).Select(c => new { c.EvidenceJson }).FirstOrDefaultAsync();
        return row == null ? NotFound(new { error = "Không tìm thấy hồ sơ bồi thường." }) : Content(string.IsNullOrWhiteSpace(row.EvidenceJson) ? "[]" : row.EvidenceJson, "application/json");
    }

    [HttpPut("claims/{id:int}/photos")]
    [RequestSizeLimit(30_000_000)]
    public async Task<IActionResult> SaveClaimPhotos(int id, [FromBody] List<ClaimPhoto> photos)
    {
        if (photos.Count > 40) return BadRequest(new { error = "Mỗi hồ sơ lưu tối đa 40 ảnh." });
        if (photos.Any(p => string.IsNullOrWhiteSpace(p.Src) || p.Src.TrimStart().StartsWith("javascript:", StringComparison.OrdinalIgnoreCase)))
            return BadRequest(new { error = "Có ảnh trống hoặc không hợp lệ." });
        var c = await db.Claims.FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return NotFound(new { error = "Không tìm thấy hồ sơ bồi thường." });
        if (c.Status is Models.ClaimStatus.Paid or Models.ClaimStatus.Rejected) return BadRequest(new { error = "Hồ sơ đã đóng, không đổi ảnh được nữa." });
        c.EvidenceJson = System.Text.Json.JsonSerializer.Serialize(photos, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        await db.SaveChangesAsync();
        return Ok(new { ok = true, count = photos.Count });
    }

    [HttpDelete("claims/{id:int}")]
    public async Task<IActionResult> DeleteClaim(int id)
    {
        var (ok, msg) = await svc.DeleteClaimAsync(id);
        await cache.RemoveByPrefixAsync("ins:dash:");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg });
    }

    [HttpPost("claims/{id:int}/survey")]
    public async Task<IActionResult> SubmitSurvey(int id, [FromBody] ClaimSurveyReq r)
    {
        var (ok, msg) = await svc.SubmitLossSurveyAsync(id, r.SurveyorName ?? "", r.GarageName, r.SurveyNote, r.PhotosChecked);
        await cache.RemoveByPrefixAsync("ins:dash:");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg });
    }

    [HttpPost("claims/{id:int}/estimate")]
    public async Task<IActionResult> SubmitEstimate(int id, [FromBody] ClaimEstimateReq r)
    {
        var items = (r.Items ?? []).Select(x => new ClaimEstimateLineInput(
            x.ItemType ?? "Phụ tùng", x.PartName ?? "", x.Quantity, x.ProposedAmount, x.ApprovedAmount, x.DepreciationPct, x.Note)).ToList();
        var (ok, msg, netApprovedAmount) = await svc.SubmitGarageEstimateAsync(
            id, r.GarageName, items, r.DepreciationPct, r.FaultRatioPct, r.DeductibleApplied, r.Note);
        await cache.RemoveByPrefixAsync("ins:dash:");
        return ok ? Ok(new { ok, msg, netApprovedAmount }) : BadRequest(new { ok, error = msg });
    }

    [HttpPost("claims/{id:int}/assess")]
    public async Task<IActionResult> AssessClaim(int id, [FromBody] AssessClaimReq r)
    {
        var (ok, msg) = await svc.AssessClaimAsync(id, r.Approve, r.AssessedAmount, r.Note, r.By, r.ApproveL2);
        await cache.RemoveByPrefixAsync("ins:dash:");
        return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg });
    }

    [HttpPost("claims/{id:int}/payout")]
    public async Task<IActionResult> PayoutClaim(int id, [FromBody] PayoutClaimReq? r)
    {
        var (ok, msg) = await svc.PayoutClaimAsync(id, r?.RefNo, r?.PayeeType, r?.PayeeName, r?.LienholderReleased ?? false, r?.LienholderReleaseRef);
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

    // ===== BI REPORTS & EXPORTS =====
    [HttpGet("reports/commission-loss-ratio")]
    public async Task<IActionResult> CommissionLossRatioReport([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int? insurerId)
        => Ok(await svc.GetCommissionLossRatioReportAsync(from, to, insurerId));

    [HttpGet("export/commission-loss-ratio.xlsx")]
    public async Task<IActionResult> ExportCommissionLossRatioWorkbook([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int? insurerId)
    {
        var report = await svc.GetCommissionLossRatioReportAsync(from, to, insurerId);
        var bytes = exportSvc.BuildCommissionLossRatioWorkbook(report);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"MiniInsurance_BI_HoaHong_LossRatio_{DateTime.Now:yyyyMMdd}.xlsx");
    }

    [HttpGet("export/commission-loss-ratio.pdf")]
    public async Task<IActionResult> ExportCommissionLossRatioPdf([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int? insurerId)
    {
        var report = await svc.GetCommissionLossRatioReportAsync(from, to, insurerId);
        var bytes = exportSvc.BuildCommissionLossRatioPdf(report);
        return File(bytes, "application/pdf", $"MiniInsurance_BI_HoaHong_LossRatio_{DateTime.Now:yyyyMMdd}.pdf");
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

    [HttpPost("export/table.xlsx")]
    [Produces("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")]
    public IActionResult ExportTableExcel([FromBody] InsuranceExportTableRequest req)
    {
        if (req.Columns is null || req.Columns.Count == 0)
            return BadRequest(new { error = "Cần danh sách Columns." });
        var bytes = exportSvc.ExportTableExcel(req);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"MiniInsurance-Export-{DateTime.Now:yyyyMMdd}.xlsx");
    }

    [HttpPost("export/table.pdf")]
    [Produces("application/pdf")]
    public IActionResult ExportTablePdf([FromBody] InsuranceExportTableRequest req)
    {
        if (req.Columns is null || req.Columns.Count == 0)
            return BadRequest(new { error = "Cần danh sách Columns." });
        var bytes = exportSvc.ExportTablePdf(req);
        return File(bytes, "application/pdf", $"MiniInsurance-Export-{DateTime.Now:yyyyMMdd}.pdf");
    }

    private static string UwText(UnderwritingStatus uw) => uw switch
    {
        UnderwritingStatus.Approved => "Đã duyệt TĐ",
        UnderwritingStatus.Rejected => "Từ chối TĐ",
        _ => "Chờ thẩm định"
    };

    private static object ToListDto(Policy p) => new
    {
        p.Id, p.Code, p.CustomerName, p.CustomerPhone, p.VehiclePlate, p.VehicleModel, p.VehicleYear,
        insurerId = p.InsurerId, insurer = p.Insurer?.Name,
        typeId = (int)p.Type, type = Ui.Type(p.Type),
        p.SumInsured, p.Premium, paid = p.Paid, p.StartDate, p.EndDate,
        status = (int)p.Status, statusText = Ui.Status(p.Status).text, statusCss = Ui.Status(p.Status).css,
        underwritingStatus = (int)p.UnderwritingStatus, underwritingText = UwText(p.UnderwritingStatus),
        expiringSoon = p.IsExpiringSoon, daysToExpiry = p.DaysToExpiry,
        isOverdue = p.Status == PolicyStatus.Active && p.EndDate.Date < DateTime.Today,
        p.ProductCategory, categoryText = Ui.Category(p.ProductCategory),
        p.LienholderBank, p.IsCommercialUse, p.SeatCount, p.DeductibleAmount, p.ParentPolicyId, p.Note
    };

    private static object ToDetailDto(Policy p) => new
    {
        p.Id, p.Code, p.CustomerId, p.VehicleId, p.AgentId,
        p.CustomerName, p.CustomerPhone, p.VehiclePlate, p.VehicleModel, p.VehicleYear,
        insurerId = p.InsurerId, insurer = p.Insurer?.Name,
        type = (int)p.Type, typeText = Ui.Type(p.Type),
        p.SumInsured, p.Premium, paid = p.Paid,
        p.NetPremiumBeforeVat, p.VatAmount, p.MotorFundAmount,
        p.StartDate, p.EndDate, p.CreatedAt,
        expiringSoon = p.IsExpiringSoon, daysToExpiry = p.DaysToExpiry,
        status = (int)p.Status, statusText = Ui.Status(p.Status).text, statusCss = Ui.Status(p.Status).css,
        underwritingStatus = (int)p.UnderwritingStatus, underwritingText = UwText(p.UnderwritingStatus),
        p.UnderwrittenBy, p.UnderwrittenAt, p.UnderwritingNote, p.Note,
        p.ParentPolicyId, p.LienholderBank, p.IsCommercialUse, p.SeatCount, p.DeductibleAmount,
        p.NcbLevel, p.NcbDiscountPct, p.IncludesFloodClause, p.IncludesTheftClause, p.IncludesGenuineGarage,
        p.ProductCategory, categoryText = Ui.Category(p.ProductCategory), p.CertificateQrToken,
        p.RenewalContactCount, p.LastRenewalContactAt, p.LastRenewalContactNote, p.RenewalOutcome,
        p.CancelledAt, p.CancelReason, p.RefundAmount,
        receipts = p.Receipts.OrderByDescending(r => r.PaidAt).Select(r => new { r.Id, r.Amount, r.Method, r.ReceiptType, r.ReferenceNo, r.PaidAt, r.IsVoided, r.VoidedBy, r.VoidedAt, r.VoidReason, r.EinvoiceNo, r.EinvoiceLookupCode }),
        claims = p.Claims.OrderByDescending(c => c.CreatedAt).Select(ToClaimDto)
    };

    private static object ToClaimDto(Claim c) => new
    {
        c.Id, c.Code, c.PolicyId,
        policyCode = c.Policy?.Code,
        customerName = c.Policy?.CustomerName,
        vehiclePlate = c.Policy?.VehiclePlate,
        insurer = c.Policy?.Insurer?.Name,
        lienholderBank = c.Policy?.LienholderBank,
        sumInsured = c.Policy?.SumInsured ?? 0m,
        c.IncidentDate, c.Description, c.ClaimAmount, c.AssessedAmount, c.AssessmentNote, c.AssessedBy, c.AssessedAt,
        c.PaidAt, c.PayoutRefNo,
        c.SurveyorName, c.SurveyAssignedAt, c.SurveyCompletedAt, c.SurveyNote, c.PhotosChecked,
        c.GarageName, c.DepreciationPct, c.DepreciationAmount, c.FaultRatioPct, c.DeductibleApplied,
        c.EstimatedTotalAmount, c.NetApprovedAmount, c.ApprovalLevel,
        c.ApprovedByL1, c.ApprovedAtL1, c.ApprovedByL2, c.ApprovedAtL2,
        c.PayeeType, c.PayeeName, c.LienholderReleased, c.LienholderReleaseRef,
        c.PenaltyDeductionAmount, c.RepairInvoiceNo, c.SubrogationStatus, c.SubrogationExpected, c.SubrogationRecovered, c.SubrogationNote, c.RiskScore, c.SlaDueAt, c.ClosedAt,
        estimateItems = c.EstimateItems.Select(x => new
        {
            x.Id, x.ItemType, x.PartName, x.Quantity, x.ProposedAmount, x.ApprovedAmount, x.DepreciationPct, x.Note
        }),
        status = (int)c.Status, statusText = Ui.Claim(c.Status).text, statusCss = Ui.Claim(c.Status).css, c.CreatedAt
    };
}

public record DashDto(
    int Active,
    int ExpiringSoon,
    int OpenClaims,
    decimal PremiumMonth,
    int Policies,
    List<ByTypeDto> ByType,
    int Expiring60Days = 0,
    int PendingUw = 0,
    int MotorCount = 0,
    int CargoCount = 0);

public record ClaimPhoto(string? Id, string? Title, string? Tag, string? Sub, string? Src, bool Custom = true);
public record ByTypeDto(string Type, int Count);

public class SwitchOrgReq { public Guid? OrgId { get; set; } public string? ApiKey { get; set; } }
public class OrgReq
{
    public string? Name { get; set; }
    public string? Code { get; set; }
    public string? TaxCode { get; set; }
    public string? Address { get; set; }
    public decimal? ClaimApprovalLimitL1 { get; set; }
    public decimal? AutoUwMaxSumInsured { get; set; }
    public int? RenewalLeadDays { get; set; }
    public bool? IsActive { get; set; }
}

public class InsurerReq
{
    public string Name { get; set; } = "";
    public string? Code { get; set; }
    public string? Hotline { get; set; }
    public string? TaxCode { get; set; }
    public string? ClaimsHotline { get; set; }
    public decimal? CommissionRatePct { get; set; }
    public bool? IsDefault { get; set; }
    public bool? IsActive { get; set; }
}

public class PolicyReq
{
    public int? CustomerId { get; set; }
    public int? VehicleId { get; set; }
    public int? AgentId { get; set; }
    public string CustomerName { get; set; } = "";
    public string? CustomerPhone { get; set; }
    public string VehiclePlate { get; set; } = "";
    public string? VehicleModel { get; set; }
    public int VehicleYear { get; set; } = DateTime.Today.Year;
    public int InsurerId { get; set; }
    public int Type { get; set; }
    public decimal SumInsured { get; set; }
    public decimal Premium { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public string? Note { get; set; }
    public string? LienholderBank { get; set; }
    public bool? IsCommercialUse { get; set; }
    public int? SeatCount { get; set; }
    public decimal? DeductibleAmount { get; set; }
    public int? NcbLevel { get; set; }
    public bool? IncludesFloodClause { get; set; }
    public bool? IncludesTheftClause { get; set; }
    public bool? IncludesGenuineGarage { get; set; }
    public string? ProductCategory { get; set; }
    public bool? AutoUw { get; set; }
}

public class UnderwriteReq { public bool Approve { get; set; } = true; public string? By { get; set; } public string? Note { get; set; } }
public class ReceiptReq { public decimal Amount { get; set; } public string? Method { get; set; } public string? ReferenceNo { get; set; } }
public class CancelPolicyReq { public string? Reason { get; set; } public DateTime? CancelDate { get; set; } }
public class RenewPolicyReq { public int? InsurerId { get; set; } public DateTime? StartDate { get; set; } public DateTime? EndDate { get; set; } public decimal? SumInsured { get; set; } public decimal? Premium { get; set; } public bool AutoApproveUw { get; set; } public string? Note { get; set; } }
public class RenewalContactReq { public string? Note { get; set; } public string? Outcome { get; set; } }
public class ClaimReq { public DateTime IncidentDate { get; set; } public string? Description { get; set; } public decimal ClaimAmount { get; set; } public string? GarageName { get; set; } }
public class ClaimSurveyReq { public string? SurveyorName { get; set; } public string? GarageName { get; set; } public string? SurveyNote { get; set; } public bool PhotosChecked { get; set; } }
public class ClaimEstimateLineReq { public string? ItemType { get; set; } public string? PartName { get; set; } public int Quantity { get; set; } = 1; public decimal ProposedAmount { get; set; } public decimal ApprovedAmount { get; set; } public decimal DepreciationPct { get; set; } public string? Note { get; set; } }
public class ClaimEstimateReq { public string? GarageName { get; set; } public List<ClaimEstimateLineReq>? Items { get; set; } public decimal DepreciationPct { get; set; } public decimal FaultRatioPct { get; set; } = 100m; public decimal DeductibleApplied { get; set; } = 500_000m; public string? Note { get; set; } }
public class AssessClaimReq { public bool Approve { get; set; } = true; public decimal? AssessedAmount { get; set; } public string? Note { get; set; } public string? By { get; set; } public bool ApproveL2 { get; set; } }
public class PayoutClaimReq { public string? RefNo { get; set; } public string? PayeeType { get; set; } public string? PayeeName { get; set; } public bool LienholderReleased { get; set; } public string? LienholderReleaseRef { get; set; } }
public class ClaimStatusReq { public int Status { get; set; } }
