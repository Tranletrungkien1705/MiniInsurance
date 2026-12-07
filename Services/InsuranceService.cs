using Microsoft.EntityFrameworkCore;
using MiniInsurance.Data;
using MiniInsurance.Models;

namespace MiniInsurance.Services;

public record InsDash(int Active, int ExpiringSoon, int OpenClaims, decimal PremiumMonth, int Policies,
    List<(InsuranceType Type, int Count)> ByType);

public record PremiumCalcResult(decimal SumInsured, decimal Premium, decimal RatePercent, int TermMonths, string FormulaNote);

public interface IInsuranceService
{
    Task<List<Insurer>> InsurersAsync();
    Task<int> CreateInsurerAsync(Insurer i);
    Task<List<Policy>> PoliciesAsync(PolicyStatus? status, string? q);
    Task<Policy?> GetPolicyAsync(int id);
    Task<Policy?> GetByPlateAsync(string plate);
    PremiumCalcResult CalculatePremium(InsuranceType type, decimal sumInsured, int vehicleYear, int termMonths = 12);
    Task<int> CreatePolicyAsync(Policy p);
    Task<(bool ok, string msg)> UnderwriteAsync(int policyId, bool approve, string? by, string? note);
    Task<(bool ok, string msg)> AddReceiptAsync(int policyId, decimal amount, string method);
    Task CancelPolicyAsync(int id);
    Task<List<Claim>> ClaimsAsync(ClaimStatus? status, string? q);
    Task<Claim?> GetClaimAsync(int id);
    Task<int> FileClaimAsync(int policyId, DateTime incidentDate, string desc, decimal amount);
    Task<(bool ok, string msg)> AssessClaimAsync(int claimId, bool approve, decimal? assessedAmount, string? note, string? by);
    Task<(bool ok, string msg)> PayoutClaimAsync(int claimId, string? refNo);
    Task<(bool ok, string msg)> SetClaimStatusAsync(int claimId, ClaimStatus st);
    Task<InsDash> DashboardAsync();
}

public class InsuranceService(AppDbContext db) : IInsuranceService
{
    public Task<List<Insurer>> InsurersAsync() => db.Insurers.OrderBy(i => i.Name).ToListAsync();
    public async Task<int> CreateInsurerAsync(Insurer i)
    {
        if (string.IsNullOrWhiteSpace(i.Code)) i.Code = $"BH{await db.Insurers.CountAsync() + 1:D2}";
        db.Insurers.Add(i); await db.SaveChangesAsync(); return i.Id;
    }

    private async Task ExpireSweepAsync()
    {
        var stale = await db.Policies.Where(p => p.Status == PolicyStatus.Active && p.EndDate < DateTime.Today).ToListAsync();
        if (stale.Count > 0) { foreach (var p in stale) p.Status = PolicyStatus.Expired; await db.SaveChangesAsync(); }
    }

    public async Task<List<Policy>> PoliciesAsync(PolicyStatus? status, string? q)
    {
        await ExpireSweepAsync();
        var query = db.Policies.Include(p => p.Insurer).Include(p => p.Receipts).AsQueryable();
        if (status.HasValue) query = query.Where(p => p.Status == status.Value);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var kw = $"%{q.Trim()}%";
            query = query.Where(p => EF.Functions.Like(p.Code, kw) || EF.Functions.Like(p.VehiclePlate, kw) || EF.Functions.Like(p.CustomerName, kw));
        }
        var list = await query.ToListAsync();
        return list.OrderByDescending(p => p.CreatedAt).ToList();
    }

    public Task<Policy?> GetPolicyAsync(int id) =>
        db.Policies.Include(p => p.Insurer).Include(p => p.Receipts).Include(p => p.Claims).FirstOrDefaultAsync(p => p.Id == id);

    public Task<Policy?> GetByPlateAsync(string plate) =>
        db.Policies.Include(p => p.Insurer).Where(p => p.VehiclePlate == plate.Trim())
          .OrderByDescending(p => p.EndDate).FirstOrDefaultAsync();

    public PremiumCalcResult CalculatePremium(InsuranceType type, decimal sumInsured, int vehicleYear, int termMonths = 12)
    {
        var months = Math.Clamp(termMonths, 1, 36);
        var age = Math.Max(0, DateTime.Today.Year - (vehicleYear > 1990 ? vehicleYear : DateTime.Today.Year));
        decimal ratePct;
        string note;
        switch (type)
        {
            case InsuranceType.CompulsoryTPL:
                ratePct = 0.48m;
                var baseTpl = sumInsured > 0 ? Math.Max(480_700m, Math.Round(sumInsured * 0.0048m, 0)) : 480_700m;
                var tplPrem = Math.Round(baseTpl * (months / 12m), 0);
                return new PremiumCalcResult(sumInsured, tplPrem, ratePct, months, "Biểu phí TNDS bắt buộc theo Thông tư BTC");
            case InsuranceType.PhysicalDamage:
                ratePct = age <= 2 ? 1.35m : age <= 5 ? 1.50m : 1.70m;
                note = $"Tỷ lệ vật chất {ratePct:0.00}% (tuổi xe {age} năm, kỳ hạn {months} tháng)";
                break;
            default:
                ratePct = 0.60m;
                note = $"Tai nạn người ngồi trên xe {ratePct:0.00}%";
                break;
        }
        var prem = Math.Round(sumInsured * (ratePct / 100m) * (months / 12m), 0);
        return new PremiumCalcResult(sumInsured, prem, ratePct, months, note);
    }

    public async Task<int> CreatePolicyAsync(Policy p)
    {
        if (p.Premium <= 0 && p.SumInsured > 0)
            p.Premium = CalculatePremium(p.Type, p.SumInsured, p.VehicleYear).Premium;
        p.Code = $"HDBH{DateTime.Now:yyMM}-{await db.Policies.CountAsync() + 1:D4}";
        p.Status = PolicyStatus.Quoted;
        p.UnderwritingStatus = UnderwritingStatus.Pending;
        db.Policies.Add(p); await db.SaveChangesAsync(); return p.Id;
    }

    public async Task<(bool ok, string msg)> UnderwriteAsync(int policyId, bool approve, string? by, string? note)
    {
        var p = await db.Policies.FirstOrDefaultAsync(x => x.Id == policyId);
        if (p == null) return (false, "Không tìm thấy hợp đồng.");
        if (p.Status == PolicyStatus.Cancelled) return (false, "Hợp đồng đã hủy.");
        p.UnderwritingStatus = approve ? UnderwritingStatus.Approved : UnderwritingStatus.Rejected;
        p.UnderwrittenBy = string.IsNullOrWhiteSpace(by) ? "Thẩm định viên" : by.Trim();
        p.UnderwrittenAt = DateTime.Now;
        p.UnderwritingNote = note?.Trim();
        if (!approve) p.Status = PolicyStatus.Cancelled;
        await db.SaveChangesAsync();
        return (true, approve ? "Đã duyệt thẩm định (Underwriting Approved)." : "Đã từ chối thẩm định & hủy đơn.");
    }

    public async Task<(bool ok, string msg)> AddReceiptAsync(int policyId, decimal amount, string method)
    {
        if (amount <= 0) return (false, "Số tiền thu phí phải > 0.");
        var p = await db.Policies.Include(x => x.Receipts).FirstOrDefaultAsync(x => x.Id == policyId);
        if (p == null) return (false, "Không tìm thấy hợp đồng.");
        if (p.Status == PolicyStatus.Cancelled) return (false, "Hợp đồng đã hủy.");
        if (p.UnderwritingStatus == UnderwritingStatus.Rejected) return (false, "Hợp đồng bị từ chối thẩm định — không thể thu phí.");
        db.Receipts.Add(new Receipt { PolicyId = policyId, Amount = amount, Method = method });
        // Đủ phí → tự động duyệt thẩm định nếu đang chờ & kích hoạt hợp đồng.
        if (p.Paid + amount >= p.Premium && p.Status == PolicyStatus.Quoted)
        {
            p.Status = PolicyStatus.Active;
            if (p.UnderwritingStatus == UnderwritingStatus.Pending)
            {
                p.UnderwritingStatus = UnderwritingStatus.Approved;
                p.UnderwrittenAt ??= DateTime.Now;
                p.UnderwrittenBy ??= "Hệ thống thu phí";
            }
        }
        await db.SaveChangesAsync();
        return (true, "Đã ghi biên nhận thu phí.");
    }

    public async Task CancelPolicyAsync(int id)
    {
        var p = await db.Policies.FirstOrDefaultAsync(x => x.Id == id) ?? throw new KeyNotFoundException();
        p.Status = PolicyStatus.Cancelled; await db.SaveChangesAsync();
    }

    public async Task<List<Claim>> ClaimsAsync(ClaimStatus? status, string? q)
    {
        var query = db.Claims.Include(c => c.Policy).ThenInclude(p => p.Insurer).AsQueryable();
        if (status.HasValue) query = query.Where(c => c.Status == status.Value);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var kw = $"%{q.Trim()}%";
            query = query.Where(c => EF.Functions.Like(c.Code, kw) || EF.Functions.Like(c.Policy.Code, kw) || EF.Functions.Like(c.Policy.VehiclePlate, kw) || EF.Functions.Like(c.Policy.CustomerName, kw));
        }
        var list = await query.ToListAsync();
        return list.OrderByDescending(c => c.CreatedAt).ToList();
    }

    public Task<Claim?> GetClaimAsync(int id) =>
        db.Claims.Include(c => c.Policy).ThenInclude(p => p.Insurer).FirstOrDefaultAsync(c => c.Id == id);

    public async Task<int> FileClaimAsync(int policyId, DateTime incidentDate, string desc, decimal amount)
    {
        var p = await db.Policies.FirstOrDefaultAsync(x => x.Id == policyId) ?? throw new KeyNotFoundException("Không tìm thấy hợp đồng.");
        if (p.Status != PolicyStatus.Active) throw new InvalidOperationException("Hợp đồng chưa/không còn hiệu lực — không thể lập yêu cầu bồi thường.");
        if (amount <= 0) throw new InvalidOperationException("Số tiền yêu cầu phải > 0.");
        var c = new Claim
        {
            PolicyId = policyId, IncidentDate = incidentDate, Description = desc, ClaimAmount = amount,
            Code = $"BT{DateTime.Now:yyMM}-{await db.Claims.CountAsync() + 1:D3}"
        };
        db.Claims.Add(c); await db.SaveChangesAsync(); return c.Id;
    }

    public async Task<(bool ok, string msg)> AssessClaimAsync(int claimId, bool approve, decimal? assessedAmount, string? note, string? by)
    {
        var c = await db.Claims.FirstOrDefaultAsync(x => x.Id == claimId);
        if (c == null) return (false, "Không tìm thấy yêu cầu bồi thường.");
        if (c.Status != ClaimStatus.Filed) return (false, "Chỉ hồ sơ đang ở trạng thái Đã khai báo mới được giám định.");
        if (approve && (assessedAmount ?? c.ClaimAmount) <= 0) return (false, "Số tiền giám định duyệt phải > 0.");
        c.Status = approve ? ClaimStatus.Approved : ClaimStatus.Rejected;
        c.AssessedAmount = approve ? (assessedAmount ?? c.ClaimAmount) : 0;
        c.AssessmentNote = note?.Trim();
        c.AssessedBy = string.IsNullOrWhiteSpace(by) ? "Giám định viên" : by.Trim();
        c.AssessedAt = DateTime.Now;
        await db.SaveChangesAsync();
        return (true, approve ? "Đã giám định & duyệt mức bồi thường." : "Đã từ chối yêu cầu bồi thường.");
    }

    public async Task<(bool ok, string msg)> PayoutClaimAsync(int claimId, string? refNo)
    {
        var c = await db.Claims.FirstOrDefaultAsync(x => x.Id == claimId);
        if (c == null) return (false, "Không tìm thấy yêu cầu bồi thường.");
        if (c.Status != ClaimStatus.Approved) return (false, "Chỉ hồ sơ đã duyệt mới được chi trả bồi thường.");
        c.Status = ClaimStatus.Paid;
        c.PaidAt = DateTime.Now;
        c.PayoutRefNo = string.IsNullOrWhiteSpace(refNo) ? $"UNC-{DateTime.Now:yyMMddHHmm}" : refNo.Trim();
        await db.SaveChangesAsync();
        return (true, "Đã chi trả bồi thường thành công.");
    }

    public async Task<(bool ok, string msg)> SetClaimStatusAsync(int claimId, ClaimStatus st)
    {
        if (st == ClaimStatus.Approved) return await AssessClaimAsync(claimId, true, null, null, null);
        if (st == ClaimStatus.Rejected) return await AssessClaimAsync(claimId, false, 0, null, null);
        if (st == ClaimStatus.Paid) return await PayoutClaimAsync(claimId, null);
        return (false, "Chuyển trạng thái bồi thường không hợp lệ.");
    }

    public async Task<InsDash> DashboardAsync()
    {
        await ExpireSweepAsync();
        var policies = await db.Policies.ToListAsync();
        var claims = await db.Claims.ToListAsync();
        var monthStart = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        var premium = (await db.Receipts.Where(r => r.PaidAt >= monthStart).Select(r => r.Amount).ToListAsync()).Sum();
        var byType = policies.GroupBy(p => p.Type).Select(g => (g.Key, g.Count())).ToList();
        return new InsDash(
            policies.Count(p => p.Status == PolicyStatus.Active),
            policies.Count(p => p.Status == PolicyStatus.Active && p.EndDate <= DateTime.Today.AddDays(30) && p.EndDate >= DateTime.Today),
            claims.Count(c => c.Status is ClaimStatus.Filed or ClaimStatus.Approved),
            premium, policies.Count, byType);
    }
}
