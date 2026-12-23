using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MiniInsurance.Data;
using MiniInsurance.Models;

namespace MiniInsurance.Services;

public record QuoteMatrixRowDto(
    int InsurerId,
    string InsurerCode,
    string InsurerName,
    decimal CommissionRatePct,
    decimal SumInsured,
    decimal NetPremium,
    decimal VatAmount,
    decimal MotorFundAmount,
    decimal RidersFee,
    decimal NcbDiscountPct,
    decimal DeductibleAmount,
    decimal EffectiveRatePct,
    decimal TotalPayable,
    string FormulaNote,
    bool IsRecommended);

public record QuoteMatrixReq(
    int Type = 1,
    string VehicleCategory = "SedanUnder6",
    string UsageType = "NonCommercial",
    int VehicleYear = 2026,
    int SeatCount = 5,
    decimal SumInsured = 850_000_000m,
    int TermMonths = 12,
    decimal DeductibleAmount = 500_000m,
    int NcbLevel = 0,
    bool Flood = false,
    bool Theft = false,
    bool GenuineGarage = false);

public record QuoteConvertReq(
    int InsurerId,
    int Type,
    decimal SumInsured,
    decimal Premium,
    int VehicleYear,
    int SeatCount,
    bool IsCommercialUse,
    decimal DeductibleAmount,
    int NcbLevel,
    bool IncludesFloodClause,
    bool IncludesTheftClause,
    bool IncludesGenuineGarage,
    string CustomerName,
    string? CustomerPhone,
    string VehiclePlate,
    string? VehicleModel,
    string? LienholderBank,
    bool AutoUw = false,
    string? Note = null);

public record EndorsementCreateReq(
    string EndorsementType,
    DateTime? EffectiveDate,
    string? NewPlate,
    string? NewCustomerName,
    decimal? NewSumInsured,
    string? NewLienholderBank,
    decimal? CustomDeltaPremium,
    bool AutoApprove = false,
    string? Note = null);

public record SubrogationReq(
    string SubrogationStatus,
    decimal SubrogationExpected,
    decimal SubrogationRecovered,
    decimal PenaltyDeductionAmount,
    string? RepairInvoiceNo,
    string? SubrogationNote);

public record BiColumnDto(string Key, string Label, string Align = "left");
public record BiKpiDto(string Label, string Value, string Sub, string Tone = "default");
public record BiChartPointDto(string Label, decimal Value, string Color);
public record BiReportPayloadDto(
    string ReportKey,
    string Title,
    string Subtitle,
    List<BiKpiDto> Kpis,
    List<BiColumnDto> Columns,
    List<Dictionary<string, object?>> Rows,
    List<BiChartPointDto> Chart);

public interface IEnterpriseInsuranceService
{
    Task<List<QuoteMatrixRowDto>> CalculateQuoteMatrixAsync(QuoteMatrixReq req);
    Task<(bool ok, string msg, int? policyId, string? code)> ConvertQuoteToPolicyAsync(QuoteConvertReq req);
    Task<object> LookupVehiclePoliciesAsync(string plateOrVin);

    Task<List<PolicyEndorsement>> GetEndorsementsAsync(int? policyId, string? status, string? q);
    Task<(bool ok, string msg, PolicyEndorsement? item)> CreateEndorsementAsync(int policyId, EndorsementCreateReq req);
    Task<(bool ok, string msg)> ApproveEndorsementAsync(int endorsementId, bool approve, string? by, string? note);

    Task<(bool ok, string msg)> VoidReceiptAsync(int receiptId, string? by, string? reason);
    Task<(bool ok, string msg)> UpdateClaimSubrogationAsync(int claimId, SubrogationReq req);

    Task<List<CommissionLedger>> GetCommissionLedgersAsync(int? insurerId, string? status, string? q);
    Task<int> SyncCommissionLedgersAsync();
    Task<(bool ok, string msg)> SettleCommissionLedgerAsync(int ledgerId);

    Task<List<InsurerBordereau>> GetBordereauxAsync(int? insurerId, string? status);
    Task<(bool ok, string msg, InsurerBordereau? item)> GenerateBordereauAsync(int insurerId, DateTime? from, DateTime? to, string? note);
    Task<(bool ok, string msg)> AdvanceBordereauAsync(int id, string nextStatus, string? refNo);

    Task<BiReportPayloadDto> BuildBiReportAsync(string reportKey, DateTime? from, DateTime? to, int? insurerId);
    Task<(bool ok, object result)> ProcessShowroomIssuanceAsync(string? idempotencyKey, JsonElement body);
    Task<(bool ok, object result)> ProcessGarageFnolAsync(string? idempotencyKey, JsonElement body);
    Task WriteAuditAsync(string entityName, string entityId, string action, string actorName, string actorRole, string summary);
}

public sealed class EnterpriseInsuranceService(AppDbContext db, IInsuranceService baseSvc) : IEnterpriseInsuranceService
{
    public async Task<List<QuoteMatrixRowDto>> CalculateQuoteMatrixAsync(QuoteMatrixReq req)
    {
        var insurers = await db.Insurers.AsNoTracking().Where(i => i.IsActive).OrderByDescending(i => i.IsDefault).ThenBy(i => i.Name).ToListAsync();
        if (insurers.Count == 0) insurers = await db.Insurers.AsNoTracking().OrderBy(i => i.Name).ToListAsync();

        var tariffs = await db.ProductTariffs.AsNoTracking().Where(t => t.IsActive).ToListAsync();
        var isCommercial = !string.Equals(req.UsageType, "NonCommercial", StringComparison.OrdinalIgnoreCase);
        var insType = (InsuranceType)req.Type;
        var baseline = baseSvc.CalculatePremium(
            insType, req.SumInsured, req.VehicleYear, req.TermMonths,
            req.SeatCount, isCommercial, req.DeductibleAmount, req.NcbLevel,
            req.Flood, req.ThiefFlagCompat(req.Theft), req.GenuineGarage);

        var rows = new List<QuoteMatrixRowDto>();
        foreach (var ins in insurers)
        {
            var matchedTariff = tariffs.FirstOrDefault(t => t.InsurerId == ins.Id && t.InsuranceType == insType);
            // Phân biệt cạnh tranh giữa các hãng BH trên Vật chất thân vỏ dựa trên biểu phí ưu đãi / commission tier
            decimal factor = 1.00m;
            if (insType == InsuranceType.PhysicalDamage)
            {
                if (matchedTariff != null && matchedTariff.BaseRatePct > 0)
                    factor = Math.Clamp(matchedTariff.BaseRatePct / 1.40m, 0.92m, 1.08m);
                else
                    factor = ins.Code switch
                    {
                        "BV" => 1.00m,
                        "PVI" => 0.98m,
                        "PTI" => 0.96m,
                        "MIC" => 0.97m,
                        "BIC" => 0.95m,
                        _ => 1.00m
                    };
            }

            var total = insType == InsuranceType.CompulsoryTPL
                ? baseline.Premium
                : Math.Round(baseline.Premium * factor, 0);
            var net = insType == InsuranceType.CompulsoryTPL
                ? baseline.NetPremiumBeforeVat
                : insType == InsuranceType.PassengerAccident
                    ? total
                    : Math.Round(total / 1.10m, 0);
            var vat = insType == InsuranceType.PassengerAccident ? 0m : Math.Max(0m, total - net);
            var ridersFee = baseline.RidersRatePct > 0
                ? Math.Round(req.SumInsured * (baseline.RidersRatePct / 100m), 0)
                : 0m;

            rows.Add(new QuoteMatrixRowDto(
                ins.Id, ins.Code, ins.Name, ins.CommissionRatePct,
                baseline.SumInsured, net, vat, baseline.MotorFundAmount, ridersFee,
                baseline.NcbDiscountPct, baseline.DeductibleAmount,
                Math.Round(baseline.RatePercent * factor, 3),
                total,
                matchedTariff != null ? $"{matchedTariff.ProductName} · {baseline.FormulaNote}" : baseline.FormulaNote,
                ins.IsDefault));
        }

        return rows.OrderBy(r => r.TotalPayable).ToList();
    }

    public async Task<(bool ok, string msg, int? policyId, string? code)> ConvertQuoteToPolicyAsync(QuoteConvertReq req)
    {
        if (string.IsNullOrWhiteSpace(req.CustomerName) || string.IsNullOrWhiteSpace(req.VehiclePlate))
            return (false, "Cần tên khách hàng và biển số xe.", null, null);
        if (req.InsurerId <= 0)
            return (false, "Cần chọn công ty bảo hiểm.", null, null);

        var id = await baseSvc.CreatePolicyAsync(new Policy
        {
            CustomerName = req.CustomerName.Trim(),
            CustomerPhone = req.CustomerPhone?.Trim(),
            VehiclePlate = req.VehiclePlate.Trim(),
            VehicleModel = req.VehicleModel?.Trim(),
            VehicleYear = req.VehicleYear > 1990 ? req.VehicleYear : DateTime.Today.Year,
            InsurerId = req.InsurerId,
            Type = (InsuranceType)req.Type,
            SumInsured = req.SumInsured,
            Premium = req.Premium,
            StartDate = DateTime.Today,
            EndDate = DateTime.Today.AddYears(1),
            IsCommercialUse = req.IsCommercialUse,
            SeatCount = req.SeatCount > 0 ? req.SeatCount : 5,
            DeductibleAmount = req.DeductibleAmount,
            NcbLevel = req.NcbLevel,
            IncludesFloodClause = req.IncludesFloodClause,
            IncludesTheftClause = req.IncludesTheftClause,
            IncludesGenuineGarage = req.IncludesGenuineGarage,
            LienholderBank = string.IsNullOrWhiteSpace(req.LienholderBank) ? null : req.LienholderBank.Trim(),
            ProductCategory = "Motor",
            Note = string.IsNullOrWhiteSpace(req.Note) ? "Tạo đơn từ Bảng so sánh Báo giá Đa hãng" : req.Note.Trim()
        });

        if (req.AutoUw && (InsuranceType)req.Type == InsuranceType.CompulsoryTPL)
            await baseSvc.UnderwriteAsync(id, true, "Auto-UW Báo giá", "TNDS bắt buộc NĐ 67/2023");

        var created = await baseSvc.GetPolicyAsync(id);
        await WriteAuditAsync("Policy", created!.Code, "QuoteConverted", "Sales/UW", "Advisor", $"Chuyển đổi báo giá thành hợp đồng {created.Code} ({created.VehiclePlate})");
        return (true, $"Đã tạo hợp đồng {created.Code} từ báo giá.", id, created.Code);
    }

    public async Task<object> LookupVehiclePoliciesAsync(string plateOrVin)
    {
        var norm = InsuranceService.NormalizePlate(plateOrVin);
        if (string.IsNullOrWhiteSpace(norm))
            return new { found = false, policies = Array.Empty<object>() };

        var vehicle = await db.Vehicles.FirstOrDefaultAsync(v =>
            v.NormalizedPlate == norm || (v.VinNumber != null && v.VinNumber.ToUpper() == norm));

        var allPolicies = await db.Policies.AsNoTracking().Include(p => p.Insurer).Include(p => p.Receipts).ToListAsync();
        var matching = allPolicies
            .Where(p => InsuranceService.NormalizePlate(p.VehiclePlate) == norm || (vehicle != null && InsuranceService.NormalizePlate(p.VehiclePlate) == vehicle.NormalizedPlate))
            .OrderBy(p => p.Status == PolicyStatus.Active ? 0 : 1)
            .ThenByDescending(p => p.EndDate)
            .ToList();

        var activePolicies = matching.Where(p => p.Status == PolicyStatus.Active).ToList();
        var lienBank = activePolicies.Select(p => p.LienholderBank).FirstOrDefault(b => !string.IsNullOrWhiteSpace(b));

        return new
        {
            found = vehicle != null || matching.Count > 0,
            normalizedQuery = norm,
            vehicle = vehicle == null ? null : new
            {
                vehicle.Id, vehicle.PlateNumber, vehicle.VinNumber, vehicle.Brand, vehicle.Model,
                vehicle.ManufactureYear, vehicle.VehicleCategory, vehicle.UsageType, vehicle.SeatCount,
                vehicle.EstimatedMarketValue, vehicle.CurrentNcbLevel, vehicle.IsElectricVehicle, vehicle.IsBlacklisted
            },
            hasActiveCoverage = activePolicies.Count > 0,
            lienholderBank = lienBank,
            lienholderWarning = string.IsNullOrWhiteSpace(lienBank)
                ? null
                : $"Xe đang thụ hưởng Ngân hàng {lienBank}. Yêu cầu Giải chấp hoặc bảo lãnh trả thẳng Gara khi chi trả bồi thường.",
            policies = matching.Select(p => new
            {
                p.Id, p.Code, p.CustomerName, p.CustomerPhone, p.VehiclePlate, p.VehicleModel,
                insurer = p.Insurer?.Name, insurerCode = p.Insurer?.Code,
                type = Ui.Type(p.Type), status = Ui.Status(p.Status).text,
                p.SumInsured, p.Premium, paid = p.Paid, p.DeductibleAmount,
                p.IncludesFloodClause, p.IncludesTheftClause, p.IncludesGenuineGarage,
                p.LienholderBank, startDate = p.StartDate.ToString("yyyy-MM-dd"), endDate = p.EndDate.ToString("yyyy-MM-dd"),
                p.DaysToExpiry
            }).ToList()
        };
    }

    public async Task<List<PolicyEndorsement>> GetEndorsementsAsync(int? policyId, string? status, string? q)
    {
        var query = db.PolicyEndorsements.AsNoTracking();
        if (policyId.HasValue && policyId.Value > 0) query = query.Where(e => e.PolicyId == policyId.Value);
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(e => e.Status == status.Trim());
        if (!string.IsNullOrWhiteSpace(q))
        {
            var kw = $"%{q.Trim()}%";
            query = query.Where(e => EF.Functions.Like(e.Code, kw) || EF.Functions.Like(e.AfterSummary, kw) || EF.Functions.Like(e.BeforeSummary, kw));
        }
        return await query.AsNoTracking().OrderByDescending(e => e.CreatedAt).ThenByDescending(e => e.Id).ToListAsync();
    }

    public async Task<(bool ok, string msg, PolicyEndorsement? item)> CreateEndorsementAsync(int policyId, EndorsementCreateReq req)
    {
        var pol = await db.Policies.FirstOrDefaultAsync(p => p.Id == policyId);
        if (pol == null) return (false, "Không tìm thấy hợp đồng bảo hiểm.", null);
        if (pol.Status == PolicyStatus.Cancelled) return (false, "Hợp đồng đã hủy — không thể lập sửa đổi bổ sung.", null);

        var eff = (req.EffectiveDate ?? DateTime.Today).Date;
        var totalDays = Math.Max(1, (pol.EndDate.Date - pol.StartDate.Date).Days);
        var remDays = Math.Clamp((pol.EndDate.Date - eff).Days, 0, totalDays);

        decimal delta = req.CustomDeltaPremium ?? 0m;
        string before;
        string after;
        switch (req.EndorsementType)
        {
            case "PlateNumberUpdate":
                if (string.IsNullOrWhiteSpace(req.NewPlate)) return (false, "Cần nhập biển số mới.", null);
                before = $"Biển số: {pol.VehiclePlate}";
                after = $"Biển số mới: {req.NewPlate.Trim()}";
                break;
            case "OwnershipTransfer":
                if (string.IsNullOrWhiteSpace(req.NewCustomerName)) return (false, "Cần nhập tên chủ xe mới.", null);
                before = $"Chủ xe: {pol.CustomerName}";
                after = $"Sang tên chủ mới: {req.NewCustomerName.Trim()}";
                break;
            case "LienholderUpdate":
                before = $"Thụ hưởng: {pol.LienholderBank ?? "Không"}";
                after = $"Thụ hưởng mới: {(string.IsNullOrWhiteSpace(req.NewLienholderBank) ? "Đã giải chấp / Chủ xe" : req.NewLienholderBank.Trim())}";
                break;
            default:
                var targetSum = req.NewSumInsured.GetValueOrDefault(pol.SumInsured);
                before = $"STBH: {pol.SumInsured:N0} đ · Phí năm: {pol.Premium:N0} đ";
                after = $"STBH mới: {targetSum:N0} đ";
                if (!req.CustomDeltaPremium.HasValue && targetSum != pol.SumInsured)
                {
                    var annualDelta = (targetSum - pol.SumInsured) * 0.0145m;
                    delta = Math.Round(annualDelta * (remDays / (decimal)totalDays), 0);
                }
                break;
        }

        var count = await db.PolicyEndorsements.AsNoTracking().CountAsync();
        var item = new PolicyEndorsement
        {
            PolicyId = policyId,
            Code = $"SDBS-{DateTime.Now:yyMM}-{count + 1:D3}",
            EndorsementType = string.IsNullOrWhiteSpace(req.EndorsementType) ? "PlateNumberUpdate" : req.EndorsementType.Trim(),
            EffectiveDate = eff,
            BeforeSummary = before,
            AfterSummary = after,
            NewPlate = req.NewPlate?.Trim(),
            NewCustomerName = req.NewCustomerName?.Trim(),
            NewSumInsured = req.NewSumInsured,
            NewLienholderBank = req.NewLienholderBank?.Trim(),
            DeltaPremium = delta,
            Status = req.AutoApprove ? "Issued" : "PendingUW",
            ApprovedBy = req.AutoApprove ? "Auto-SĐBS" : null,
            ApprovedAt = req.AutoApprove ? DateTime.Now : null,
            Note = req.Note?.Trim()
        };

        db.PolicyEndorsements.Add(item);
        if (req.AutoApprove)
            ApplyEndorsementToPolicy(pol, item);

        await db.SaveChangesAsync();
        await WriteAuditAsync("PolicyEndorsement", item.Code, "Created", "Underwriter", "Staff", $"Tạo phụ lục SĐBS {item.Code} cho {pol.Code}");
        return (true, $"Đã tạo phụ lục SĐBS {item.Code}.", item);
    }

    public async Task<(bool ok, string msg)> ApproveEndorsementAsync(int endorsementId, bool approve, string? by, string? note)
    {
        var item = await db.PolicyEndorsements.FirstOrDefaultAsync(e => e.Id == endorsementId);
        if (item == null) return (false, "Không tìm thấy phụ lục SĐBS.");
        if (item.Status is "Issued" or "Rejected") return (false, "Phụ lục SĐBS đã được xử lý trước đó.");

        var actor = string.IsNullOrWhiteSpace(by) ? "Thẩm định viên" : by.Trim();
        item.ApprovedBy = actor;
        item.ApprovedAt = DateTime.Now;
        if (!string.IsNullOrWhiteSpace(note)) item.Note = note.Trim();

        if (!approve)
        {
            item.Status = "Rejected";
            await db.SaveChangesAsync();
            await WriteAuditAsync("PolicyEndorsement", item.Code, "Rejected", actor, "Underwriter", $"Từ chối SĐBS {item.Code}");
            return (true, $"Đã từ chối phụ lục SĐBS {item.Code}.");
        }

        var pol = await db.Policies.FirstOrDefaultAsync(p => p.Id == item.PolicyId);
        if (pol != null)
            ApplyEndorsementToPolicy(pol, item);

        item.Status = "Issued";
        await db.SaveChangesAsync();
        await WriteAuditAsync("PolicyEndorsement", item.Code, "Issued", actor, "Underwriter", $"Phê duyệt & phát hành SĐBS {item.Code}");
        return (true, $"Đã duyệt & phát hành phụ lục SĐBS {item.Code}.");
    }

    private static void ApplyEndorsementToPolicy(Policy pol, PolicyEndorsement item)
    {
        if (!string.IsNullOrWhiteSpace(item.NewPlate)) pol.VehiclePlate = item.NewPlate;
        if (!string.IsNullOrWhiteSpace(item.NewCustomerName)) pol.CustomerName = item.NewCustomerName;
        if (item.EndorsementType == "LienholderUpdate") pol.LienholderBank = string.IsNullOrWhiteSpace(item.NewLienholderBank) ? null : item.NewLienholderBank;
        if (item.NewSumInsured.HasValue && item.NewSumInsured.Value > 0) pol.SumInsured = item.NewSumInsured.Value;
        if (item.DeltaPremium != 0)
        {
            pol.Premium = Math.Max(0m, pol.Premium + item.DeltaPremium);
            pol.NetPremiumBeforeVat = Math.Round(pol.Premium / 1.1m, 0);
            pol.VatAmount = pol.Premium - pol.NetPremiumBeforeVat;
        }
    }

    public async Task<(bool ok, string msg)> VoidReceiptAsync(int receiptId, string? by, string? reason)
    {
        var rc = await db.Receipts
            .Include(r => r.Policy)
            .ThenInclude(p => p!.Receipts)
            .FirstOrDefaultAsync(r => r.Id == receiptId);
        if (rc == null) return (false, "Không tìm thấy biên nhận thu phí.");
        if (rc.IsVoided) return (false, "Biên nhận đã được hủy/đảo trước đó.");
        if (rc.Amount <= 0) return (false, "Không thể đảo bút toán hoàn phí.");

        rc.IsVoided = true;
        rc.VoidedBy = string.IsNullOrWhiteSpace(by) ? "Kế toán trưởng" : by.Trim();
        rc.VoidedAt = DateTime.Now;
        rc.VoidReason = string.IsNullOrWhiteSpace(reason) ? "Hủy nhập sai số tiền/phương thức" : reason.Trim();

        if (rc.Policy != null && rc.Policy.Status == PolicyStatus.Active && rc.Policy.Paid < rc.Policy.Premium)
        {
            rc.Policy.Status = PolicyStatus.Quoted;
        }

        // Ghi bút toán thu hồi hoa hồng nếu đã hạch toán
        var comm = await db.CommissionLedgers.FirstOrDefaultAsync(c => c.PolicyId == rc.PolicyId && c.Status != "ClawedBack");
        if (comm != null)
        {
            comm.ClawbackAmount += comm.GrossCommissionAmount;
            comm.Status = "ClawedBack";
            comm.Note = $"Thu hồi do Void biên nhận #{rc.Id}: {rc.VoidReason}";
        }

        await db.SaveChangesAsync();
        await WriteAuditAsync("Receipt", rc.Id.ToString(), "VoidReceipt", rc.VoidedBy, "Finance", $"Đảo biên nhận {rc.Amount:N0}đ của HĐ {rc.Policy?.Code}: {rc.VoidReason}");
        return (true, $"Đã hủy/đảo biên nhận #{rc.Id} ({rc.Amount:N0} ₫).");
    }

    public async Task<(bool ok, string msg)> UpdateClaimSubrogationAsync(int claimId, SubrogationReq req)
    {
        var c = await db.Claims.Include(x => x.Policy).FirstOrDefaultAsync(x => x.Id == claimId);
        if (c == null) return (false, "Không tìm thấy hồ sơ bồi thường.");

        c.SubrogationStatus = string.IsNullOrWhiteSpace(req.SubrogationStatus) ? "None" : req.SubrogationStatus.Trim();
        c.SubrogationExpected = Math.Max(0m, req.SubrogationExpected);
        c.SubrogationRecovered = Math.Max(0m, req.SubrogationRecovered);
        c.SubrogationNote = req.SubrogationNote?.Trim();
        if (!string.IsNullOrWhiteSpace(req.RepairInvoiceNo)) c.RepairInvoiceNo = req.RepairInvoiceNo.Trim();

        if (req.PenaltyDeductionAmount >= 0 && req.PenaltyDeductionAmount != c.PenaltyDeductionAmount)
        {
            var delta = req.PenaltyDeductionAmount - c.PenaltyDeductionAmount;
            c.PenaltyDeductionAmount = req.PenaltyDeductionAmount;
            if (c.Status is ClaimStatus.GarageEstimate or ClaimStatus.LossSurvey or ClaimStatus.FNOL_Filed && c.NetApprovedAmount.HasValue)
            {
                c.NetApprovedAmount = Math.Max(0m, c.NetApprovedAmount.Value - delta);
                c.AssessedAmount = c.NetApprovedAmount;
            }
        }

        await db.SaveChangesAsync();
        await WriteAuditAsync("Claim", c.Code, "SubrogationUpdated", "ClaimsAdjuster", "Claims", $"Cập nhật Thế quyền ({c.SubrogationStatus}) & Hóa đơn Gara {c.RepairInvoiceNo}");
        return (true, $"Đã cập nhật thông tin Thế quyền & Hóa đơn xưởng cho {c.Code}.");
    }

    public async Task<List<CommissionLedger>> GetCommissionLedgersAsync(int? insurerId, string? status, string? q)
    {
        var query = db.CommissionLedgers.AsNoTracking();
        if (insurerId.HasValue && insurerId.Value > 0) query = query.Where(c => c.InsurerId == insurerId.Value);
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(c => c.Status == status.Trim());
        if (!string.IsNullOrWhiteSpace(q))
        {
            var kw = $"%{q.Trim()}%";
            query = query.Where(c => EF.Functions.Like(c.Code, kw) || (c.Note != null && EF.Functions.Like(c.Note, kw)));
        }
        return await query.AsNoTracking().OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.Id).ToListAsync();
    }

    public async Task<int> SyncCommissionLedgersAsync()
    {
        var policies = await db.Policies.AsNoTracking().Include(p => p.Insurer).Include(p => p.Receipts).Where(p => p.Status == PolicyStatus.Active || p.Status == PolicyStatus.Expired).ToListAsync();
        var existingPolicyIds = (await db.CommissionLedgers.Select(c => c.PolicyId).ToListAsync()).ToHashSet();
        var count = await db.CommissionLedgers.AsNoTracking().CountAsync();
        var added = 0;
        foreach (var p in policies)
        {
            if (existingPolicyIds.Contains(p.Id)) continue;
            var netBase = p.NetPremiumBeforeVat > 0 ? p.NetPremiumBeforeVat : Math.Round(p.Premium / 1.1m, 0);
            var rate = Math.Min(20m, p.Insurer?.CommissionRatePct ?? 15m);
            var gross = Math.Round(netBase * (rate / 100m), 0);
            var share = Math.Round(gross * InsuranceService.AgentShareRate, 0);
            count++;
            db.CommissionLedgers.Add(new CommissionLedger
            {
                PolicyId = p.Id,
                ReceiptId = p.Receipts.FirstOrDefault(r => !r.IsVoided && r.Amount > 0)?.Id,
                InsurerId = p.InsurerId,
                AgentId = p.AgentId,
                Code = $"HH-{DateTime.Now:yyMM}-{count:D4}",
                NetPremiumBase = netBase,
                GrossCommissionAmount = gross,
                AgentShareAmount = share,
                ClawbackAmount = 0m,
                Status = p.Paid >= p.Premium ? "Payable" : "Accrued",
                Note = $"Hạch toán tự động {rate}% (TT67/2023) cho {p.Code}"
            });
            added++;
        }
        if (added > 0) await db.SaveChangesAsync();
        return added;
    }

    public async Task<(bool ok, string msg)> SettleCommissionLedgerAsync(int ledgerId)
    {
        var l = await db.CommissionLedgers.FirstOrDefaultAsync(x => x.Id == ledgerId);
        if (l == null) return (false, "Không tìm thấy bút toán hoa hồng.");
        if (l.Status == "ClawedBack") return (false, "Bút toán đã thu hồi Clawback — không thể quyết toán.");
        // Đổi trạng thái có điều kiện ngay trong CSDL: hai người bấm cùng lúc thì chỉ một người thành công.
        var changed = await db.CommissionLedgers.Where(x => x.Id == ledgerId && x.Status != "Settled" && x.Status != "ClawedBack")
            .ExecuteUpdateAsync(u => u.SetProperty(x => x.Status, "Settled"));
        if (changed == 0) return (false, $"Bút toán hoa hồng {l.Code} đã quyết toán rồi.");
        await db.Entry(l).ReloadAsync();
        await WriteAuditAsync("CommissionLedger", l.Code, "Settled", "Kế toán", "Finance", $"Quyết toán hoa hồng {l.Code}: {l.GrossCommissionAmount:N0}đ");
        return (true, $"Đã quyết toán bút toán hoa hồng {l.Code}.");
    }

    public async Task<List<InsurerBordereau>> GetBordereauxAsync(int? insurerId, string? status)
    {
        var query = db.InsurerBordereaux.AsNoTracking();
        if (insurerId.HasValue && insurerId.Value > 0) query = query.Where(b => b.InsurerId == insurerId.Value);
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(b => b.Status == status.Trim());
        return await query.AsNoTracking().OrderByDescending(b => b.CreatedAt).ThenByDescending(b => b.Id).ToListAsync();
    }

    public async Task<(bool ok, string msg, InsurerBordereau? item)> GenerateBordereauAsync(int insurerId, DateTime? from, DateTime? to, string? note)
    {
        var ins = await db.Insurers.FirstOrDefaultAsync(i => i.Id == insurerId);
        if (ins == null) return (false, "Không tìm thấy công ty bảo hiểm.", null);

        var f = (from ?? DateTime.Today.AddDays(-30)).Date;
        var t = (to ?? DateTime.Today).Date;
        var pols = await db.Policies.AsNoTracking().Include(p => p.Receipts)
            .Where(p => p.InsurerId == insurerId && p.Status != PolicyStatus.Cancelled)
            .ToListAsync();

        var totalCollected = pols.Sum(p => p.Receipts.Where(r => !r.IsVoided && r.Amount > 0 && r.PaidAt.Date >= f && r.PaidAt.Date <= t).Sum(r => r.Amount));
        if (totalCollected <= 0) totalCollected = pols.Sum(p => p.Paid);
        var netBase = Math.Round(totalCollected / 1.1m, 0);
        var retained = Math.Round(netBase * (Math.Min(20m, ins.CommissionRatePct) / 100m), 0);
        var netPayable = Math.Max(0m, totalCollected - retained);

        var idx = await db.InsurerBordereaux.AsNoTracking().CountAsync() + 1;
        var item = new InsurerBordereau
        {
            InsurerId = ins.Id,
            Code = $"BDX-{ins.Code}-{DateTime.Now:yyMM}-{idx:D2}",
            PeriodFrom = f,
            PeriodTo = t,
            PolicyCount = pols.Count(p => p.Paid > 0),
            TotalCollected = totalCollected,
            RetainedCommission = retained,
            NetPayableToInsurer = netPayable,
            Status = "Draft",
            Note = string.IsNullOrWhiteSpace(note) ? $"Bảng kê nộp phí {ins.Name} kỳ {f:dd/MM}-{t:dd/MM}" : note.Trim()
        };
        db.InsurerBordereaux.Add(item);
        await db.SaveChangesAsync();
        await WriteAuditAsync("InsurerBordereau", item.Code, "Generated", "Kế toán", "Finance", $"Tạo bảng kê đối soát {item.Code} phải trả {netPayable:N0}đ");
        return (true, $"Đã tạo bảng kê đối soát {item.Code} (Net phải trả Hãng: {netPayable:N0} ₫).", item);
    }

    public async Task<(bool ok, string msg)> AdvanceBordereauAsync(int id, string nextStatus, string? refNo)
    {
        var item = await db.InsurerBordereaux.FirstOrDefaultAsync(b => b.Id == id);
        if (item == null) return (false, "Không tìm thấy bảng kê Bordereau.");
        item.Status = nextStatus;
        if (nextStatus == "Remitted")
        {
            item.RemittedAt = DateTime.Now;
            item.RemittedRefNo = string.IsNullOrWhiteSpace(refNo) ? $"UNC-BDX-{DateTime.Now:yyMMddHHmm}" : refNo.Trim();
            var ledgers = await db.CommissionLedgers.Where(l => l.InsurerId == item.InsurerId && l.Status == "Payable").ToListAsync();
            foreach (var l in ledgers) { l.Status = "Settled"; l.BordereauId = item.Id; }
        }
        await db.SaveChangesAsync();
        await WriteAuditAsync("InsurerBordereau", item.Code, nextStatus, "Kế toán", "Finance", $"Chuyển trạng thái {item.Code} -> {nextStatus}");
        return (true, $"Đã chuyển bảng kê {item.Code} sang {nextStatus}.");
    }

    public async Task<BiReportPayloadDto> BuildBiReportAsync(string reportKey, DateTime? from, DateTime? to, int? insurerId)
    {
        var key = reportKey.Trim().ToLowerInvariant();
        var summary = await baseSvc.GetCommissionLossRatioReportAsync(from, to, insurerId);
        var policies = await db.Policies.AsNoTracking().Include(p => p.Insurer).Include(p => p.Receipts).Include(p => p.Claims).ToListAsync();
        if (insurerId.HasValue && insurerId.Value > 0) policies = policies.Where(p => p.InsurerId == insurerId.Value).ToList();
        var claims = policies.SelectMany(p => p.Claims).ToList();
        var today = DateTime.Today;

        return key switch
        {
            "premium-revenue" => new BiReportPayloadDto(
                key,
                "1. Báo cáo Doanh thu Phí Bảo hiểm & Tỷ lệ Thực thu",
                "GWP, Net Written Premium, Earned Premium (pro-rata) & Collection Rate",
                [
                    new("Phí gộp (GWP)", $"{summary.Gwp:N0} ₫", $"Tổng HĐ: {summary.TotalPolicies}"),
                    new("Thực thu (Collected)", $"{summary.CollectedPremium:N0} ₫", $"Tỷ lệ thu: {(summary.Gwp > 0 ? Math.Round(summary.CollectedPremium * 100m / summary.Gwp, 1) : 0)}%"),
                    new("Earned Premium", $"{summary.EarnedPremium:N0} ₫", "Phân bổ theo thời gian hiệu lực"),
                    new("Hoàn phí hủy đơn", $"{summary.RefundedAmount:N0} ₫", "Short-rate 80%", "warn")
                ],
                [new("code", "Mã hãng"), new("name", "Hãng BH"), new("policies", "Số HĐ", "right"), new("gwp", "GWP (VNĐ)", "right"), new("collected", "Thực thu (VNĐ)", "right"), new("earned", "Earned Premium", "right"), new("rate", "Tỷ lệ thu %", "right")],
                summary.ByInsurer.Select(b => new Dictionary<string, object?>
                {
                    ["code"] = b.Code,
                    ["name"] = b.Name,
                    ["policies"] = b.PolicyCount,
                    ["gwp"] = b.Gwp,
                    ["collected"] = b.CollectedPremium,
                    ["earned"] = b.EarnedPremium,
                    ["rate"] = b.Gwp > 0 ? Math.Round(b.CollectedPremium * 100m / b.Gwp, 1) : 0m
                }).ToList(),
                summary.ByInsurer.Select(b => new BiChartPointDto(b.Code, Math.Round(b.Gwp / 1_000_000m, 1), "#0f766e")).ToList()),

            "loss-ratio" => new BiReportPayloadDto(
                key,
                "2. Báo cáo Tỷ lệ Bồi thường (Loss Ratio) & Tần suất / Độ lớn Tổn thất",
                "Incurred Claims / Earned Premium, Frequency %, Average Severity — Ngưỡng đỏ > 65%",
                [
                    new("Loss Ratio danh mục", $"{summary.PortfolioLossRatioPct:0.0}%", summary.PortfolioLossRatioPct > 65m ? "Vượt ngưỡng 65%" : "Trong ngưỡng an toàn", summary.PortfolioLossRatioPct > 65m ? "err" : "ok"),
                    new("Tổng BT phát sinh", $"{summary.IncurredClaims:N0} ₫", $"Đã chi trả: {summary.PaidClaims:N0} ₫"),
                    new("Tần suất BT (Frequency)", $"{(policies.Count > 0 ? Math.Round(claims.Count(c => c.Status != ClaimStatus.Rejected) * 100m / policies.Count, 1) : 0)}%", "Số vụ hợp lệ / Tổng HĐ"),
                    new("Độ lớn TB (Severity)", $"{(claims.Any(c => c.Status != ClaimStatus.Rejected) ? Math.Round(summary.IncurredClaims / Math.Max(1, claims.Count(c => c.Status != ClaimStatus.Rejected)), 0) : 0):N0} ₫", "Bình quân/vụ bồi thường")
                ],
                [new("type", "Loại hình BH"), new("policies", "Số HĐ", "right"), new("gwp", "GWP", "right"), new("earned", "Earned Premium", "right"), new("incurred", "Incurred Claims", "right"), new("lr", "Loss Ratio %", "right")],
                summary.ByType.Select(t => new Dictionary<string, object?>
                {
                    ["type"] = t.TypeText, ["policies"] = t.PolicyCount, ["gwp"] = t.Gwp,
                    ["earned"] = t.EarnedPremium, ["incurred"] = t.IncurredClaims, ["lr"] = t.LossRatioPct
                }).ToList(),
                summary.ByInsurer.Select(b => new BiChartPointDto(b.Code, b.LossRatioPct, b.HighLossAlert ? "#dc2626" : "#0f766e")).ToList()),

            "commissions" => BuildCommissionsBiReport(summary, await db.CommissionLedgers.AsNoTracking().OrderByDescending(c => c.CreatedAt).ToListAsync()),

            "aging-bordereaux" => BuildAgingBordereauxBiReport(policies, await db.InsurerBordereaux.AsNoTracking().OrderByDescending(b => b.CreatedAt).ToListAsync(), await db.Insurers.AsNoTracking().ToListAsync()),

            "renewals" => BuildRenewalsBiReport(policies, await db.RenewalTasks.AsNoTracking().ToListAsync(), today),

            "claims-sla" => BuildClaimsSlaBiReport(claims),

            "exceptions" => BuildExceptionsBiReport(policies, claims, await db.AuditLogs.AsNoTracking().OrderByDescending(a => a.CreatedAt).Take(25).ToListAsync()),

            _ => BuildRegulatoryTt67BiReport(policies, summary)
        };
    }

    private static BiReportPayloadDto BuildCommissionsBiReport(CommissionLossRatioReportDto summary, List<CommissionLedger> ledgers)
    {
        var clawbackTotal = ledgers.Sum(l => l.ClawbackAmount);
        var settledTotal = ledgers.Where(l => l.Status == "Settled").Sum(l => l.GrossCommissionAmount);
        return new BiReportPayloadDto(
            "commissions",
            "3. Báo cáo Hoa hồng Môi giới (TT67/2023) & Thu hồi Clawback",
            "Kiểm soát trần luật TT67/2023/TT-BTC (<= 20%), chia sẻ TVV 40% & Clawback",
            [
                new("Hoa hồng Gộp (Gross)", $"{summary.GrossCommission:N0} ₫", $"Trần TT67 <= {summary.Tt67CapMaxPct:0}%"),
                new("Chi TVV / Showroom", $"{summary.AgentShareCommission:N0} ₫", "40% chia sẻ mạng lưới"),
                new("Thu hồi Clawback", $"{clawbackTotal:N0} ₫", "Từ hủy đơn / Void biên nhận", clawbackTotal > 0 ? "warn" : "ok"),
                new("Đã quyết toán", $"{settledTotal:N0} ₫", $"Tổng bút toán sổ cái: {ledgers.Count}")
            ],
            [new("code", "Mã bút toán"), new("policyId", "HĐ ID", "right"), new("netBase", "Phí thuần", "right"), new("gross", "HH Gộp", "right"), new("share", "Chi TVV", "right"), new("clawback", "Clawback", "right"), new("status", "Trạng thái")],
            ledgers.Select(l => new Dictionary<string, object?>
            {
                ["code"] = l.Code, ["policyId"] = l.PolicyId, ["netBase"] = l.NetPremiumBase,
                ["gross"] = l.GrossCommissionAmount, ["share"] = l.AgentShareAmount,
                ["clawback"] = l.ClawbackAmount, ["status"] = l.Status
            }).ToList(),
            summary.ByInsurer.Select(b => new BiChartPointDto(b.Code, Math.Round(b.NetBrokerageMargin / 1_000_000m, 2), "#0284c7")).ToList());
    }

    private static BiReportPayloadDto BuildAgingBordereauxBiReport(List<Policy> policies, List<InsurerBordereau> bordereaux, List<Insurer> insurers)
    {
        var insMap = insurers.ToDictionary(i => i.Id, i => i.Name);
        var arRows = policies
            .Where(p => p.Status != PolicyStatus.Cancelled && p.Premium - p.Paid > 0)
            .Select(p =>
            {
                var unpaid = p.Premium - p.Paid;
                var ageDays = Math.Max(0, (DateTime.Today - p.StartDate.Date).Days);
                var bucket = ageDays <= 7 ? "0-7 ngày" : ageDays <= 15 ? "8-15 ngày" : ageDays <= 30 ? "16-30 ngày" : "> 30 ngày quá hạn";
                return new { p.Code, p.CustomerName, Insurer = p.Insurer?.Name ?? "—", Unpaid = unpaid, AgeDays = ageDays, Bucket = bucket };
            })
            .ToList();
        var totalAr = arRows.Sum(x => x.Unpaid);
        var totalAp = bordereaux.Where(b => b.Status != "Remitted").Sum(b => b.NetPayableToInsurer);

        return new BiReportPayloadDto(
            "aging-bordereaux",
            "4. Báo cáo Tuổi nợ Phải thu (AR) & Công nợ Phải trả Hãng BH (AP Bordereaux)",
            "Phân nhóm tuổi nợ 0-7 / 8-15 / 16-30 / >30 ngày & Bảng kê nộp phí ròng",
            [
                new("Phải thu Khách hàng (AR)", $"{totalAr:N0} ₫", $"{arRows.Count} đơn chưa thu đủ phí"),
                new("Phải trả Hãng BH (AP ròng)", $"{totalAp:N0} ₫", $"{bordereaux.Count(b => b.Status != "Remitted")} bảng kê chưa chuyển"),
                new("Đã chuyển Hãng BH", $"{bordereaux.Where(b => b.Status == "Remitted").Sum(b => b.NetPayableToInsurer):N0} ₫", "Đã đối soát UNC"),
                new("Bảng kê Bordereaux", bordereaux.Count.ToString(), "Tổng kỳ đối soát")
            ],
            [new("code", "Mã Chứng từ"), new("partner", "Khách hàng / Hãng BH"), new("bucket", "Nhóm tuổi nợ / Kỳ"), new("amount", "Giá trị (VNĐ)", "right"), new("status", "Trạng thái")],
            arRows.Select(r => new Dictionary<string, object?>
            {
                ["code"] = r.Code, ["partner"] = $"{r.CustomerName} ({r.Insurer})", ["bucket"] = $"AR {r.Bucket}",
                ["amount"] = r.Unpaid, ["status"] = r.AgeDays > 30 ? "Quá hạn" : "Đang thu"
            })
            .Concat(bordereaux.Select(b => new Dictionary<string, object?>
            {
                ["code"] = b.Code, ["partner"] = insMap.GetValueOrDefault(b.InsurerId, $"Hãng #{b.InsurerId}"),
                ["bucket"] = $"AP {b.PeriodFrom:dd/MM}-{b.PeriodTo:dd/MM}", ["amount"] = b.NetPayableToInsurer, ["status"] = b.Status
            })).ToList(),
            [
                new("0-7N", arRows.Where(x => x.AgeDays <= 7).Sum(x => x.Unpaid) / 1_000_000m, "#059669"),
                new("8-15N", arRows.Where(x => x.AgeDays is > 7 and <= 15).Sum(x => x.Unpaid) / 1_000_000m, "#0284c7"),
                new("16-30N", arRows.Where(x => x.AgeDays is > 15 and <= 30).Sum(x => x.Unpaid) / 1_000_000m, "#d97706"),
                new(">30N", arRows.Where(x => x.AgeDays > 30).Sum(x => x.Unpaid) / 1_000_000m, "#dc2626")
            ]);
    }

    private static BiReportPayloadDto BuildRenewalsBiReport(List<Policy> policies, List<RenewalTask> tasks, DateTime today)
    {
        var pool = policies.Where(p => p.EndDate.Date <= today.AddDays(60) && p.Status != PolicyStatus.Cancelled).ToList();
        var renewed = policies.Count(p => p.ParentPolicyId.HasValue && p.Status != PolicyStatus.Cancelled);
        var contacted = pool.Count(p => p.RenewalContactCount > 0 || !string.IsNullOrWhiteSpace(p.RenewalOutcome));
        var retentionPct = pool.Count > 0 ? Math.Round(renewed * 100m / pool.Count, 1) : 0m;

        return new BiReportPayloadDto(
            "renewals",
            "5. Báo cáo Phễu Tái tục & Tỷ lệ Giữ chân Khách hàng",
            "Theo dõi 5 giai đoạn phễu (T-45 -> T-30 -> T-15 -> T-7 -> Won) & điểm NCB",
            [
                new("Pool đến hạn (<=60N)", pool.Count.ToString(), "Tổng hợp đồng cần tái tục"),
                new("Đã liên hệ", contacted.ToString(), $"Tỷ lệ chạm: {(pool.Count > 0 ? Math.Round(contacted * 100m / pool.Count, 1) : 0)}%"),
                new("Đã tái tục nối tiếp", renewed.ToString(), $"Retention Rate: {retentionPct}%", "ok"),
                new("Task phễu đang theo dõi", tasks.Count.ToString(), "Cảnh báo T-45 / T-30 / T-7")
            ],
            [new("code", "Mã HĐ"), new("customer", "Khách hàng"), new("plate", "Biển số"), new("endDate", "Hết hạn"), new("days", "Còn lại (N)", "right"), new("stage", "Giai đoạn / Kết quả"), new("premium", "Phí cũ (VNĐ)", "right")],
            pool.OrderBy(p => p.DaysToExpiry).Select(p => new Dictionary<string, object?>
            {
                ["code"] = p.Code, ["customer"] = p.CustomerName, ["plate"] = p.VehiclePlate,
                ["endDate"] = p.EndDate.ToString("dd/MM/yyyy"), ["days"] = p.DaysToExpiry,
                ["stage"] = p.RenewalOutcome ?? (p.DaysToExpiry <= 7 ? "Urgent_T7" : p.DaysToExpiry <= 30 ? "Contacted_T30" : "Scheduled_T45"),
                ["premium"] = p.Premium
            }).ToList(),
            [
                new("Pool <=60N", pool.Count, "#0284c7"),
                new("Quá hạn", pool.Count(p => p.DaysToExpiry < 0), "#dc2626"),
                new("Khẩn <=7N", pool.Count(p => p.DaysToExpiry is >= 0 and <= 7), "#d97706"),
                new("Đã liên hệ", contacted, "#0f766e"),
                new("Đã tái tục", renewed, "#059669")
            ]);
    }

    private static BiReportPayloadDto BuildClaimsSlaBiReport(List<Claim> claims)
    {
        var slaRows = claims.Select(c =>
        {
            var assignMins = c.SurveyAssignedAt.HasValue ? Math.Round((c.SurveyAssignedAt.Value - c.CreatedAt).TotalMinutes, 0) : 0;
            var surveyHrs = c.SurveyCompletedAt.HasValue && c.SurveyAssignedAt.HasValue ? Math.Round((c.SurveyCompletedAt.Value - c.SurveyAssignedAt.Value).TotalHours, 1) : 0;
            var settleDays = Math.Round(((c.PaidAt ?? c.AssessedAt ?? DateTime.Now) - c.CreatedAt).TotalDays, 1);
            var proposed = c.EstimatedTotalAmount ?? c.ClaimAmount;
            var approved = c.NetApprovedAmount ?? c.AssessedAmount ?? 0m;
            var variance = proposed > 0 ? Math.Round((proposed - approved) * 100m / proposed, 1) : 0m;
            var breached = settleDays > 5.0 && c.Status is not ClaimStatus.Paid and not ClaimStatus.Rejected;
            return new { c.Code, c.GarageName, c.SurveyorName, AssignMins = assignMins, SurveyHrs = surveyHrs, SettleDays = settleDays, Variance = variance, Breached = breached, Status = Ui.Claim(c.Status).text };
        }).ToList();

        var onTime = slaRows.Count(x => !x.Breached);
        var avgSettle = slaRows.Count > 0 ? Math.Round(slaRows.Average(x => x.SettleDays), 1) : 0;
        var avgVar = slaRows.Count > 0 ? Math.Round(slaRows.Average(x => x.Variance), 1) : 0;

        return new BiReportPayloadDto(
            "claims-sla",
            "6. Báo cáo SLA Giám định Bồi thường & Hiệu suất Gara",
            "Chuẩn SLA: Phân công <= 30 phút · Giám định <= 24 giờ · Chi trả <= 5 ngày",
            [
                new("Đúng hạn SLA", $"{(slaRows.Count > 0 ? Math.Round(onTime * 100m / slaRows.Count, 1) : 100)}%", $"{onTime}/{slaRows.Count} hồ sơ đạt chuẩn", "ok"),
                new("Thời gian xử lý TB", $"{avgSettle} ngày", "Mục tiêu <= 5.0 ngày"),
                new("Chênh lệch Gara TB", $"{avgVar}%", "(Đề xuất - Duyệt ròng) / Đề xuất"),
                new("Hồ sơ có nguy cơ trễ", slaRows.Count(x => x.Breached).ToString(), "Cần đôn đốc xưởng / GĐV", slaRows.Any(x => x.Breached) ? "err" : "ok")
            ],
            [new("code", "Mã BT"), new("garage", "Xưởng / Gara"), new("surveyor", "GĐV"), new("assignMins", "Phân công (p)", "right"), new("surveyHrs", "Giám định (h)", "right"), new("settleDays", "Xử lý (N)", "right"), new("variance", "Chênh BG %", "right"), new("status", "Trạng thái")],
            slaRows.Select(r => new Dictionary<string, object?>
            {
                ["code"] = r.Code, ["garage"] = r.GarageName ?? "—", ["surveyor"] = r.SurveyorName ?? "—",
                ["assignMins"] = r.AssignMins, ["surveyHrs"] = r.SurveyHrs, ["settleDays"] = r.SettleDays,
                ["variance"] = r.Variance, ["status"] = r.Status
            }).ToList(),
            slaRows.Take(8).Select(r => new BiChartPointDto(r.Code[^3..], (decimal)r.SettleDays, r.Breached ? "#dc2626" : "#0f766e")).ToList());
    }

    private static BiReportPayloadDto BuildExceptionsBiReport(List<Policy> policies, List<Claim> claims, List<AuditLog> logs)
    {
        var polMap = policies.ToDictionary(p => p.Id);
        var scored = claims.Select(c =>
        {
            polMap.TryGetValue(c.PolicyId, out var p);
            int score = 0;
            var reasons = new List<string>();
            if (p != null && (c.IncidentDate.Date - p.StartDate.Date).TotalDays <= 15) { score += 30; reasons.Add("Sự cố <= 15 ngày sau cấp đơn (+30)"); }
            if (p != null && claims.Count(x => x.PolicyId == p.Id) >= 2) { score += 25; reasons.Add("Nhiều BT cùng xe (+25)"); }
            if (p != null && (p.EndDate.Date - c.IncidentDate.Date).TotalDays <= 7 && c.ClaimAmount > 20_000_000m) { score += 20; reasons.Add("Cận hết hạn & >20tr (+20)"); }
            if (p != null && p.SumInsured > 0 && c.ClaimAmount > p.SumInsured * 0.50m) { score += 15; reasons.Add("Yêu cầu > 50% STBH (+15)"); }
            return new { c.Code, Plate = p?.VehiclePlate ?? "—", Customer = p?.CustomerName ?? "—", c.ClaimAmount, RiskScore = score, Reasons = reasons.Count > 0 ? string.Join("; ", reasons) : "Bình thường" };
        }).OrderByDescending(x => x.RiskScore).ToList();

        return new BiReportPayloadDto(
            "exceptions",
            "7. Báo cáo Kiểm toán Ngoại lệ & Chấm điểm Rủi ro Gian lận (Fraud Watch)",
            "RiskScore 0-100 tự động + Nhật ký AuditLogs các thao tác nhạy cảm",
            [
                new("Hồ sơ Risk >= 50đ", scored.Count(x => x.RiskScore >= 50).ToString(), "Cần kiểm tra hiện trường chéo", scored.Any(x => x.RiskScore >= 50) ? "err" : "ok"),
                new("Risk Trung bình (25-49đ)", scored.Count(x => x.RiskScore is >= 25 and < 50).ToString(), "Theo dõi bổ sung chứng từ"),
                new("Nhật ký AuditLogs", logs.Count.ToString(), "Ghi vết bất biến toàn hệ thống"),
                new("Thao tác Void / L2 gần đây", logs.Count(l => l.Action.Contains("Void") || l.Action.Contains("Payout")).ToString(), "Kiểm soát 4-eyes")
            ],
            [new("code", "Mã BT / Entity"), new("subject", "Biển số / Chủ xe"), new("score", "RiskScore", "right"), new("amount", "Giá trị (VNĐ)", "right"), new("detail", "Cảnh báo / Nhật ký Audit")],
            scored.Select(s => new Dictionary<string, object?>
            {
                ["code"] = s.Code, ["subject"] = $"{s.Plate} — {s.Customer}", ["score"] = s.RiskScore,
                ["amount"] = s.ClaimAmount, ["detail"] = s.Reasons
            })
            .Concat(logs.Take(8).Select(l => new Dictionary<string, object?>
            {
                ["code"] = $"{l.EntityName}:{l.EntityId}", ["subject"] = $"{l.ActorName} ({l.Action})",
                ["score"] = 0, ["amount"] = 0m, ["detail"] = l.Summary
            })).ToList(),
            scored.Take(8).Select(s => new BiChartPointDto(s.Code[^3..], (decimal)s.RiskScore, s.RiskScore >= 50 ? "#dc2626" : s.RiskScore >= 25 ? "#d97706" : "#059669")).ToList());
    }

    private static BiReportPayloadDto BuildRegulatoryTt67BiReport(List<Policy> policies, CommissionLossRatioReportDto summary)
    {
        var active = policies.Where(p => p.Status is PolicyStatus.Active or PolicyStatus.Expired).ToList();
        var totalFund = active.Sum(p => p.MotorFundAmount);
        var einvoiceCount = active.SelectMany(p => p.Receipts).Count(r => !r.IsVoided && (!string.IsNullOrWhiteSpace(r.EinvoiceNo) || r.Amount > 0));
        return new BiReportPayloadDto(
            "regulatory-tt67",
            "8. Báo cáo Nghiệp vụ Định kỳ Thông tư 67/2023/TT-BTC & Đối soát TT78",
            "Sổ theo dõi khai thác đại lý, 1% Quỹ BHXCG (NĐ 67/2023) & Hóa đơn điện tử TT78 2.1.0",
            [
                new("HĐ Khai thác trong kỳ", active.Count.ToString(), $"TNDS: {active.Count(p => p.Type == InsuranceType.CompulsoryTPL)} · VCX: {active.Count(p => p.Type == InsuranceType.PhysicalDamage)}"),
                new("Quỹ BHXCG (1% TNDS)", $"{totalFund:N0} ₫", "NĐ 67/2023/NĐ-CP"),
                new("Hoa hồng Đại lý TT67", $"{summary.GrossCommission:N0} ₫", $"Tuân thủ trần <= {summary.Tt67CapMaxPct:0}%"),
                new("Biên nhận sẵn sàng TT78 XML", einvoiceCount.ToString(), "Chuẩn 2.1.0 + XAdES-BES")
            ],
            [new("type", "Nghiệp vụ BT"), new("count", "Số đơn", "right"), new("netPrem", "Phí gốc chưa VAT", "right"), new("vat", "Thuế VAT 10%", "right"), new("fund", "Quỹ BHXCG 1%", "right"), new("total", "Tổng phí TT", "right")],
            Enum.GetValues<InsuranceType>().Select(t =>
            {
                var grp = active.Where(p => p.Type == t).ToList();
                return new Dictionary<string, object?>
                {
                    ["type"] = Ui.Type(t), ["count"] = grp.Count,
                    ["netPrem"] = grp.Sum(p => p.NetPremiumBeforeVat),
                    ["vat"] = grp.Sum(p => p.VatAmount),
                    ["fund"] = grp.Sum(p => p.MotorFundAmount),
                    ["total"] = grp.Sum(p => p.Premium)
                };
            }).ToList(),
            summary.ByType.Select(t => new BiChartPointDto(t.TypeText.Split(' ')[0], Math.Round(t.Gwp / 1_000_000m, 1), "#0f766e")).ToList());
    }

    public async Task<(bool ok, object result)> ProcessShowroomIssuanceAsync(string? idempotencyKey, JsonElement body)
    {
        if (body.ValueKind != JsonValueKind.Object) return (false, new { error = "Dữ liệu gửi lên phải là một đối tượng JSON." });
        var idemKey = string.IsNullOrWhiteSpace(idempotencyKey) ? $"SHOWROOM-{Guid.NewGuid():N}" : idempotencyKey.Trim();
        var existing = await db.IntegrationOutboxes.FirstOrDefaultAsync(o => o.TargetApp == "MiniShowroom" && o.IdempotencyKey == idemKey);
        if (existing != null && !string.IsNullOrWhiteSpace(existing.ResponseJson))
        {
            return (true, JsonSerializer.Deserialize<object>(existing.ResponseJson)!);
        }

        string plate = body.TryGetProperty("plate", out var pl) ? pl.GetString() ?? "" : "";
        if (string.IsNullOrWhiteSpace(plate)) return (false, new { error = "Cần biển số xe (plate)." });

        string custName = body.TryGetProperty("customerName", out var cn) ? cn.GetString() ?? "Khách mua xe mới" : "Khách mua xe mới";
        string? phone = body.TryGetProperty("customerPhone", out var cp) ? cp.GetString() : null;
        string? model = body.TryGetProperty("vehicleModel", out var vm) ? vm.GetString() : "Hyundai Car";
        string? lienBank = body.TryGetProperty("lienholderBank", out var lb) ? lb.GetString() : null;
        decimal sumInsured = body.TryGetProperty("sumInsured", out var si) && si.ValueKind == JsonValueKind.Number ? si.GetDecimal() : 850_000_000m;
        int seats = body.TryGetProperty("seatCount", out var sc) && sc.ValueKind == JsonValueKind.Number ? sc.GetInt32() : 5;
        bool includePhysical = body.TryGetProperty("includePhysicalDamage", out var pd) && pd.ValueKind == JsonValueKind.True;

        var insurers = await baseSvc.InsurersAsync(isActive: true);
        var ins = insurers.FirstOrDefault(i => i.IsDefault) ?? insurers.FirstOrDefault();
        if (ins == null) return (false, new { error = "Chưa có hãng bảo hiểm hoạt động." });

        var tplCalc = baseSvc.CalculatePremium(InsuranceType.CompulsoryTPL, 150_000_000m, DateTime.Today.Year, 12, seats, false);
        var tplId = await baseSvc.CreatePolicyAsync(new Policy
        {
            CustomerName = custName, CustomerPhone = phone, VehiclePlate = plate, VehicleModel = model,
            InsurerId = ins.Id, Type = InsuranceType.CompulsoryTPL, SumInsured = 150_000_000m,
            Premium = tplCalc.Premium, SeatCount = seats, LienholderBank = lienBank, Note = "Cấp tự động từ MiniShowroom (Idempotent)"
        });
        await baseSvc.UnderwriteAsync(tplId, true, "Auto-UW Showroom", "Đạt chuẩn xe mới NĐ 67/2023");
        await baseSvc.AddReceiptAsync(tplId, tplCalc.Premium, "Chuyển khoản Showroom");
        var createdTpl = await baseSvc.GetPolicyAsync(tplId);

        int? physId = null;
        string? physCode = null;
        if (includePhysical && sumInsured > 0)
        {
            var physCalc = baseSvc.CalculatePremium(InsuranceType.PhysicalDamage, sumInsured, DateTime.Today.Year, 12, seats, false);
            physId = await baseSvc.CreatePolicyAsync(new Policy
            {
                CustomerName = custName, CustomerPhone = phone, VehiclePlate = plate, VehicleModel = model,
                InsurerId = ins.Id, Type = InsuranceType.PhysicalDamage, SumInsured = sumInsured,
                Premium = physCalc.Premium, SeatCount = seats, LienholderBank = lienBank, Note = "Gói Vật chất xe mới từ MiniShowroom"
            });
            await baseSvc.UnderwriteAsync(physId.Value, true, "Auto-UW Showroom", "Xe mới chính hãng");
            physCode = (await baseSvc.GetPolicyAsync(physId.Value))?.Code;
        }

        var responseObj = new
        {
            ok = true,
            idempotencyKey = idemKey,
            insurer = ins.Name,
            tplPolicyId = tplId,
            tplCode = createdTpl!.Code,
            qrToken = createdTpl.CertificateQrToken,
            physicalPolicyId = physId,
            physicalCode = physCode,
            verifyUrl = $"/api/public/verify-cert?code={createdTpl.Code}&token={createdTpl.CertificateQrToken}"
        };

        db.IntegrationOutboxes.Add(new IntegrationOutbox
        {
            TargetApp = "MiniShowroom",
            EventType = "ShowroomIssuance",
            IdempotencyKey = idemKey,
            PayloadJson = body.GetRawText(),
            ResponseJson = JsonSerializer.Serialize(responseObj),
            Status = "Processed"
        });
        await db.SaveChangesAsync();
        await WriteAuditAsync("Integration", createdTpl.Code, "ShowroomIssuance", "MiniShowroom", "Integration", $"Cấp đơn tự động {createdTpl.Code} ({plate})");
        return (true, responseObj);
    }

    public async Task<(bool ok, object result)> ProcessGarageFnolAsync(string? idempotencyKey, JsonElement body)
    {
        if (body.ValueKind != JsonValueKind.Object) return (false, new { error = "Dữ liệu gửi lên phải là một đối tượng JSON." });
        if (!string.IsNullOrWhiteSpace(idempotencyKey))
        {
            var trimmedKey = idempotencyKey.Trim();
            var existing = await db.IntegrationOutboxes.FirstOrDefaultAsync(o => o.TargetApp == "MiniService" && o.IdempotencyKey == trimmedKey);
            if (existing != null && !string.IsNullOrWhiteSpace(existing.ResponseJson))
            {
                return (true, JsonSerializer.Deserialize<object>(existing.ResponseJson)!);
            }
        }

        var plate = body.TryGetProperty("plate", out var pl) ? pl.GetString() ?? "" : "";
        var desc = body.TryGetProperty("description", out var ds) ? ds.GetString() ?? "Sửa chữa va chạm tại xưởng" : "Sửa chữa va chạm tại xưởng";
        var garageName = body.TryGetProperty("garageName", out var gn) ? gn.GetString() ?? "MiniService Cầu Giấy" : "MiniService Cầu Giấy";
        var amount = body.TryGetProperty("amount", out var am) && am.ValueKind == JsonValueKind.Number ? am.GetDecimal() : 8_000_000m;

        var policies = await baseSvc.GetPoliciesByPlateAsync(plate);
        var pol = policies.FirstOrDefault(p => p.Status == PolicyStatus.Active && p.Type == InsuranceType.PhysicalDamage)
                  ?? policies.FirstOrDefault(p => p.Status == PolicyStatus.Active);
        if (pol == null) return (false, new { error = "Xe không có hợp đồng bảo hiểm đang hiệu lực." });

        var claimId = await baseSvc.FileClaimAsync(pol.Id, DateTime.Today, desc, amount, garageName);
        var claim = await baseSvc.GetClaimAsync(claimId);
        var idemKey = string.IsNullOrWhiteSpace(idempotencyKey) ? $"GARAGE-{claim!.Code}" : idempotencyKey.Trim();
        var responseObj = new { ok = true, claimId, code = claim!.Code, policyCode = pol.Code, garageName, lienholderBank = pol.LienholderBank };

        db.IntegrationOutboxes.Add(new IntegrationOutbox
        {
            TargetApp = "MiniService",
            EventType = "GarageFnol",
            IdempotencyKey = idemKey,
            PayloadJson = body.GetRawText(),
            ResponseJson = JsonSerializer.Serialize(responseObj),
            Status = "Processed"
        });
        await db.SaveChangesAsync();
        return (true, responseObj);
    }

    public async Task WriteAuditAsync(string entityName, string entityId, string action, string actorName, string actorRole, string summary)
    {
        db.AuditLogs.Add(new AuditLog
        {
            EntityName = entityName,
            EntityId = entityId,
            Action = action,
            ActorName = actorName,
            ActorRole = actorRole,
            Summary = summary
        });
        await db.SaveChangesAsync();
    }
}

internal static class QuoteReqCompatExtensions
{
    public static bool ThiefFlagCompat(this QuoteMatrixReq r, bool val) => val;
}
