using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using MiniInsurance.Data;
using MiniInsurance.Models;

namespace MiniInsurance.Services;

public record InsDash(
    int Active,
    int ExpiringSoon,
    int OpenClaims,
    decimal PremiumMonth,
    int Policies,
    List<(InsuranceType Type, int Count)> ByType,
    int Expiring60Days = 0,
    int PendingUw = 0,
    int MotorCount = 0,
    int CargoCount = 0);

public record PremiumCalcResult(
    decimal SumInsured,
    decimal Premium,
    decimal RatePercent,
    int TermMonths,
    string FormulaNote,
    decimal NetPremiumBeforeVat = 0m,
    decimal VatAmount = 0m,
    decimal MotorFundAmount = 0m,
    decimal NcbDiscountPct = 0m,
    decimal RidersRatePct = 0m,
    decimal DeductibleAmount = 500_000m,
    int SeatCount = 5,
    bool IsCommercial = false);

public record CancelPreviewDto(
    int PolicyId,
    string PolicyCode,
    PolicyStatus Status,
    decimal PaidAmount,
    bool HasClaims,
    int ClaimCount,
    int TotalDays,
    int RemainingDays,
    decimal ShortRateFactorPct,
    decimal RefundAmount,
    bool CanRefund,
    string Message);

public record RenewalItemDto(
    int PolicyId,
    string Code,
    string CustomerName,
    string? CustomerPhone,
    string VehiclePlate,
    string? VehicleModel,
    int VehicleYear,
    string InsurerName,
    int InsurerId,
    string TypeText,
    int Type,
    decimal SumInsured,
    decimal Premium,
    DateTime EndDate,
    int DaysToExpiry,
    string UrgencyTier,
    string UrgencyBadgeCss,
    int ClaimCount,
    int NcbLevel,
    decimal NcbDiscountPct,
    decimal SuggestedRenewalPremium,
    bool AlreadyRenewed,
    int? RenewedPolicyId,
    int RenewalContactCount,
    DateTime? LastRenewalContactAt,
    string? LastRenewalContactNote,
    string? RenewalOutcome,
    string ProductCategory);

public record ClaimEstimateLineInput(
    string ItemType,
    string PartName,
    int Quantity,
    decimal ProposedAmount,
    decimal ApprovedAmount,
    decimal DepreciationPct,
    string? Note);

public record InsurerBiRowDto(
    int InsurerId,
    string Code,
    string Name,
    decimal CommissionRatePct,
    bool Tt67Compliant,
    int PolicyCount,
    int ActiveCount,
    decimal Gwp,
    decimal CollectedPremium,
    decimal EarnedPremium,
    int ClaimCount,
    decimal IncurredClaims,
    decimal PaidClaims,
    decimal LossRatioPct,
    bool HighLossAlert,
    decimal GrossCommission,
    decimal AgentShareCommission,
    decimal NetBrokerageMargin);

public record TypeBiRowDto(
    int Type,
    string TypeText,
    int PolicyCount,
    decimal Gwp,
    decimal EarnedPremium,
    decimal IncurredClaims,
    decimal LossRatioPct);

public record HighRiskPolicyAlertDto(
    int PolicyId,
    string Code,
    string CustomerName,
    string VehiclePlate,
    string InsurerName,
    decimal Premium,
    decimal ClaimAmount,
    decimal LossRatioPct,
    string Note);

public record CommissionLossRatioReportDto(
    DateTime? FromDate,
    DateTime? ToDate,
    int TotalPolicies,
    int ActivePolicies,
    decimal Gwp,
    decimal CollectedPremium,
    decimal RefundedAmount,
    decimal EarnedPremium,
    decimal IncurredClaims,
    decimal PaidClaims,
    decimal PortfolioLossRatioPct,
    int HighLossAlertCount,
    decimal GrossCommission,
    decimal AgentShareCommission,
    decimal NetBrokerageMargin,
    decimal Tt67CapMaxPct,
    decimal RenewalRetentionPct,
    decimal ClaimsSlaOnTimePct,
    double AvgSettlementDays,
    List<InsurerBiRowDto> ByInsurer,
    List<TypeBiRowDto> ByType,
    List<HighRiskPolicyAlertDto> HighRiskAlerts);

public interface IInsuranceService
{
    Task<List<Insurer>> InsurersAsync(string? q = null, bool? isActive = null);
    Task<int> CreateInsurerAsync(Insurer i);
    Task<(bool ok, string msg)> UpdateInsurerAsync(int id, Insurer input);
    Task<(bool ok, string msg)> DeleteInsurerAsync(int id);

    Task<List<Policy>> PoliciesAsync(PolicyStatus? status, string? q, string? category = null);
    Task<Policy?> GetPolicyAsync(int id);
    Task<Policy?> GetByPlateAsync(string plate);
    Task<List<Policy>> GetPoliciesByPlateAsync(string plate);

    PremiumCalcResult CalculatePremium(
        InsuranceType type,
        decimal sumInsured,
        int vehicleYear,
        int termMonths = 12,
        int seatCount = 5,
        bool isCommercial = false,
        decimal deductible = 500_000m,
        int ncbLevel = 0,
        bool flood = false,
        bool theft = false,
        bool genuineGarage = false);

    Task<int> CreatePolicyAsync(Policy p);
    Task<(bool ok, string msg)> UpdatePolicyAsync(int id, Policy input);
    Task<(bool ok, string msg)> DeletePolicyAsync(int id);
    Task<(bool ok, string msg)> UnderwriteAsync(int policyId, bool approve, string? by, string? note);
    Task<(bool ok, string msg)> AddReceiptAsync(int policyId, decimal amount, string method, string? referenceNo = null);
    Task<CancelPreviewDto?> CancelPreviewAsync(int id, DateTime? cancelDate = null);
    Task<(bool ok, string msg, decimal refundAmount)> CancelPolicyAsync(int id, string? reason = null, DateTime? cancelDate = null);
    Task<int> RunExpirySweepAsync();

    Task<List<RenewalItemDto>> GetRenewalsAsync(string? window = "all", string? q = null);
    Task<(bool ok, string msg, int? newPolicyId)> RenewPolicyAsync(int sourcePolicyId, int? insurerId, DateTime? startDate, DateTime? endDate, decimal? sumInsured, decimal? premium, bool autoApproveUw, string? note);
    Task<(bool ok, string msg)> LogRenewalContactAsync(int policyId, string? note, string? outcome);

    Task<List<Claim>> ClaimsAsync(ClaimStatus? status, string? q);
    Task<Claim?> GetClaimAsync(int id);
    Task<int> FileClaimAsync(int policyId, DateTime incidentDate, string desc, decimal amount, string? garageName = null);
    Task<(bool ok, string msg)> UpdateClaimAsync(int claimId, DateTime? incidentDate, string? desc, decimal? amount, string? garageName);
    Task<(bool ok, string msg)> DeleteClaimAsync(int claimId);
    Task<(bool ok, string msg)> SubmitLossSurveyAsync(int claimId, string surveyorName, string? garageName, string? surveyNote, bool photosChecked);
    Task<(bool ok, string msg, decimal netApprovedAmount)> SubmitGarageEstimateAsync(int claimId, string? garageName, List<ClaimEstimateLineInput> items, decimal depreciationPct, decimal faultRatioPct, decimal deductibleApplied, string? note);
    Task<(bool ok, string msg)> AssessClaimAsync(int claimId, bool approve, decimal? assessedAmount, string? note, string? by, bool approveL2 = false);
    Task<(bool ok, string msg)> PayoutClaimAsync(int claimId, string? refNo, string? payeeType = null, string? payeeName = null, bool lienholderReleased = false, string? lienholderReleaseRef = null);
    Task<(bool ok, string msg)> SetClaimStatusAsync(int claimId, ClaimStatus st);

    Task<InsDash> DashboardAsync();
    Task<CommissionLossRatioReportDto> GetCommissionLossRatioReportAsync(DateTime? from = null, DateTime? to = null, int? insurerId = null);
}

public class InsuranceService(AppDbContext db) : IInsuranceService
{
    public const decimal Tt67MaxCommissionPct = 20.0m;
    public const decimal L1ClaimApprovalLimit = 30_000_000m;
    public const decimal AgentShareRate = 0.40m; // 40% hoa hồng chi đại lý/tư vấn viên, 60% biên môi giới ròng

    private static readonly ConcurrentDictionary<string, SemaphoreSlim> CodeLocks = new();

    private async Task<string> NextCodeAsync(string prefix, string periodKey, int digits)
    {
        var lockKey = $"{prefix}:{periodKey}";
        var gate = CodeLocks.GetOrAdd(lockKey, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync();
        try
        {
            var seq = await db.CodeSequences.FirstOrDefaultAsync(x => x.Prefix == prefix && x.PeriodKey == periodKey);
            if (seq == null)
            {
                var pattern = $"{prefix}{periodKey}-";
                var maxExisting = 0;
                if (prefix == "HDBH")
                {
                    var codes = await db.Policies.Where(p => p.Code.StartsWith(pattern)).Select(p => p.Code).ToListAsync();
                    maxExisting = MaxSuffix(codes, pattern);
                    if (maxExisting == 0) maxExisting = await db.Policies.AsNoTracking().CountAsync();
                }
                else
                {
                    var codes = await db.Claims.Where(c => c.Code.StartsWith(pattern)).Select(c => c.Code).ToListAsync();
                    maxExisting = MaxSuffix(codes, pattern);
                    if (maxExisting == 0) maxExisting = await db.Claims.AsNoTracking().CountAsync();
                }
                seq = new CodeSequence { Prefix = prefix, PeriodKey = periodKey, NextVal = maxExisting + 1 };
                db.CodeSequences.Add(seq);
                await db.SaveChangesAsync();
            }

            string candidate;
            while (true)
            {
                var n = seq.NextVal;
                seq.NextVal = n + 1;
                candidate = $"{prefix}{periodKey}-{n.ToString($"D{digits}")}";
                var exists = prefix == "HDBH"
                    ? await db.Policies.AnyAsync(p => p.Code == candidate)
                    : await db.Claims.AnyAsync(c => c.Code == candidate);
                if (!exists) break;
            }
            await db.SaveChangesAsync();
            return candidate;
        }
        finally
        {
            gate.Release();
        }
    }

    private static int MaxSuffix(IEnumerable<string> codes, string prefix)
    {
        var max = 0;
        foreach (var c in codes)
        {
            if (c.Length > prefix.Length && int.TryParse(c[prefix.Length..], out var v) && v > max)
                max = v;
        }
        return max;
    }

    public static string NormalizePlate(string? plate) =>
        string.IsNullOrWhiteSpace(plate)
            ? ""
            : plate.Trim().Replace("-", "").Replace(".", "").Replace(" ", "").ToUpperInvariant();

    public async Task<List<Insurer>> InsurersAsync(string? q = null, bool? isActive = null)
    {
        var query = db.Insurers.AsNoTracking();
        if (isActive.HasValue) query = query.Where(i => i.IsActive == isActive.Value);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var kw = $"%{q.Trim()}%";
            query = query.Where(i => EF.Functions.Like(i.Code, kw) || EF.Functions.Like(i.Name, kw) || (i.TaxCode != null && EF.Functions.Like(i.TaxCode, kw)));
        }
        return await query.AsNoTracking().OrderByDescending(i => i.IsDefault).ThenBy(i => i.Name).ToListAsync();
    }

    public async Task<int> CreateInsurerAsync(Insurer i)
    {
        if (string.IsNullOrWhiteSpace(i.Name)) throw new InvalidOperationException("Cần tên công ty bảo hiểm.");
        if (string.IsNullOrWhiteSpace(i.Code)) i.Code = $"BH{await db.Insurers.CountAsync() + 1:D2}";
        i.Code = i.Code.Trim().ToUpperInvariant();
        if (await db.Insurers.AnyAsync(x => x.Code == i.Code))
            throw new InvalidOperationException($"Mã đối tác '{i.Code}' đã tồn tại.");
        if (i.CommissionRatePct < 0 || i.CommissionRatePct > Tt67MaxCommissionPct)
            throw new InvalidOperationException($"Tỷ lệ hoa hồng phải trong khoảng 0% - {Tt67MaxCommissionPct}% theo trần TT67/2023/TT-BTC.");

        if (i.IsDefault)
        {
            var others = await db.Insurers.Where(x => x.IsDefault).ToListAsync();
            foreach (var o in others) o.IsDefault = false;
        }
        i.UpdatedAt = DateTime.Now;
        db.Insurers.Add(i);
        await db.SaveChangesAsync();
        return i.Id;
    }

    public async Task<(bool ok, string msg)> UpdateInsurerAsync(int id, Insurer input)
    {
        var cur = await db.Insurers.FirstOrDefaultAsync(x => x.Id == id);
        if (cur == null) return (false, "Không tìm thấy công ty bảo hiểm.");
        if (string.IsNullOrWhiteSpace(input.Name)) return (false, "Cần tên công ty bảo hiểm.");

        var code = string.IsNullOrWhiteSpace(input.Code) ? cur.Code : input.Code.Trim().ToUpperInvariant();
        if (!string.Equals(code, cur.Code, StringComparison.OrdinalIgnoreCase) &&
            await db.Insurers.AnyAsync(x => x.Id != id && x.Code == code))
            return (false, $"Mã đối tác '{code}' đã được sử dụng.");

        if (input.CommissionRatePct < 0 || input.CommissionRatePct > Tt67MaxCommissionPct)
            return (false, $"Tỷ lệ hoa hồng vượt trần TT67/2023 ({Tt67MaxCommissionPct}%).");

        if (input.IsDefault && !cur.IsDefault)
        {
            var others = await db.Insurers.Where(x => x.Id != id && x.IsDefault).ToListAsync();
            foreach (var o in others) o.IsDefault = false;
        }

        cur.Code = code;
        cur.Name = input.Name.Trim();
        cur.Hotline = input.Hotline?.Trim();
        cur.TaxCode = input.TaxCode?.Trim();
        cur.ClaimsHotline = input.ClaimsHotline?.Trim();
        cur.CommissionRatePct = input.CommissionRatePct;
        cur.IsDefault = input.IsDefault;
        cur.IsActive = input.IsActive;
        cur.UpdatedAt = DateTime.Now;

        await db.SaveChangesAsync();
        return (true, $"Đã cập nhật đối tác {cur.Name}.");
    }

    public async Task<(bool ok, string msg)> DeleteInsurerAsync(int id)
    {
        var cur = await db.Insurers.FirstOrDefaultAsync(x => x.Id == id);
        if (cur == null) return (false, "Không tìm thấy công ty bảo hiểm.");
        var usedCount = await db.Policies.AsNoTracking().CountAsync(p => p.InsurerId == id);
        if (usedCount > 0)
            return (false, $"Không thể xóa đối tác đã có {usedCount} hợp đồng liên kết. Hãy tắt trạng thái Hoạt động thay thế.");

        db.Insurers.Remove(cur);
        await db.SaveChangesAsync();
        return (true, $"Đã xóa đối tác {cur.Name}.");
    }

    public async Task<int> RunExpirySweepAsync()
    {
        var today = DateTime.Today;
        var stale = await db.Policies.Where(p => p.Status == PolicyStatus.Active && p.EndDate < today).ToListAsync();
        if (stale.Count > 0)
        {
            foreach (var p in stale) p.Status = PolicyStatus.Expired;
            await db.SaveChangesAsync();
        }
        return stale.Count;
    }

    public async Task<List<Policy>> PoliciesAsync(PolicyStatus? status, string? q, string? category = null)
    {
        // KHÔNG ghi DB trong GET request!
        var query = db.Policies.AsNoTracking().Include(p => p.Insurer).Include(p => p.Receipts).AsQueryable();
        if (status.HasValue) query = query.Where(p => p.Status == status.Value);
        if (!string.IsNullOrWhiteSpace(category) && !string.Equals(category, "all", StringComparison.OrdinalIgnoreCase))
            query = query.Where(p => p.ProductCategory == category.Trim());
        if (!string.IsNullOrWhiteSpace(q))
        {
            var kw = $"%{q.Trim()}%";
            query = query.Where(p => EF.Functions.Like(p.Code, kw) || EF.Functions.Like(p.VehiclePlate, kw) || EF.Functions.Like(p.CustomerName, kw));
        }
        var list = await query.AsNoTracking().ToListAsync();
        return list.OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id).ToList();
    }

    public Task<Policy?> GetPolicyAsync(int id) =>
        db.Policies
            .Include(p => p.Insurer)
            .Include(p => p.Receipts)
            .Include(p => p.Claims).ThenInclude(c => c.EstimateItems)
            .FirstOrDefaultAsync(p => p.Id == id);

    public async Task<Policy?> GetByPlateAsync(string plate)
    {
        var list = await GetPoliciesByPlateAsync(plate);
        return list.FirstOrDefault();
    }

    public async Task<List<Policy>> GetPoliciesByPlateAsync(string plate)
    {
        var norm = NormalizePlate(plate);
        if (string.IsNullOrEmpty(norm)) return [];
        var all = await db.Policies.AsNoTracking().Include(p => p.Insurer).Include(p => p.Receipts).ToListAsync();
        return all
            .Where(p => NormalizePlate(p.VehiclePlate) == norm)
            .OrderBy(p => p.Status == PolicyStatus.Active ? 0 : 1)
            .ThenBy(p => p.Type == InsuranceType.PhysicalDamage ? 0 : p.Type == InsuranceType.PassengerAccident ? 1 : 2)
            .ThenByDescending(p => p.EndDate)
            .ToList();
    }

    public PremiumCalcResult CalculatePremium(
        InsuranceType type,
        decimal sumInsured,
        int vehicleYear,
        int termMonths = 12,
        int seatCount = 5,
        bool isCommercial = false,
        decimal deductible = 500_000m,
        int ncbLevel = 0,
        bool flood = false,
        bool theft = false,
        bool genuineGarage = false)
    {
        var months = Math.Clamp(termMonths, 1, 36);
        var seats = Math.Clamp(seatCount, 2, 45);
        var age = Math.Max(0, DateTime.Today.Year - (vehicleYear > 1990 ? vehicleYear : DateTime.Today.Year));
        var ncbPct = Math.Clamp(ncbLevel, -2, 3) switch
        {
            3 => -25m,
            2 => -15m,
            1 => -10m,
            -1 => 15m,
            -2 => 30m,
            _ => 0m
        };

        if (type == InsuranceType.CompulsoryTPL)
        {
            // Biểu phí cố định chuẩn Nghị định 67/2023/NĐ-CP (VNĐ/năm chưa VAT)
            decimal annualNet;
            if (!isCommercial)
            {
                annualNet = seats <= 6 ? 437_000m : seats <= 11 ? 794_000m : 1_270_000m;
            }
            else
            {
                annualNet = seats <= 5 ? 756_000m : seats <= 8 ? 1_253_000m : seats <= 11 ? 1_825_000m : 2_814_000m;
            }
            var netScaled = Math.Round(annualNet * (months / 12m), 0);
            var vat = Math.Round(netScaled * 0.10m, 0);
            var fund = Math.Round(netScaled * 0.01m, 0);
            var total = netScaled + vat;
            var statutorySum = sumInsured > 0 ? sumInsured : 150_000_000m;
            var note = $"NĐ 67/2023/NĐ-CP ({seats} chỗ, {(isCommercial ? "KDVT" : "Không KDVT")}, phí gốc {netScaled:N0}đ + VAT 10% {vat:N0}đ, gồm 1% Quỹ BHXCG {fund:N0}đ)";
            return new PremiumCalcResult(statutorySum, total, 0m, months, note, netScaled, vat, fund, 0m, 0m, 0m, seats, isCommercial);
        }

        if (type == InsuranceType.PhysicalDamage)
        {
            var baseRate = age <= 2 ? 1.35m : age <= 5 ? 1.50m : age <= 8 ? 1.70m : 1.95m;
            var commercialAdd = isCommercial ? 0.35m : 0m;
            var ridersRate = (flood ? 0.10m : 0m) + (theft ? 0.10m : 0m) + (genuineGarage ? 0.10m : 0m);
            var dedDiscPct = deductible >= 2_000_000m ? 10m : deductible >= 1_000_000m ? 5m : 0m;

            var grossRate = baseRate + commercialAdd + ridersRate;
            var effectiveRate = Math.Round(grossRate * (1m - dedDiscPct / 100m) * (1m + ncbPct / 100m), 4);
            var total = Math.Round(sumInsured * (effectiveRate / 100m) * (months / 12m), 0);
            var netBeforeVat = Math.Round(total / 1.10m, 0);
            var vat = total - netBeforeVat;

            var note = $"Vật chất {effectiveRate:0.##}% (gốc {baseRate:0.00}%{(isCommercial ? " + KDVT" : "")}{(ridersRate > 0 ? $" + ĐKBS {ridersRate:0.00}%" : "")}{(dedDiscPct > 0 ? $" - miễn thường {dedDiscPct}%" : "")}{(ncbPct != 0 ? $" {(ncbPct > 0 ? "+" : "")}{ncbPct}% NCB" : "")}, tuổi xe {age} năm, {months} tháng)";
            return new PremiumCalcResult(sumInsured, total, effectiveRate, months, note, netBeforeVat, vat, 0m, ncbPct, ridersRate, deductible, seats, isCommercial);
        }

        // Tai nạn người ngồi trên xe
        var paRate = isCommercial ? 0.85m : 0.60m;
        var paTotal = Math.Round(sumInsured * (paRate / 100m) * (months / 12m), 0);
        var paNote = $"Tai nạn người ngồi {paRate:0.00}% ({seats} chỗ, {(isCommercial ? "KDVT" : "Gia đình")}, kỳ hạn {months} tháng)";
        return new PremiumCalcResult(sumInsured, paTotal, paRate, months, paNote, paTotal, 0m, 0m, 0m, 0m, 0m, seats, isCommercial);
    }

    public async Task<int> CreatePolicyAsync(Policy p)
    {
        var calc = CalculatePremium(
            p.Type, p.SumInsured, p.VehicleYear,
            Math.Max(1, (int)Math.Round((p.EndDate - p.StartDate).TotalDays / 30.0)),
            p.SeatCount > 0 ? p.SeatCount : 5,
            p.IsCommercialUse,
            p.DeductibleAmount > 0 ? p.DeductibleAmount : 500_000m,
            p.NcbLevel,
            p.IncludesFloodClause,
            p.IncludesTheftClause,
            p.IncludesGenuineGarage);

        if (p.Premium <= 0)
            p.Premium = calc.Premium;

        p.NetPremiumBeforeVat = calc.NetPremiumBeforeVat > 0 ? calc.NetPremiumBeforeVat : Math.Round(p.Premium / 1.1m, 0);
        p.VatAmount = p.Type == InsuranceType.PassengerAccident ? 0m : (p.Premium - p.NetPremiumBeforeVat);
        p.MotorFundAmount = p.Type == InsuranceType.CompulsoryTPL ? Math.Round(p.NetPremiumBeforeVat * 0.01m, 0) : 0m;
        if (string.IsNullOrWhiteSpace(p.ProductCategory)) p.ProductCategory = "Motor";
        if (p.SeatCount <= 0) p.SeatCount = 5;
        if (p.DeductibleAmount <= 0) p.DeductibleAmount = 500_000m;

        p.Code = await NextCodeAsync("HDBH", DateTime.Now.ToString("yyMM"), 4);
        if (string.IsNullOrWhiteSpace(p.CertificateQrToken))
            p.CertificateQrToken = $"QR-{Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(12))}";
        p.Status = PolicyStatus.Quoted;
        p.UnderwritingStatus = UnderwritingStatus.Pending;
        db.Policies.Add(p);
        await db.SaveChangesAsync();
        return p.Id;
    }

    public async Task<(bool ok, string msg)> UpdatePolicyAsync(int id, Policy input)
    {
        var cur = await db.Policies.Include(p => p.Receipts).Include(p => p.Claims).FirstOrDefaultAsync(p => p.Id == id);
        if (cur == null) return (false, "Không tìm thấy hợp đồng.");
        if (string.IsNullOrWhiteSpace(input.CustomerName) || string.IsNullOrWhiteSpace(input.VehiclePlate))
            return (false, "Cần tên khách hàng và biển số xe.");
        if (input.StartDate != default && input.EndDate != default && input.EndDate <= input.StartDate)
            return (false, "Ngày hết hạn phải sau ngày bắt đầu.");

        var hasActivity = cur.Receipts.Count > 0 || cur.Claims.Count > 0 || cur.Status == PolicyStatus.Active;
        if (hasActivity && (cur.Type != input.Type || cur.InsurerId != input.InsurerId))
            return (false, "Hợp đồng đã thu phí/có hiệu lực hoặc phát sinh bồi thường — không thể đổi Hãng BH hoặc Loại hình.");

        cur.CustomerName = input.CustomerName.Trim();
        cur.CustomerPhone = input.CustomerPhone?.Trim();
        cur.VehiclePlate = input.VehiclePlate.Trim();
        cur.VehicleModel = input.VehicleModel?.Trim();
        if (input.VehicleYear > 1990) cur.VehicleYear = input.VehicleYear;
        cur.LienholderBank = string.IsNullOrWhiteSpace(input.LienholderBank) ? null : input.LienholderBank.Trim();
        cur.IsCommercialUse = input.IsCommercialUse;
        cur.SeatCount = input.SeatCount > 0 ? input.SeatCount : cur.SeatCount;
        cur.DeductibleAmount = input.DeductibleAmount >= 0 ? input.DeductibleAmount : cur.DeductibleAmount;
        if (!string.IsNullOrWhiteSpace(input.ProductCategory)) cur.ProductCategory = input.ProductCategory.Trim();
        cur.Note = input.Note?.Trim();

        if (!hasActivity)
        {
            if (input.InsurerId > 0) cur.InsurerId = input.InsurerId;
            cur.Type = input.Type;
            if (input.SumInsured > 0) cur.SumInsured = input.SumInsured;
            if (input.Premium > 0) cur.Premium = input.Premium;
            if (input.StartDate != default) cur.StartDate = input.StartDate;
            if (input.EndDate != default) cur.EndDate = input.EndDate;
            cur.IncludesFloodClause = input.IncludesFloodClause;
            cur.IncludesTheftClause = input.IncludesTheftClause;
            cur.IncludesGenuineGarage = input.IncludesGenuineGarage;
        }

        await db.SaveChangesAsync();
        return (true, $"Đã cập nhật hợp đồng {cur.Code}.");
    }

    public async Task<(bool ok, string msg)> DeletePolicyAsync(int id)
    {
        var cur = await db.Policies.Include(p => p.Receipts).Include(p => p.Claims).FirstOrDefaultAsync(p => p.Id == id);
        if (cur == null) return (false, "Không tìm thấy hợp đồng.");
        if (cur.Status == PolicyStatus.Active || cur.Receipts.Count > 0 || cur.Claims.Count > 0)
            return (false, "Không thể xóa hợp đồng đang hiệu lực hoặc đã phát sinh thu phí/bồi thường. Hãy dùng chức năng Hủy hợp đồng.");

        var children = await db.Policies.Where(p => p.ParentPolicyId == id).ToListAsync();
        foreach (var child in children) child.ParentPolicyId = null;

        db.Policies.Remove(cur);
        await db.SaveChangesAsync();
        return (true, $"Đã xóa hợp đồng {cur.Code}.");
    }

    public async Task<(bool ok, string msg)> UnderwriteAsync(int policyId, bool approve, string? by, string? note)
    {
        var p = await db.Policies.Include(x => x.Receipts).FirstOrDefaultAsync(x => x.Id == policyId);
        if (p == null) return (false, "Không tìm thấy hợp đồng.");
        if (p.Status == PolicyStatus.Cancelled) return (false, "Hợp đồng đã hủy.");
        // Từ chối hợp đồng đang hiệu lực sẽ hủy ngang mà không hoàn phí: phải đi đường Hủy hợp đồng.
        if (p.Status != PolicyStatus.Quoted) return (false, "Hợp đồng đã có hiệu lực, không thẩm định lại được. Cần dừng thì dùng chức năng Hủy hợp đồng.");

        p.UnderwritingStatus = approve ? UnderwritingStatus.Approved : UnderwritingStatus.Rejected;
        p.UnderwrittenBy = string.IsNullOrWhiteSpace(by) ? "Thẩm định viên" : by.Trim();
        p.UnderwrittenAt = DateTime.Now;
        p.UnderwritingNote = note?.Trim();

        if (!approve)
        {
            p.Status = PolicyStatus.Cancelled;
            p.CancelledAt = DateTime.Now;
            p.CancelReason = note?.Trim() ?? "Từ chối thẩm định";
        }
        else if (p.Status == PolicyStatus.Quoted && p.Paid >= p.Premium && p.Premium > 0)
        {
            // Nếu khách đã tạm thu đủ tiền trước khi duyệt UW -> kích hoạt ngay sau khi UW Approved!
            foreach (var r in p.Receipts.Where(r => r.ReceiptType == "DepositOnHold"))
                r.ReceiptType = "Payment";
            p.Status = PolicyStatus.Active;
        }

        await db.SaveChangesAsync();
        return (true, approve
            ? (p.Status == PolicyStatus.Active
                ? "Đã duyệt thẩm định & kích hoạt hợp đồng (đã thu đủ phí)."
                : "Đã duyệt thẩm định (Underwriting Approved). Chờ thu phí để kích hoạt.")
            : "Đã từ chối thẩm định & hủy đơn.");
    }

    public async Task<(bool ok, string msg)> AddReceiptAsync(int policyId, decimal amount, string method, string? referenceNo = null)
    {
        if (amount <= 0) return (false, "Số tiền thu phí phải > 0.");
        var p = await db.Policies.Include(x => x.Receipts).FirstOrDefaultAsync(x => x.Id == policyId);
        if (p == null) return (false, "Không tìm thấy hợp đồng.");
        if (p.Status == PolicyStatus.Cancelled) return (false, "Hợp đồng đã hủy.");
        if (p.UnderwritingStatus == UnderwritingStatus.Rejected) return (false, "Hợp đồng bị từ chối thẩm định — không thể thu phí.");
        var remaining = p.Premium - p.Paid;
        if (p.Premium > 0 && amount > remaining)
            return (false, remaining <= 0 ? "Hợp đồng đã thu đủ phí." : $"Chỉ còn phải thu {remaining:N0} ₫.");

        // SECURITY FIX: TUYỆT ĐỐI KHÔNG tự động duyệt UnderwritingStatus.Pending khi thu tiền!
        var isUwApproved = p.UnderwritingStatus == UnderwritingStatus.Approved;
        db.Receipts.Add(new Receipt
        {
            PolicyId = policyId,
            Amount = amount,
            Method = string.IsNullOrWhiteSpace(method) ? "Tiền mặt" : method.Trim(),
            ReceiptType = isUwApproved ? "Payment" : "DepositOnHold",
            ReferenceNo = referenceNo?.Trim()
        });

        var msg = isUwApproved
            ? "Đã ghi biên nhận thu phí."
            : "Đã ghi nhận tiền tạm thu (Deposit On-Hold). Hợp đồng vẫn cần Thẩm định viên duyệt (UW Approved) mới được kích hoạt.";

        if (isUwApproved && p.Paid + amount >= p.Premium && p.Status == PolicyStatus.Quoted)
        {
            p.Status = PolicyStatus.Active;
            msg = "Đã ghi biên nhận đủ phí & kích hoạt hợp đồng (Hiệu lực).";
        }

        await db.SaveChangesAsync();
        return (true, msg);
    }

    public async Task<CancelPreviewDto?> CancelPreviewAsync(int id, DateTime? cancelDate = null)
    {
        var p = await db.Policies.Include(x => x.Receipts).Include(x => x.Claims).FirstOrDefaultAsync(x => x.Id == id);
        if (p == null) return null;

        var effDate = (cancelDate ?? DateTime.Today).Date;
        var activeClaims = p.Claims.Count(c => c.Status != ClaimStatus.Rejected);
        var hasClaims = activeClaims > 0;
        var totalDays = Math.Max(1, (p.EndDate.Date - p.StartDate.Date).Days);
        var usedDays = Math.Clamp((effDate - p.StartDate.Date).Days, 0, totalDays);
        var remainingDays = Math.Max(0, totalDays - usedDays);
        var paid = Math.Max(0m, p.Paid);

        decimal refund = 0m;
        bool canRefund = false;
        string message;
        const decimal shortRateFactor = 80m;

        if (p.Status == PolicyStatus.Cancelled)
        {
            message = "Hợp đồng đã ở trạng thái Đã hủy.";
        }
        else if (paid <= 0)
        {
            message = "Hợp đồng chưa phát sinh khoản thu phí nào.";
        }
        else if (hasClaims)
        {
            message = $"Hợp đồng đã phát sinh {activeClaims} hồ sơ bồi thường (không thuộc diện hoàn phí theo quy tắc).";
        }
        else if (p.Status == PolicyStatus.Quoted)
        {
            refund = paid;
            canRefund = true;
            message = $"Hoàn 100% tiền tạm thu do hợp đồng chưa kích hoạt ({refund:N0} ₫).";
        }
        else if (remainingDays <= 0)
        {
            message = "Hợp đồng đã hết thời hạn hiệu lực — số ngày còn lại = 0.";
        }
        else
        {
            refund = Math.Round(paid * (remainingDays / (decimal)totalDays) * (shortRateFactor / 100m), 0);
            canRefund = refund > 0;
            message = $"Hoàn phí ngắn hạn 80% cho {remainingDays}/{totalDays} ngày còn lại: {refund:N0} ₫.";
        }

        return new CancelPreviewDto(p.Id, p.Code, p.Status, paid, hasClaims, activeClaims, totalDays, remainingDays, shortRateFactor, refund, canRefund, message);
    }

    public async Task<(bool ok, string msg, decimal refundAmount)> CancelPolicyAsync(int id, string? reason = null, DateTime? cancelDate = null)
    {
        var preview = await CancelPreviewAsync(id, cancelDate);
        if (preview == null) return (false, "Không tìm thấy hợp đồng.", 0m);

        var p = await db.Policies.Include(x => x.Receipts).FirstAsync(x => x.Id == id);
        if (p.Status == PolicyStatus.Cancelled) return (false, "Hợp đồng đã hủy trước đó.", 0m);

        p.Status = PolicyStatus.Cancelled;
        p.CancelledAt = DateTime.Now;
        p.CancelReason = string.IsNullOrWhiteSpace(reason) ? "Hủy theo yêu cầu khách hàng" : reason.Trim();
        p.RefundAmount = preview.RefundAmount;

        if (preview.RefundAmount > 0)
        {
            db.Receipts.Add(new Receipt
            {
                PolicyId = p.Id,
                Amount = -preview.RefundAmount,
                Method = "Hoàn phí ngắn hạn (80%)",
                ReceiptType = "Refund",
                ReferenceNo = $"RF-{p.Code}",
                PaidAt = DateTime.Now
            });
        }

        await db.SaveChangesAsync();
        return (true, preview.RefundAmount > 0
            ? $"Đã hủy hợp đồng {p.Code} & lập phiếu hoàn phí {preview.RefundAmount:N0} ₫."
            : $"Đã hủy hợp đồng {p.Code}. {preview.Message}", preview.RefundAmount);
    }

    public async Task<List<RenewalItemDto>> GetRenewalsAsync(string? window = "all", string? q = null)
    {
        var today = DateTime.Today;
        var policies = await db.Policies
            .Include(p => p.Insurer)
            .Include(p => p.Claims)
            .Where(p => p.Status != PolicyStatus.Cancelled && p.Status != PolicyStatus.Quoted)
            .AsNoTracking()
            .ToListAsync();

        var childByParent = policies
            .Where(p => p.ParentPolicyId.HasValue)
            .GroupBy(p => p.ParentPolicyId!.Value)
            .ToDictionary(g => g.Key, g => g.First().Id);

        var w = (window ?? "all").Trim().ToLowerInvariant();
        var kw = q?.Trim().ToLowerInvariant();

        var result = new List<RenewalItemDto>();
        foreach (var p in policies)
        {
            var days = (p.EndDate.Date - today).Days;
            if (days > 60) continue;

            var matchWindow = w switch
            {
                "30" => days >= 0 && days <= 30,
                "60" => days >= 0 && days <= 60,
                "expired" => days < 0 || p.Status == PolicyStatus.Expired,
                _ => true
            };
            if (!matchWindow) continue;

            if (!string.IsNullOrEmpty(kw))
            {
                var hay = $"{p.Code} {p.CustomerName} {p.VehiclePlate} {p.VehicleModel} {p.Insurer?.Name}".ToLowerInvariant();
                if (!hay.Contains(kw)) continue;
            }

            var (urgencyTier, badgeCss) = days < 0
                ? ("Hết hạn", "danger")
                : days <= 7
                    ? ("<= 7 ngày (Khẩn)", "danger")
                    : days <= 30
                        ? ("<= 30 ngày", "warning")
                        : ("<= 60 ngày", "info");

            var validClaims = p.Claims.Where(c => c.Status != ClaimStatus.Rejected).ToList();
            var claimCount = validClaims.Count;
            var totalClaimAmt = validClaims.Sum(c => c.AssessedAmount ?? c.ClaimAmount);

            // Quy tắc NCB (No-Claim Bonus / Malus)
            int ncbLevel;
            decimal ncbPct;
            if (claimCount == 0)
            {
                ncbLevel = Math.Min(3, p.NcbLevel + 1);
                ncbPct = ncbLevel >= 3 ? -25m : ncbLevel == 2 ? -15m : -10m;
            }
            else if (claimCount == 1 && (p.Premium <= 0 || totalClaimAmt <= p.Premium * 1.5m))
            {
                ncbLevel = 0;
                ncbPct = 0m;
            }
            else
            {
                ncbLevel = claimCount >= 2 ? -2 : -1;
                ncbPct = claimCount >= 2 ? 25m : 15m;
            }

            var suggested = Math.Round(p.Premium * (1m + ncbPct / 100m), 0);
            var renewed = childByParent.TryGetValue(p.Id, out var childId);

            result.Add(new RenewalItemDto(
                p.Id, p.Code, p.CustomerName, p.CustomerPhone, p.VehiclePlate, p.VehicleModel, p.VehicleYear,
                p.Insurer?.Name ?? "", p.InsurerId, Ui.Type(p.Type), (int)p.Type,
                p.SumInsured, p.Premium, p.EndDate, days, urgencyTier, badgeCss,
                claimCount, ncbLevel, ncbPct, suggested, renewed, renewed ? childId : null,
                p.RenewalContactCount, p.LastRenewalContactAt, p.LastRenewalContactNote, p.RenewalOutcome, p.ProductCategory));
        }

        return result.OrderBy(r => r.AlreadyRenewed ? 1 : 0).ThenBy(r => r.DaysToExpiry).ToList();
    }

    public async Task<(bool ok, string msg, int? newPolicyId)> RenewPolicyAsync(
        int sourcePolicyId, int? insurerId, DateTime? startDate, DateTime? endDate,
        decimal? sumInsured, decimal? premium, bool autoApproveUw, string? note)
    {
        var src = await db.Policies.Include(p => p.Claims).FirstOrDefaultAsync(p => p.Id == sourcePolicyId);
        if (src == null) return (false, "Không tìm thấy hợp đồng gốc cần tái tục.", null);
        if (src.Status == PolicyStatus.Cancelled) return (false, "Không thể tái tục hợp đồng đã hủy.", null);
        if (await db.Policies.AnyAsync(p => p.ParentPolicyId == sourcePolicyId && p.Status != PolicyStatus.Cancelled))
            return (false, $"Hợp đồng {src.Code} đã có hợp đồng tái tục nối tiếp.", null);

        var validClaims = src.Claims.Where(c => c.Status != ClaimStatus.Rejected).ToList();
        var ncbLevel = validClaims.Count == 0 ? Math.Min(3, src.NcbLevel + 1) : (validClaims.Count >= 2 ? -2 : 0);
        var ncbPct = ncbLevel switch { 3 => -25m, 2 => -15m, 1 => -10m, -2 => 25m, -1 => 15m, _ => 0m };

        var newStart = (startDate ?? (src.EndDate.Date >= DateTime.Today ? src.EndDate.Date.AddDays(1) : DateTime.Today)).Date;
        var newEnd = (endDate ?? newStart.AddYears(1)).Date;
        if (newEnd <= newStart) return (false, "Ngày hết hạn tái tục phải sau ngày hiệu lực.", null);

        var newSum = sumInsured.HasValue && sumInsured.Value > 0 ? sumInsured.Value : src.SumInsured;
        var calc = CalculatePremium(src.Type, newSum, src.VehicleYear, 12, src.SeatCount, src.IsCommercialUse, src.DeductibleAmount, ncbLevel, src.IncludesFloodClause, src.IncludesTheftClause, src.IncludesGenuineGarage);
        var newPrem = premium.HasValue && premium.Value > 0 ? premium.Value : Math.Round(src.Premium * (1m + ncbPct / 100m), 0);
        if (newPrem <= 0) newPrem = calc.Premium;

        var renewed = new Policy
        {
            CustomerName = src.CustomerName,
            CustomerPhone = src.CustomerPhone,
            VehiclePlate = src.VehiclePlate,
            VehicleModel = src.VehicleModel,
            VehicleYear = src.VehicleYear,
            InsurerId = insurerId.HasValue && insurerId.Value > 0 ? insurerId.Value : src.InsurerId,
            Type = src.Type,
            SumInsured = newSum,
            Premium = newPrem,
            StartDate = newStart,
            EndDate = newEnd,
            ParentPolicyId = src.Id,
            LienholderBank = src.LienholderBank,
            IsCommercialUse = src.IsCommercialUse,
            SeatCount = src.SeatCount,
            DeductibleAmount = src.DeductibleAmount,
            NcbLevel = ncbLevel,
            NcbDiscountPct = ncbPct,
            IncludesFloodClause = src.IncludesFloodClause,
            IncludesTheftClause = src.IncludesTheftClause,
            IncludesGenuineGarage = src.IncludesGenuineGarage,
            ProductCategory = src.ProductCategory,
            Note = string.IsNullOrWhiteSpace(note) ? $"Tái tục từ {src.Code} (NCB {ncbPct:+#;-#;0}%)" : note.Trim()
        };

        var newId = await CreatePolicyAsync(renewed);
        if (autoApproveUw && (src.Type == InsuranceType.CompulsoryTPL || validClaims.Count == 0))
            await UnderwriteAsync(newId, true, "Auto-UW Tái tục", $"Tái tục liên tục từ {src.Code} (0 tổn thất)");

        src.RenewalOutcome = "Renewed";
        src.LastRenewalContactAt = DateTime.Now;
        src.LastRenewalContactNote = $"Đã tạo đơn tái tục nối tiếp #{newId}";
        await db.SaveChangesAsync();

        var created = await db.Policies.FirstAsync(p => p.Id == newId);
        return (true, $"Đã tạo hợp đồng tái tục {created.Code} (NCB {ncbPct:+#;-#;0}%).", newId);
    }

    public async Task<(bool ok, string msg)> LogRenewalContactAsync(int policyId, string? note, string? outcome)
    {
        var p = await db.Policies.FirstOrDefaultAsync(x => x.Id == policyId);
        if (p == null) return (false, "Không tìm thấy hợp đồng.");
        p.RenewalContactCount += 1;
        p.LastRenewalContactAt = DateTime.Now;
        p.LastRenewalContactNote = string.IsNullOrWhiteSpace(note) ? "Đã liên hệ nhắc tái tục" : note.Trim();
        p.RenewalOutcome = string.IsNullOrWhiteSpace(outcome) ? "Contacted" : outcome.Trim();
        await db.SaveChangesAsync();
        return (true, $"Đã ghi nhận lần liên hệ thứ {p.RenewalContactCount} cho {p.Code}.");
    }

    public async Task<List<Claim>> ClaimsAsync(ClaimStatus? status, string? q)
    {
        var query = db.Claims.AsNoTracking()
            .Include(c => c.Policy).ThenInclude(p => p.Insurer)
            .Include(c => c.EstimateItems)
            .AsQueryable();
        if (status.HasValue) query = query.Where(c => c.Status == status.Value);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var kw = $"%{q.Trim()}%";
            query = query.Where(c => EF.Functions.Like(c.Code, kw) || EF.Functions.Like(c.Policy.Code, kw) || EF.Functions.Like(c.Policy.VehiclePlate, kw) || EF.Functions.Like(c.Policy.CustomerName, kw));
        }
        var list = await query.AsNoTracking().ToListAsync();
        return list.OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.Id).ToList();
    }

    public Task<Claim?> GetClaimAsync(int id) =>
        db.Claims
            .Include(c => c.Policy).ThenInclude(p => p.Insurer)
            .Include(c => c.EstimateItems)
            .FirstOrDefaultAsync(c => c.Id == id);

    public async Task<int> FileClaimAsync(int policyId, DateTime incidentDate, string desc, decimal amount, string? garageName = null)
    {
        var p = await db.Policies.FirstOrDefaultAsync(x => x.Id == policyId) ?? throw new KeyNotFoundException("Không tìm thấy hợp đồng.");
        if (p.Status != PolicyStatus.Active) throw new InvalidOperationException("Hợp đồng chưa/không còn hiệu lực — không thể lập yêu cầu bồi thường.");
        if (p.UnderwritingStatus != UnderwritingStatus.Approved) throw new InvalidOperationException("Hợp đồng chưa được duyệt thẩm định (UW) — không thể tiếp nhận FNOL.");

        var inc = incidentDate.Date;
        if (inc > DateTime.Today)
            throw new InvalidOperationException("Ngày xảy ra sự cố không được ở tương lai.");
        if (inc < p.StartDate.Date || inc > p.EndDate.Date)
            throw new InvalidOperationException($"Ngày sự cố ({inc:dd/MM/yyyy}) nằm ngoài thời hạn hiệu lực hợp đồng ({p.StartDate:dd/MM/yyyy} - {p.EndDate:dd/MM/yyyy}).");
        if (amount <= 0)
            throw new InvalidOperationException("Số tiền yêu cầu phải > 0.");
        if (p.SumInsured > 0 && amount > p.SumInsured)
            throw new InvalidOperationException($"Số tiền yêu cầu ({amount:N0} ₫) vượt quá Số tiền bảo hiểm ({p.SumInsured:N0} ₫).");
        if (string.IsNullOrWhiteSpace(desc))
            throw new InvalidOperationException("Cần mô tả diễn biến sự cố tổn thất.");

        // Chống trùng FNOL cùng ngày sự cố & cùng số tiền đang mở
        var dup = await db.Claims.AnyAsync(c =>
            c.PolicyId == policyId &&
            c.IncidentDate.Date == inc &&
            c.ClaimAmount == amount &&
            c.Status != ClaimStatus.Rejected);
        if (dup)
            throw new InvalidOperationException("Đã tồn tại hồ sơ bồi thường trùng ngày sự cố và số tiền yêu cầu trên hợp đồng này.");

        var c = new Claim
        {
            PolicyId = policyId,
            IncidentDate = inc,
            Description = desc.Trim(),
            ClaimAmount = amount,
            GarageName = garageName?.Trim(),
            DeductibleApplied = p.DeductibleAmount > 0 ? p.DeductibleAmount : 500_000m,
            FaultRatioPct = 100m,
            ApprovalLevel = amount > L1ClaimApprovalLimit ? 2 : 1,
            SubrogationStatus = "None",
            SlaDueAt = DateTime.Now.AddDays(5),
            Status = ClaimStatus.FNOL_Filed,
            Code = await NextCodeAsync("BT", DateTime.Now.ToString("yyMM"), 3)
        };
        db.Claims.Add(c);
        await db.SaveChangesAsync();
        return c.Id;
    }

    public async Task<(bool ok, string msg)> UpdateClaimAsync(int claimId, DateTime? incidentDate, string? desc, decimal? amount, string? garageName)
    {
        var c = await db.Claims.Include(x => x.Policy).FirstOrDefaultAsync(x => x.Id == claimId);
        if (c == null) return (false, "Không tìm thấy hồ sơ bồi thường.");
        if (c.Status is ClaimStatus.Approved or ClaimStatus.Paid or ClaimStatus.Rejected) return (false, "Hồ sơ đã có quyết định bồi thường, không chỉnh sửa được nữa.");

        if (incidentDate.HasValue && incidentDate.Value != default)
        {
            var inc = incidentDate.Value.Date;
            if (inc > DateTime.Today) return (false, "Ngày sự cố không được ở tương lai.");
            if (inc < c.Policy.StartDate.Date || inc > c.Policy.EndDate.Date)
                return (false, "Ngày sự cố phải nằm trong thời hạn hợp đồng.");
            c.IncidentDate = inc;
        }
        if (!string.IsNullOrWhiteSpace(desc)) c.Description = desc.Trim();
        if (amount.HasValue)
        {
            if (amount.Value <= 0) return (false, "Số tiền yêu cầu phải > 0.");
            if (c.Policy.SumInsured > 0 && amount.Value > c.Policy.SumInsured)
                return (false, $"Số tiền yêu cầu vượt quá Số tiền bảo hiểm ({c.Policy.SumInsured:N0} ₫).");
            c.ClaimAmount = amount.Value;
        }
        if (garageName != null) c.GarageName = string.IsNullOrWhiteSpace(garageName) ? null : garageName.Trim();

        await db.SaveChangesAsync();
        return (true, $"Đã cập nhật hồ sơ bồi thường {c.Code}.");
    }

    public async Task<(bool ok, string msg)> DeleteClaimAsync(int claimId)
    {
        var c = await db.Claims.FirstOrDefaultAsync(x => x.Id == claimId);
        if (c == null) return (false, "Không tìm thấy hồ sơ bồi thường.");
        if (c.Status is ClaimStatus.Approved or ClaimStatus.Paid) return (false, "Không thể xóa hồ sơ bồi thường đã duyệt hoặc đã chi trả.");

        db.Claims.Remove(c);
        await db.SaveChangesAsync();
        return (true, $"Đã xóa hồ sơ bồi thường {c.Code}.");
    }

    public async Task<(bool ok, string msg)> SubmitLossSurveyAsync(int claimId, string surveyorName, string? garageName, string? surveyNote, bool photosChecked)
    {
        var c = await db.Claims.FirstOrDefaultAsync(x => x.Id == claimId);
        if (c == null) return (false, "Không tìm thấy yêu cầu bồi thường.");
        if (c.Status != ClaimStatus.FNOL_Filed && c.Status != ClaimStatus.LossSurvey)
            return (false, "Chỉ hồ sơ ở bước Tiếp nhận FNOL hoặc Giám định hiện trường mới thực hiện phân công & kiểm tra ảnh.");
        if (string.IsNullOrWhiteSpace(surveyorName))
            return (false, "Cần chỉ định tên Giám định viên.");

        c.SurveyorName = surveyorName.Trim();
        c.SurveyAssignedAt ??= DateTime.Now;
        c.SurveyNote = surveyNote?.Trim();
        c.PhotosChecked = photosChecked;
        if (!string.IsNullOrWhiteSpace(garageName)) c.GarageName = garageName.Trim();
        if (photosChecked) c.SurveyCompletedAt = DateTime.Now;
        c.Status = ClaimStatus.LossSurvey;

        await db.SaveChangesAsync();
        return (true, photosChecked
            ? $"Đã hoàn tất Giám định hiện trường ({c.SurveyorName}, đủ ảnh hiện trường)."
            : $"Đã phân công Giám định viên {c.SurveyorName} (chờ xác nhận ảnh hiện trường).");
    }

    public async Task<(bool ok, string msg, decimal netApprovedAmount)> SubmitGarageEstimateAsync(
        int claimId, string? garageName, List<ClaimEstimateLineInput> items,
        decimal depreciationPct, decimal faultRatioPct, decimal deductibleApplied, string? note)
    {
        var c = await db.Claims
            .Include(x => x.Policy)
            .Include(x => x.EstimateItems)
            .FirstOrDefaultAsync(x => x.Id == claimId);
        if (c == null) return (false, "Không tìm thấy yêu cầu bồi thường.", 0m);
        if (c.Status != ClaimStatus.LossSurvey && c.Status != ClaimStatus.GarageEstimate)
            return (false, "Hồ sơ phải qua bước Giám định hiện trường (LossSurvey) mới được lập Báo giá Gara.", 0m);
        if (!c.PhotosChecked)
            return (false, "Cần xác nhận đã kiểm tra ảnh hiện trường trước khi duyệt Báo giá Gara.", 0m);
        if (items == null || items.Count == 0)
            return (false, "Cần tối thiểu 1 hạng mục phụ tùng / nhân công trong Báo giá Gara.", 0m);

        var depPct = Math.Clamp(depreciationPct, 0m, 80m);
        var faultPct = Math.Clamp(faultRatioPct <= 0 ? 100m : faultRatioPct, 1m, 100m);
        var deductible = Math.Max(0m, deductibleApplied);

        if (c.EstimateItems.Count > 0)
            db.ClaimEstimateItems.RemoveRange(c.EstimateItems);

        decimal proposedTotal = 0m;
        decimal approvedLinesTotal = 0m;
        decimal partsDepAmount = 0m;

        foreach (var it in items)
        {
            if (string.IsNullOrWhiteSpace(it.PartName)) continue;
            var qty = Math.Max(1, it.Quantity);
            var prop = Math.Max(0m, it.ProposedAmount);
            var app = it.ApprovedAmount > 0 ? it.ApprovedAmount : prop;
            var lineDep = it.DepreciationPct > 0 ? Math.Clamp(it.DepreciationPct, 0m, 80m) : (it.ItemType == "Phụ tùng" ? depPct : 0m);

            proposedTotal += prop;
            approvedLinesTotal += app;
            partsDepAmount += Math.Round(app * (lineDep / 100m), 0);

            c.EstimateItems.Add(new ClaimEstimateItem
            {
                OrgId = c.OrgId,
                ClaimId = c.Id,
                ItemType = string.IsNullOrWhiteSpace(it.ItemType) ? "Phụ tùng" : it.ItemType.Trim(),
                PartName = it.PartName.Trim(),
                Quantity = qty,
                ProposedAmount = prop,
                ApprovedAmount = app,
                DepreciationPct = lineDep,
                Note = it.Note?.Trim()
            });
        }

        if (proposedTotal <= 0 || approvedLinesTotal <= 0)
            return (false, "Tổng giá trị báo giá sửa chữa phải > 0.", 0m);

        var afterDep = Math.Max(0m, approvedLinesTotal - partsDepAmount);
        var afterFault = Math.Round(afterDep * (faultPct / 100m), 0);
        var rawNet = Math.Max(0m, afterFault - deductible);
        var netApproved = c.Policy.SumInsured > 0 ? Math.Min(rawNet, c.Policy.SumInsured) : rawNet;

        if (!string.IsNullOrWhiteSpace(garageName)) c.GarageName = garageName.Trim();
        c.DepreciationPct = depPct;
        c.DepreciationAmount = partsDepAmount;
        c.FaultRatioPct = faultPct;
        c.DeductibleApplied = deductible;
        c.EstimatedTotalAmount = proposedTotal;
        c.NetApprovedAmount = netApproved;
        c.AssessedAmount = netApproved;
        c.ApprovalLevel = netApproved > L1ClaimApprovalLimit ? 2 : 1;
        if (!string.IsNullOrWhiteSpace(note)) c.AssessmentNote = note.Trim();
        c.Status = ClaimStatus.GarageEstimate;

        await db.SaveChangesAsync();
        return (true, $"Đã lập Báo giá Gara (Duyệt ròng: {netApproved:N0} ₫ · Thẩm quyền Cấp {c.ApprovalLevel}).", netApproved);
    }

    public async Task<(bool ok, string msg)> AssessClaimAsync(int claimId, bool approve, decimal? assessedAmount, string? note, string? by, bool approveL2 = false)
    {
        var c = await db.Claims.Include(x => x.Policy).FirstOrDefaultAsync(x => x.Id == claimId);
        if (c == null) return (false, "Không tìm thấy yêu cầu bồi thường.");

        if (!approve)
        {
            if (c.Status is not (ClaimStatus.FNOL_Filed or ClaimStatus.LossSurvey or ClaimStatus.GarageEstimate))
                return (false, "Chỉ hồ sơ chưa duyệt chi trả mới có thể Từ chối.");
            c.Status = ClaimStatus.Rejected;
            c.AssessedAmount = 0;
            c.NetApprovedAmount = 0;
            c.AssessmentNote = note?.Trim();
            c.AssessedBy = string.IsNullOrWhiteSpace(by) ? "Giám định viên" : by.Trim();
            c.AssessedAt = DateTime.Now;
            await db.SaveChangesAsync();
            return (true, "Đã từ chối yêu cầu bồi thường.");
        }

        if (c.Status != ClaimStatus.GarageEstimate)
            return (false, "Hồ sơ phải hoàn tất Giám định hiện trường và Báo giá Gara trước khi Phê duyệt bồi thường.");

        var finalAmt = assessedAmount ?? c.NetApprovedAmount ?? c.ClaimAmount;
        if (finalAmt <= 0) return (false, "Số tiền giám định duyệt phải > 0.");
        if (c.Policy.SumInsured > 0 && finalAmt > c.Policy.SumInsured)
            return (false, $"Số tiền duyệt bồi thường ({finalAmt:N0} ₫) vượt quá Số tiền bảo hiểm ({c.Policy.SumInsured:N0} ₫).");

        var requiredLevel = finalAmt > L1ClaimApprovalLimit ? 2 : 1;
        if (requiredLevel == 2 && !approveL2)
            return (false, $"Hồ sơ > {L1ClaimApprovalLimit:N0} ₫ bắt buộc xác nhận Phê duyệt Cấp 2 (Trưởng phòng / Hãng BH).");

        var actor = string.IsNullOrWhiteSpace(by) ? (requiredLevel == 2 ? "Trưởng phòng Bồi thường (L2)" : "Giám định viên (L1)") : by.Trim();
        c.Status = ClaimStatus.Approved;
        c.AssessedAmount = finalAmt;
        c.NetApprovedAmount = finalAmt;
        c.ApprovalLevel = requiredLevel;
        c.ApprovedByL1 ??= actor;
        c.ApprovedAtL1 ??= DateTime.Now;
        if (requiredLevel == 2)
        {
            c.ApprovedByL2 = actor;
            c.ApprovedAtL2 = DateTime.Now;
        }
        c.AssessmentNote = note?.Trim() ?? c.AssessmentNote;
        c.AssessedBy = actor;
        c.AssessedAt = DateTime.Now;

        await db.SaveChangesAsync();
        return (true, $"Đã phê duyệt bồi thường Cấp {requiredLevel} ({finalAmt:N0} ₫).");
    }

    public async Task<(bool ok, string msg)> PayoutClaimAsync(
        int claimId, string? refNo, string? payeeType = null, string? payeeName = null,
        bool lienholderReleased = false, string? lienholderReleaseRef = null)
    {
        var c = await db.Claims.Include(x => x.Policy).FirstOrDefaultAsync(x => x.Id == claimId);
        if (c == null) return (false, "Không tìm thấy yêu cầu bồi thường.");
        if (c.Status != ClaimStatus.Approved) return (false, "Chỉ hồ sơ đã phê duyệt bồi thường mới được chi trả.");

        var effectivePayeeType = string.IsNullOrWhiteSpace(payeeType) ? "Garage" : payeeType.Trim();
        var hasBank = !string.IsNullOrWhiteSpace(c.Policy.LienholderBank);
        var released = lienholderReleased || c.LienholderReleased || !string.IsNullOrWhiteSpace(lienholderReleaseRef);

        if (hasBank && string.Equals(effectivePayeeType, "Customer", StringComparison.OrdinalIgnoreCase) && !released)
        {
            return (false, $"Hợp đồng đang thụ hưởng Ngân hàng {c.Policy.LienholderBank}. Phải có xác nhận Giải chấp Ngân hàng mới được chi trả cho Chủ xe (hoặc chọn chi trả trực tiếp cho Xưởng/Gara).");
        }

        c.Status = ClaimStatus.Paid;
        c.PaidAt = DateTime.Now;
        c.PayoutRefNo = string.IsNullOrWhiteSpace(refNo) ? $"UNC-{DateTime.Now:yyMMddHHmm}" : refNo.Trim();
        c.PayeeType = effectivePayeeType;
        c.PayeeName = string.IsNullOrWhiteSpace(payeeName)
            ? (effectivePayeeType == "Garage" ? (c.GarageName ?? "Xưởng liên kết") : effectivePayeeType == "Bank" ? c.Policy.LienholderBank : c.Policy.CustomerName)
            : payeeName.Trim();
        c.LienholderReleased = released;
        if (!string.IsNullOrWhiteSpace(lienholderReleaseRef)) c.LienholderReleaseRef = lienholderReleaseRef.Trim();

        await db.SaveChangesAsync();
        return (true, $"Đã chi trả bồi thường thành công ({c.PayoutRefNo}).");
    }

    public async Task<(bool ok, string msg)> SetClaimStatusAsync(int claimId, ClaimStatus st)
    {
        if (st == ClaimStatus.Approved) return await AssessClaimAsync(claimId, true, null, null, null, false);
        if (st == ClaimStatus.Rejected) return await AssessClaimAsync(claimId, false, 0, null, null, false);
        if (st == ClaimStatus.Paid) return await PayoutClaimAsync(claimId, null);
        return (false, "Chuyển trạng thái bồi thường không hợp lệ.");
    }

    public async Task<InsDash> DashboardAsync()
    {
        // KHÔNG ghi DB trong GET request!
        var policies = await db.Policies.AsNoTracking().ToListAsync();
        var claims = await db.Claims.AsNoTracking().ToListAsync();
        var monthStart = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        var premium = (await db.Receipts.AsNoTracking()
            .Where(r => r.PaidAt >= monthStart && r.Amount > 0)
            .Select(r => r.Amount)
            .ToListAsync()).Sum();
        var byType = policies.GroupBy(p => p.Type).Select(g => (g.Key, g.Count())).ToList();
        var today = DateTime.Today;
        return new InsDash(
            policies.Count(p => p.Status == PolicyStatus.Active),
            policies.Count(p => p.Status == PolicyStatus.Active && p.EndDate.Date <= today.AddDays(30) && p.EndDate.Date >= today),
            claims.Count(c => c.Status is ClaimStatus.FNOL_Filed or ClaimStatus.LossSurvey or ClaimStatus.GarageEstimate or ClaimStatus.Approved),
            premium,
            policies.Count,
            byType,
            policies.Count(p => p.Status == PolicyStatus.Active && p.EndDate.Date <= today.AddDays(60) && p.EndDate.Date >= today),
            policies.Count(p => p.UnderwritingStatus == UnderwritingStatus.Pending && p.Status != PolicyStatus.Cancelled),
            policies.Count(p => p.ProductCategory != "MarineCargo"),
            policies.Count(p => p.ProductCategory == "MarineCargo"));
    }

    public async Task<CommissionLossRatioReportDto> GetCommissionLossRatioReportAsync(DateTime? from = null, DateTime? to = null, int? insurerId = null)
    {
        var insurers = await db.Insurers.AsNoTracking().OrderBy(i => i.Name).ToListAsync();
        var policiesQuery = db.Policies.AsNoTracking()
            .Include(p => p.Insurer)
            .Include(p => p.Receipts)
            .Include(p => p.Claims)
            .AsQueryable();

        if (insurerId.HasValue && insurerId.Value > 0)
            policiesQuery = policiesQuery.Where(p => p.InsurerId == insurerId.Value);
        if (from.HasValue)
            policiesQuery = policiesQuery.Where(p => p.StartDate >= from.Value.Date);
        if (to.HasValue)
            policiesQuery = policiesQuery.Where(p => p.StartDate <= to.Value.Date);

        var policies = await policiesQuery.ToListAsync();
        var allClaims = policies.SelectMany(p => p.Claims).ToList();
        var today = DateTime.Today;

        decimal CalcEarned(Policy p)
        {
            if (p.Status is not (PolicyStatus.Active or PolicyStatus.Expired)) return 0m;
            var net = p.NetPremiumBeforeVat > 0 ? p.NetPremiumBeforeVat : Math.Round(p.Premium / 1.1m, 0);
            var totalDays = Math.Max(1, (p.EndDate.Date - p.StartDate.Date).Days);
            var elapsed = Math.Clamp((today - p.StartDate.Date).Days, 1, totalDays);
            return Math.Round(net * (elapsed / (decimal)totalDays), 0);
        }

        decimal CalcCollected(Policy p) => p.Receipts.Where(r => !r.IsVoided && r.Amount > 0).Sum(r => r.Amount);
        decimal CalcIncurred(IEnumerable<Claim> cs) => cs.Where(c => c.Status != ClaimStatus.Rejected).Sum(c => c.AssessedAmount ?? c.NetApprovedAmount ?? c.ClaimAmount);
        decimal CalcPaidClaims(IEnumerable<Claim> cs) => cs.Where(c => c.Status == ClaimStatus.Paid).Sum(c => c.AssessedAmount ?? c.NetApprovedAmount ?? c.ClaimAmount);

        var byInsurer = new List<InsurerBiRowDto>();
        foreach (var ins in insurers.Where(i => !insurerId.HasValue || insurerId.Value == 0 || i.Id == insurerId.Value))
        {
            var insPolicies = policies.Where(p => p.InsurerId == ins.Id).ToList();
            var insClaims = insPolicies.SelectMany(p => p.Claims).ToList();
            var writtenPolicies = insPolicies.Where(p => p.Status is PolicyStatus.Active or PolicyStatus.Expired).ToList();

            var gwp = writtenPolicies.Sum(p => p.Premium);
            var collected = insPolicies.Sum(CalcCollected);
            var earned = writtenPolicies.Sum(CalcEarned);
            var incurred = CalcIncurred(insClaims);
            var paidClm = CalcPaidClaims(insClaims);
            var lossRatio = earned > 0 ? Math.Round(incurred / earned * 100m, 1) : 0m;

            var netBase = writtenPolicies.Sum(p => p.NetPremiumBeforeVat > 0 ? p.NetPremiumBeforeVat : Math.Round(p.Premium / 1.1m, 0));
            var grossComm = Math.Round(netBase * (ins.CommissionRatePct / 100m), 0);
            var agentShare = Math.Round(grossComm * AgentShareRate, 0);
            var netMargin = grossComm - agentShare;

            byInsurer.Add(new InsurerBiRowDto(
                ins.Id, ins.Code, ins.Name, ins.CommissionRatePct, ins.CommissionRatePct <= Tt67MaxCommissionPct,
                insPolicies.Count, insPolicies.Count(p => p.Status == PolicyStatus.Active),
                gwp, collected, earned, insClaims.Count(c => c.Status != ClaimStatus.Rejected), incurred, paidClm,
                lossRatio, lossRatio > 65m, grossComm, agentShare, netMargin));
        }

        var byType = Enum.GetValues<InsuranceType>().Select(t =>
        {
            var tp = policies.Where(p => p.Type == t).ToList();
            var wp = tp.Where(p => p.Status is PolicyStatus.Active or PolicyStatus.Expired).ToList();
            var gwp = wp.Sum(p => p.Premium);
            var earned = wp.Sum(CalcEarned);
            var inc = CalcIncurred(tp.SelectMany(p => p.Claims));
            var lr = earned > 0 ? Math.Round(inc / earned * 100m, 1) : 0m;
            return new TypeBiRowDto((int)t, Ui.Type(t), tp.Count, gwp, earned, inc, lr);
        }).ToList();

        var totalGwp = byInsurer.Sum(x => x.Gwp);
        var totalCollected = byInsurer.Sum(x => x.CollectedPremium);
        var totalRefunded = policies.Sum(p => p.RefundAmount);
        var totalEarned = byInsurer.Sum(x => x.EarnedPremium);
        var totalIncurred = byInsurer.Sum(x => x.IncurredClaims);
        var totalPaidClm = byInsurer.Sum(x => x.PaidClaims);
        var totalLossRatio = totalEarned > 0 ? Math.Round(totalIncurred / totalEarned * 100m, 1) : 0m;
        var totalGrossComm = byInsurer.Sum(x => x.GrossCommission);
        var totalAgentShare = byInsurer.Sum(x => x.AgentShareCommission);
        var totalNetMargin = byInsurer.Sum(x => x.NetBrokerageMargin);

        // Renewal Retention %
        var renewedParents = policies.Where(p => p.ParentPolicyId.HasValue && p.Status != PolicyStatus.Cancelled).Select(p => p.ParentPolicyId!.Value).ToHashSet();
        var renewalPool = policies.Where(p => p.EndDate.Date <= today.AddDays(60) && p.Status is PolicyStatus.Active or PolicyStatus.Expired).ToList();
        var retentionPct = renewalPool.Count > 0
            ? Math.Round(renewalPool.Count(p => renewedParents.Contains(p.Id) || p.RenewalOutcome == "Renewed") * 100m / renewalPool.Count, 1)
            : 0m;

        // Claims SLA % (xử lý <= 5 ngày)
        var settledClaims = allClaims.Where(c => c.AssessedAt.HasValue || c.PaidAt.HasValue).ToList();
        var slaOnTime = settledClaims.Count(c => ((c.PaidAt ?? c.AssessedAt!.Value) - c.CreatedAt).TotalDays <= 5.0);
        var slaPct = settledClaims.Count > 0 ? Math.Round(slaOnTime * 100m / settledClaims.Count, 1) : 100m;
        var avgDays = settledClaims.Count > 0
            ? Math.Round(settledClaims.Average(c => Math.Max(0.1, ((c.PaidAt ?? c.AssessedAt!.Value) - c.CreatedAt).TotalDays)), 1)
            : 0.0;

        // High risk alerts (policies where incurred claims > 65% of premium)
        var riskAlerts = policies
            .Select(p =>
            {
                var inc = CalcIncurred(p.Claims);
                var lr = p.Premium > 0 ? Math.Round(inc / p.Premium * 100m, 1) : 0m;
                return new HighRiskPolicyAlertDto(p.Id, p.Code, p.CustomerName, p.VehiclePlate, p.Insurer?.Name ?? "", p.Premium, inc, lr,
                    lr > 100m ? "Bồi thường vượt 100% phí thu" : "Loss Ratio vượt ngưỡng 65%");
            })
            .Where(x => x.LossRatioPct > 65m)
            .OrderByDescending(x => x.LossRatioPct)
            .ToList();

        return new CommissionLossRatioReportDto(
            from, to, policies.Count, policies.Count(p => p.Status == PolicyStatus.Active),
            totalGwp, totalCollected, totalRefunded, totalEarned, totalIncurred, totalPaidClm,
            totalLossRatio, byInsurer.Count(x => x.HighLossAlert),
            totalGrossComm, totalAgentShare, totalNetMargin, Tt67MaxCommissionPct,
            retentionPct, slaPct, avgDays, byInsurer, byType, riskAlerts);
    }
}
