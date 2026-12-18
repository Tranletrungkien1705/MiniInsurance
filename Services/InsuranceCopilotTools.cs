using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using MiniInsurance.Data;
using MiniInsurance.Models;
using VinaCore.Core.Copilot;

namespace MiniInsurance.Services;

internal static class InsuranceCopilotScopeHelper
{
    public static (IServiceScope Scope, Guid OrgId) CreateTenantScope(
        IServiceScopeFactory scopeFactory,
        IHttpContextAccessor? httpAccessor,
        CopilotActorContext actor)
    {
        var scope = scopeFactory.CreateScope();
        var httpTenant = httpAccessor?.HttpContext?.RequestServices.GetService<ITenantContext>();
        var scopedTenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        // Set OrgId BEFORE resolving AppDbContext / IInsuranceService because AppDbContext caches _orgId in ctor.
        if (httpTenant is not null && httpTenant.OrgId != Guid.Empty)
        {
            scopedTenant.OrgId = httpTenant.OrgId;
        }
        else if (Guid.TryParse(actor.TenantId, out var tid) && tid != Guid.Empty)
        {
            scopedTenant.OrgId = tid;
        }
        return (scope, scopedTenant.OrgId);
    }

    public static string? GetArg(IReadOnlyDictionary<string, object?> args, params string[] keys)
    {
        foreach (var k in keys)
        {
            if (args.TryGetValue(k, out var val) && val is not null)
            {
                var s = val.ToString()?.Trim();
                if (!string.IsNullOrWhiteSpace(s)) return s;
            }
        }
        return null;
    }

    public static decimal? GetDecimalArg(IReadOnlyDictionary<string, object?> args, params string[] keys)
    {
        foreach (var k in keys)
        {
            if (args.TryGetValue(k, out var val) && val is not null && decimal.TryParse(val.ToString(), out var d))
                return d;
        }
        return null;
    }

    public static int? GetIntArg(IReadOnlyDictionary<string, object?> args, params string[] keys)
    {
        foreach (var k in keys)
        {
            if (args.TryGetValue(k, out var val) && val is not null && int.TryParse(val.ToString(), out var n))
                return n;
        }
        return null;
    }

    public static bool? GetBoolArg(IReadOnlyDictionary<string, object?> args, params string[] keys)
    {
        foreach (var k in keys)
        {
            if (!args.TryGetValue(k, out var val) || val is null) continue;
            if (val is bool b) return b;
            if (val is System.Text.Json.JsonElement je)
            {
                if (je.ValueKind == System.Text.Json.JsonValueKind.True) return true;
                if (je.ValueKind == System.Text.Json.JsonValueKind.False) return false;
                if (je.ValueKind == System.Text.Json.JsonValueKind.String && bool.TryParse(je.GetString()?.Trim(), out var jb)) return jb;
                continue;
            }
            if (bool.TryParse(val.ToString()?.Trim(), out var parsed)) return parsed;
        }
        return null;
    }

    public static decimal ParseVndOrDefault(string? rawQuery, decimal fallback)
    {
        if (string.IsNullOrWhiteSpace(rawQuery)) return fallback;
        var tyMatch = Regex.Match(rawQuery, @"(\d+(?:[.,]\d+)?)\s*(?:ty|tỷ)", RegexOptions.IgnoreCase);
        if (tyMatch.Success && decimal.TryParse(tyMatch.Groups[1].Value.Replace(',', '.'), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var ty))
            return ty * 1_000_000_000m;

        var trMatch = Regex.Match(rawQuery, @"(\d{1,5}(?:[.,]\d+)?)\s*(?:tr|trieu|triệu)", RegexOptions.IgnoreCase);
        if (trMatch.Success && decimal.TryParse(trMatch.Groups[1].Value.Replace(',', '.'), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var tr))
            return tr * 1_000_000m;

        return fallback;
    }

    public static string? ExtractPlate(string? rawQuery)
    {
        if (string.IsNullOrWhiteSpace(rawQuery)) return null;
        var m = Regex.Match(rawQuery, @"\b\d{2}[A-Z]{1,2}[-\s]?\d{3,5}(?:\.\d{2})?\b", RegexOptions.IgnoreCase);
        return m.Success ? m.Value.ToUpperInvariant() : null;
    }
}

public sealed class CalculateInsurancePremiumTool(IServiceScopeFactory scopeFactory, IHttpContextAccessor? httpAccessor = null) : IVinaCopilotTool
{
    public string Name => "calculate_insurance_premium";
    public string DisplayName => "Tính phí bảo hiểm Vật chất & TNDS";
    public string Description => "Tính phí bảo hiểm Vật chất thân vỏ và TNDS bắt buộc (NĐ 67/2023) theo giá trị xe, năm sản xuất, số chỗ và ĐKBS.";
    public CopilotAccessMode AccessMode => CopilotAccessMode.ReadOnly;
    public IReadOnlyList<string> AllowedRoles => ["Tư vấn BH", "Giám định viên", "Admin"];
    public IReadOnlyList<string> VietnameseKeywords =>
    [
        "tinh phi", "phi bao hiem", "vat chat", "tnds", "nd 67",
        "calculate premium", "bao hiem xe", "muc phi", "thuy kich"
    ];
    public IReadOnlyList<VinaCopilotParameter> Parameters =>
    [
        new("sumInsured", "number", "Giá trị xe tham gia bảo hiểm (VNĐ)", false),
        new("vehicleYear", "integer", "Năm sản xuất xe", false),
        new("seatCount", "integer", "Số chỗ ngồi", false),
        new("isCommercial", "boolean", "Xe kinh doanh vận tải", false),
        new("flood", "boolean", "Kèm điều khoản thủy kích", false),
        new("query", "string", "Yêu cầu gốc", false)
    ];

    public async Task<CopilotToolResult> ExecuteAsync(
        IReadOnlyDictionary<string, object?> arguments,
        CopilotActorContext actor,
        CancellationToken ct = default)
    {
        var (scope, _) = InsuranceCopilotScopeHelper.CreateTenantScope(scopeFactory, httpAccessor, actor);
        using (scope)
        {
            var svc = scope.ServiceProvider.GetRequiredService<IInsuranceService>();
            var queryText = InsuranceCopilotScopeHelper.GetArg(arguments, "query") ?? string.Empty;
            var norm = VinaVietnameseIntentRouter.Normalize(queryText);

            var sum = InsuranceCopilotScopeHelper.GetDecimalArg(arguments, "sumInsured")
                ?? InsuranceCopilotScopeHelper.ParseVndOrDefault(queryText, 850_000_000m);
            var year = InsuranceCopilotScopeHelper.GetIntArg(arguments, "vehicleYear") ?? DateTime.Today.Year;
            var seats = InsuranceCopilotScopeHelper.GetIntArg(arguments, "seatCount") ?? 5;
            var isCommercial = InsuranceCopilotScopeHelper.GetBoolArg(arguments, "isCommercial")
                ?? (norm.Contains("kinh doanh") || norm.Contains("taxi") || norm.Contains("dich vu"));
            var flood = InsuranceCopilotScopeHelper.GetBoolArg(arguments, "flood")
                ?? (norm.Contains("thuy kich") || norm.Contains("ngap nuoc"));

            var phys = svc.CalculatePremium(InsuranceType.PhysicalDamage, sum, year, 12, seats, isCommercial, 500_000m, 0, flood, false, true);
            var tnds = svc.CalculatePremium(InsuranceType.CompulsoryTPL, sum, year, 12, seats, isCommercial);
            var totalCombo = phys.Premium + tnds.Premium;

            var rows = new List<IReadOnlyList<string>>
            {
                new[] { "Vật chất thân vỏ", $"{phys.SumInsured:N0} đ", $"{phys.RatePercent:0.##}%", $"{phys.Premium:N0} đ", phys.FormulaNote },
                new[] { "TNDS bắt buộc (NĐ 67/2023)", $"{tnds.SumInsured:N0} đ", "Biểu phí BTC", $"{tnds.Premium:N0} đ", tnds.FormulaNote },
                new[] { "Tổng combo cả năm (đã VAT)", $"{phys.SumInsured:N0} đ", "-", $"{totalCombo:N0} đ", flood ? "Có thủy kích + gara chính hãng" : "Tiêu chuẩn + gara chính hãng" }
            };

            await Task.CompletedTask;
            return new CopilotToolResult(
                Summary: $"Dự toán phí BH xe {seats} chỗ (giá trị {sum:N0} đ, SX {year}): Vật chất {phys.Premium:N0} đ ({phys.RatePercent:0.##}%) + TNDS {tnds.Premium:N0} đ = Tổng {totalCombo:N0} đ/năm.",
                Table: new CopilotTableData("Bảng tính phí Bảo hiểm Vật chất & TNDS", ["Loại hình", "STBH", "Tỷ lệ", "Phí BH", "Ghi chú"], rows),
                ExportLinks:
                [
                    new CopilotExportLink("Xuất Excel Bảo hiểm", "xlsx", "/api/v1/export/insurance.xlsx"),
                    new CopilotExportLink("In PDF Bảo hiểm", "pdf", "/api/v1/export/insurance.pdf")
                ]);
        }
    }
}

public sealed class ListExpiringPolicies30dTool(IServiceScopeFactory scopeFactory, IHttpContextAccessor? httpAccessor = null) : IVinaCopilotTool
{
    public string Name => "list_expiring_policies_30d";
    public string DisplayName => "Danh sách hợp đồng sắp tái tục 30 ngày";
    public string Description => "Liệt kê các hợp đồng bảo hiểm sắp hết hạn trong 30 ngày tới kèm phí tái tục dự kiến theo NCB.";
    public CopilotAccessMode AccessMode => CopilotAccessMode.ReadOnly;
    public IReadOnlyList<string> AllowedRoles => ["Tư vấn BH", "Giám định viên", "Admin"];
    public IReadOnlyList<string> VietnameseKeywords =>
    [
        "tai tuc", "sap het han", "30 ngay", "het han", "expiring",
        "renew", "danh sach tai tuc", "hop dong sap"
    ];
    public IReadOnlyList<VinaCopilotParameter> Parameters =>
    [
        new("query", "string", "Từ khóa biển số hoặc khách hàng", false)
    ];

    public async Task<CopilotToolResult> ExecuteAsync(
        IReadOnlyDictionary<string, object?> arguments,
        CopilotActorContext actor,
        CancellationToken ct = default)
    {
        var (scope, _) = InsuranceCopilotScopeHelper.CreateTenantScope(scopeFactory, httpAccessor, actor);
        using (scope)
        {
            var svc = scope.ServiceProvider.GetRequiredService<IInsuranceService>();
            var rawQ = InsuranceCopilotScopeHelper.GetArg(arguments, "query");
            var q = string.IsNullOrWhiteSpace(rawQ) ? null : InsuranceCopilotScopeHelper.ExtractPlate(rawQ);

            var renewals30 = await svc.GetRenewalsAsync("30", q);
            if (renewals30.Count == 0 && q is null)
            {
                renewals30 = await svc.GetRenewalsAsync("60", null);
            }

            var rows = renewals30.Take(10).Select(r => (IReadOnlyList<string>)
            [
                r.Code,
                r.CustomerName,
                r.VehiclePlate,
                r.InsurerName,
                r.EndDate.ToString("dd/MM/yyyy"),
                $"{r.DaysToExpiry} ngày",
                $"{r.SuggestedRenewalPremium:N0} đ"
            ]).ToList();

            return new CopilotToolResult(
                Summary: renewals30.Count == 0
                    ? "Hiện chưa có hợp đồng nào sắp hết hạn trong 30 ngày tới."
                    : $"Tìm thấy {renewals30.Count} hợp đồng cần chăm sóc tái tục (hiển thị tối đa 10 hợp đồng ưu tiên).",
                Table: new CopilotTableData("Hợp đồng sắp tái tục 30 ngày", ["Số HĐ", "Khách hàng", "Biển số", "Hãng BH", "Hết hạn", "Còn lại", "Phí tái tục DK"], rows),
                ExportLinks:
                [
                    new CopilotExportLink("Xuất Excel Tái tục", "xlsx", "/api/v1/renewals/export.xlsx"),
                    new CopilotExportLink("In PDF Tái tục", "pdf", "/api/v1/renewals/export.pdf")
                ]);
        }
    }
}

public sealed class CreatePolicyQuoteDraftTool(IServiceScopeFactory scopeFactory, IHttpContextAccessor? httpAccessor = null) : IVinaCopilotTool
{
    public string Name => "create_policy_quote_draft";
    public string DisplayName => "Tạo báo giá / đơn bảo hiểm mới";
    public string Description => "Tính phí và khởi tạo hợp đồng bảo hiểm ở trạng thái Báo giá (Quoted) sau khi xác nhận trên Confirm Card.";
    public CopilotAccessMode AccessMode => CopilotAccessMode.Mutating;
    public IReadOnlyList<string> AllowedRoles => ["Tư vấn BH", "Admin"];
    public IReadOnlyList<string> VietnameseKeywords =>
    [
        "tao bao gia", "cap don", "lap don bao hiem", "tao hop dong bao hiem",
        "create policy", "quote draft", "mua bao hiem"
    ];
    public IReadOnlyList<VinaCopilotParameter> Parameters =>
    [
        new("customerName", "string", "Tên khách hàng / chủ xe", true),
        new("phone", "string", "Số điện thoại", false),
        new("plate", "string", "Biển số xe", false),
        new("sumInsured", "number", "Số tiền bảo hiểm (VNĐ)", false),
        new("query", "string", "Yêu cầu gốc", false)
    ];

    public async Task<CopilotToolResult> ExecuteAsync(
        IReadOnlyDictionary<string, object?> arguments,
        CopilotActorContext actor,
        CancellationToken ct = default)
    {
        var (scope, _) = InsuranceCopilotScopeHelper.CreateTenantScope(scopeFactory, httpAccessor, actor);
        using (scope)
        {
            var svc = scope.ServiceProvider.GetRequiredService<IInsuranceService>();
            var entSvc = scope.ServiceProvider.GetRequiredService<IEnterpriseInsuranceService>();

            var queryText = InsuranceCopilotScopeHelper.GetArg(arguments, "query") ?? string.Empty;
            var customerName = InsuranceCopilotScopeHelper.GetArg(arguments, "customerName", "customer") ?? "Khách Bảo hiểm";
            var phone = InsuranceCopilotScopeHelper.GetArg(arguments, "phone") ?? "0904000111";
            var plate = InsuranceCopilotScopeHelper.GetArg(arguments, "plate")
                ?? InsuranceCopilotScopeHelper.ExtractPlate(queryText)
                ?? $"30K-{Random.Shared.Next(100, 999)}.{Random.Shared.Next(10, 99)}";
            var sum = InsuranceCopilotScopeHelper.GetDecimalArg(arguments, "sumInsured")
                ?? InsuranceCopilotScopeHelper.ParseVndOrDefault(queryText, 850_000_000m);

            var insurers = await svc.InsurersAsync(isActive: true);
            if (insurers.Count == 0) insurers = await svc.InsurersAsync();
            var chosen = insurers.FirstOrDefault(i => i.IsDefault) ?? insurers.FirstOrDefault()
                ?? throw new InvalidOperationException("Chưa có công ty bảo hiểm đối tác.");

            var calc = svc.CalculatePremium(InsuranceType.PhysicalDamage, sum, DateTime.Today.Year, 12, 5, false, 500_000m, 0, true, false, true);

            var (ok, msg, policyId, code) = await entSvc.ConvertQuoteToPolicyAsync(new QuoteConvertReq(
                InsurerId: chosen.Id,
                Type: (int)InsuranceType.PhysicalDamage,
                SumInsured: calc.SumInsured,
                Premium: calc.Premium,
                VehicleYear: DateTime.Today.Year,
                SeatCount: 5,
                IsCommercialUse: false,
                DeductibleAmount: 500_000m,
                NcbLevel: 0,
                IncludesFloodClause: true,
                IncludesTheftClause: false,
                IncludesGenuineGarage: true,
                CustomerName: customerName,
                CustomerPhone: phone,
                VehiclePlate: plate,
                VehicleModel: "Hyundai Tucson",
                LienholderBank: null,
                AutoUw: false,
                Note: $"Tạo từ InsuranceCopilot ({actor.UserId})"));

            if (!ok || !policyId.HasValue || string.IsNullOrWhiteSpace(code))
                throw new InvalidOperationException(msg);

            return new CopilotToolResult(
                Summary: $"Đã tạo đơn báo giá bảo hiểm {code} ({chosen.Name}) cho {customerName} · Biển số {plate} · STBH {calc.SumInsured:N0} đ · Phí {calc.Premium:N0} đ.",
                Table: new CopilotTableData("Đơn báo giá bảo hiểm vừa lập", ["Số HĐ", "Khách hàng", "Biển số", "Hãng BH", "STBH", "Phí BH"],
                [[code, customerName, plate, chosen.Name, $"{calc.SumInsured:N0} đ", $"{calc.Premium:N0} đ"]]),
                ExportLinks:
                [
                    new CopilotExportLink("In Giấy chứng nhận PDF", "pdf", $"/api/v1/export/policies/{policyId.Value}/certificate.pdf"),
                    new CopilotExportLink("Xuất Excel Bảo hiểm", "xlsx", "/api/v1/export/insurance.xlsx")
                ],
                EntityCode: code);
        }
    }
}

public sealed class OpenFnolClaimDraftTool(IServiceScopeFactory scopeFactory, IHttpContextAccessor? httpAccessor = null) : IVinaCopilotTool
{
    public string Name => "open_fnol_claim_draft";
    public string DisplayName => "Mở hồ sơ bồi thường (FNOL)";
    public string Description => "Tiếp nhận yêu cầu bồi thường tổn thất ban đầu (FNOL) cho hợp đồng đang hiệu lực (chỉ Giám định viên / Admin).";
    public CopilotAccessMode AccessMode => CopilotAccessMode.Mutating;
    public IReadOnlyList<string> AllowedRoles => ["Giám định viên", "Admin"];
    public IReadOnlyList<string> VietnameseKeywords =>
    [
        "boi thuong", "fnol", "mo ho so", "ton that", "tai nan", "va cham",
        "giam dinh", "open claim", "khai bao ton that"
    ];
    public IReadOnlyList<VinaCopilotParameter> Parameters =>
    [
        new("plate", "string", "Biển số xe hoặc mã hợp đồng", false),
        new("amount", "number", "Số tiền ước tính bồi thường (VNĐ)", false),
        new("description", "string", "Mô tả sự cố", false),
        new("query", "string", "Yêu cầu gốc", false)
    ];

    public async Task<CopilotToolResult> ExecuteAsync(
        IReadOnlyDictionary<string, object?> arguments,
        CopilotActorContext actor,
        CancellationToken ct = default)
    {
        var (scope, _) = InsuranceCopilotScopeHelper.CreateTenantScope(scopeFactory, httpAccessor, actor);
        using (scope)
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var svc = scope.ServiceProvider.GetRequiredService<IInsuranceService>();

            var queryText = InsuranceCopilotScopeHelper.GetArg(arguments, "query") ?? string.Empty;
            var plateHint = InsuranceCopilotScopeHelper.GetArg(arguments, "plate")
                ?? InsuranceCopilotScopeHelper.ExtractPlate(queryText);

            var activePolicies = await db.Policies.AsNoTracking()
                .Where(p => p.Status == PolicyStatus.Active && p.UnderwritingStatus == UnderwritingStatus.Approved)
                .OrderByDescending(p => p.Id)
                .ToListAsync(ct);

            var policy = !string.IsNullOrWhiteSpace(plateHint)
                ? activePolicies.FirstOrDefault(p =>
                    InsuranceService.NormalizePlate(p.VehiclePlate) == InsuranceService.NormalizePlate(plateHint) ||
                    p.Code.Equals(plateHint, StringComparison.OrdinalIgnoreCase))
                : activePolicies.FirstOrDefault();

            policy ??= activePolicies.FirstOrDefault()
                ?? throw new InvalidOperationException("Không tìm thấy hợp đồng bảo hiểm đang hiệu lực và đã duyệt UW để mở hồ sơ bồi thường.");

            var amount = InsuranceCopilotScopeHelper.GetDecimalArg(arguments, "amount")
                ?? InsuranceCopilotScopeHelper.ParseVndOrDefault(queryText, 12_500_000m);
            if (policy.SumInsured > 0 && amount > policy.SumInsured)
                amount = Math.Min(policy.SumInsured, 15_000_000m);

            var incidentDate = DateTime.Today < policy.StartDate.Date
                ? policy.StartDate.Date
                : (DateTime.Today > policy.EndDate.Date ? policy.EndDate.Date : DateTime.Today);

            // Ensure non-duplicate amount on same day
            while (await db.Claims.AnyAsync(c =>
                c.PolicyId == policy.Id && c.IncidentDate.Date == incidentDate && c.ClaimAmount == amount && c.Status != ClaimStatus.Rejected, ct))
            {
                amount += 100_000m;
            }

            var desc = InsuranceCopilotScopeHelper.GetArg(arguments, "description")
                ?? (string.IsNullOrWhiteSpace(queryText) ? "Tiếp nhận sự cố va chạm xe qua InsuranceCopilot" : queryText);

            var claimId = await svc.FileClaimAsync(policy.Id, incidentDate, desc, amount, "Gara Hyundai Giải Phóng");
            var created = await svc.GetClaimAsync(claimId);
            var claimCode = created?.Code ?? $"BT-{claimId}";

            return new CopilotToolResult(
                Summary: $"Đã mở hồ sơ bồi thường FNOL {claimCode} cho hợp đồng {policy.Code} (Biển số {policy.VehiclePlate}) · Số tiền đề nghị {amount:N0} đ.",
                Table: new CopilotTableData("Hồ sơ bồi thường FNOL vừa mở", ["Mã BT", "Số HĐ", "Biển số", "Số tiền ĐN", "Trạng thái"],
                [[claimCode, policy.Code, policy.VehiclePlate, $"{amount:N0} đ", "FNOL_Filed"]]),
                ExportLinks:
                [
                    new CopilotExportLink("In PDF Biên bản Giám định", "pdf", $"/api/v1/export/claims/{claimId}/assessment.pdf"),
                    new CopilotExportLink("In Giấy Bảo lãnh Gara", "pdf", $"/api/v1/export/claims/{claimId}/guarantee.pdf")
                ],
                EntityCode: claimCode);
        }
    }
}
