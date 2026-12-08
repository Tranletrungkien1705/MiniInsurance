namespace MiniInsurance.Models;

public class Org
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Code { get; set; } = "";
    public string? TaxCode { get; set; }
    public string? Address { get; set; }
    public string ApiKey { get; set; } = "";
    public decimal ClaimApprovalLimitL1 { get; set; } = 30_000_000m;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

public interface IOrgOwned { Guid OrgId { get; set; } }

/// <summary>Loại bảo hiểm xe.</summary>
public enum InsuranceType { CompulsoryTPL = 0, PhysicalDamage = 1, PassengerAccident = 2 }
public enum PolicyStatus { Quoted = 0, Active = 1, Expired = 2, Cancelled = 3 }
public enum UnderwritingStatus { Pending = 0, Approved = 1, Rejected = 2 }

/// <summary>Máy trạng thái 5 bước bồi thường: FNOL_Filed -> LossSurvey -> GarageEstimate -> Approved -> Paid (+ Rejected).</summary>
public enum ClaimStatus
{
    FNOL_Filed = 0,
    Approved = 1,
    Rejected = 2,
    Paid = 3,
    LossSurvey = 4,
    GarageEstimate = 5
}

/// <summary>Công ty bảo hiểm.</summary>
public class Insurer : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Hotline { get; set; }
    public string? TaxCode { get; set; }
    public string? ClaimsHotline { get; set; }
    public decimal CommissionRatePct { get; set; } = 15.0m;
    public bool IsDefault { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime? UpdatedAt { get; set; }
}

/// <summary>Hợp đồng bảo hiểm xe.</summary>
public class Policy : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string Code { get; set; } = "";
    public string CustomerName { get; set; } = "";
    public string? CustomerPhone { get; set; }
    public string VehiclePlate { get; set; } = "";
    public string? VehicleModel { get; set; }
    public int VehicleYear { get; set; } = DateTime.Today.Year;
    public int InsurerId { get; set; }
    public InsuranceType Type { get; set; }
    public decimal SumInsured { get; set; }        // số tiền bảo hiểm
    public decimal Premium { get; set; }           // phí bảo hiểm
    public DateTime StartDate { get; set; } = DateTime.Today;
    public DateTime EndDate { get; set; } = DateTime.Today.AddYears(1);
    public PolicyStatus Status { get; set; } = PolicyStatus.Quoted;
    public UnderwritingStatus UnderwritingStatus { get; set; } = UnderwritingStatus.Pending;
    public string? UnderwrittenBy { get; set; }
    public DateTime? UnderwrittenAt { get; set; }
    public string? UnderwritingNote { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    // Enterprise & Renewal & NĐ 67/2023 fields
    public int? ParentPolicyId { get; set; }
    public string? LienholderBank { get; set; }
    public bool IsCommercialUse { get; set; }
    public int SeatCount { get; set; } = 5;
    public decimal DeductibleAmount { get; set; } = 500_000m;
    public int NcbLevel { get; set; }
    public decimal NcbDiscountPct { get; set; }
    public bool IncludesFloodClause { get; set; }
    public bool IncludesTheftClause { get; set; }
    public bool IncludesGenuineGarage { get; set; }
    public decimal NetPremiumBeforeVat { get; set; }
    public decimal VatAmount { get; set; }
    public decimal MotorFundAmount { get; set; }
    public string ProductCategory { get; set; } = "Motor";
    public int RenewalContactCount { get; set; }
    public DateTime? LastRenewalContactAt { get; set; }
    public string? LastRenewalContactNote { get; set; }
    public string? RenewalOutcome { get; set; }
    public DateTime? CancelledAt { get; set; }
    public string? CancelReason { get; set; }
    public decimal RefundAmount { get; set; }

    public Insurer Insurer { get; set; } = null!;
    public List<Receipt> Receipts { get; set; } = [];
    public List<Claim> Claims { get; set; } = [];

    public decimal Paid => Receipts.Sum(r => r.Amount);
    public bool IsExpiringSoon => Status == PolicyStatus.Active && EndDate.Date <= DateTime.Today.AddDays(30) && EndDate.Date >= DateTime.Today;
    public int DaysToExpiry => (EndDate.Date - DateTime.Today).Days;
}

/// <summary>Biên nhận thu phí / tạm thu / hoàn phí bảo hiểm.</summary>
public class Receipt : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int PolicyId { get; set; }
    public decimal Amount { get; set; }
    public string Method { get; set; } = "Tiền mặt";
    public string ReceiptType { get; set; } = "Payment"; // Payment | DepositOnHold | Refund
    public string? ReferenceNo { get; set; }
    public DateTime PaidAt { get; set; } = DateTime.Now;
    public Policy Policy { get; set; } = null!;
}

/// <summary>Yêu cầu bồi thường (5 giai đoạn FNOL -> Giám định -> Báo giá Gara -> Duyệt L1/L2 -> Chi trả).</summary>
public class Claim : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string Code { get; set; } = "";
    public int PolicyId { get; set; }
    public DateTime IncidentDate { get; set; } = DateTime.Today;
    public string Description { get; set; } = "";
    public decimal ClaimAmount { get; set; }
    public decimal? AssessedAmount { get; set; }
    public string? AssessmentNote { get; set; }
    public string? AssessedBy { get; set; }
    public DateTime? AssessedAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public string? PayoutRefNo { get; set; }
    public ClaimStatus Status { get; set; } = ClaimStatus.FNOL_Filed;
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    // 5-stage state machine metadata
    public string? SurveyorName { get; set; }
    public DateTime? SurveyAssignedAt { get; set; }
    public DateTime? SurveyCompletedAt { get; set; }
    public string? SurveyNote { get; set; }
    public bool PhotosChecked { get; set; }
    public string? GarageName { get; set; }
    public decimal DepreciationPct { get; set; }
    public decimal DepreciationAmount { get; set; }
    public decimal FaultRatioPct { get; set; } = 100m;
    public decimal DeductibleApplied { get; set; } = 500_000m;
    public decimal? EstimatedTotalAmount { get; set; }
    public decimal? NetApprovedAmount { get; set; }
    public int ApprovalLevel { get; set; } = 1;
    public string? ApprovedByL1 { get; set; }
    public DateTime? ApprovedAtL1 { get; set; }
    public string? ApprovedByL2 { get; set; }
    public DateTime? ApprovedAtL2 { get; set; }
    public string? PayeeType { get; set; } // Garage | Customer | Bank
    public string? PayeeName { get; set; }
    public bool LienholderReleased { get; set; }
    public string? LienholderReleaseRef { get; set; }

    public Policy Policy { get; set; } = null!;
    public List<ClaimEstimateItem> EstimateItems { get; set; } = [];
}

/// <summary>Chi tiết hạng mục báo giá sửa chữa xưởng (Garage Estimate Line).</summary>
public class ClaimEstimateItem : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int ClaimId { get; set; }
    public string ItemType { get; set; } = "Phụ tùng"; // Phụ tùng | Nhân công | Vật tư sơn
    public string PartName { get; set; } = "";
    public int Quantity { get; set; } = 1;
    public decimal ProposedAmount { get; set; }
    public decimal ApprovedAmount { get; set; }
    public decimal DepreciationPct { get; set; }
    public string? Note { get; set; }
    public Claim Claim { get; set; } = null!;
}

/// <summary>Bộ đếm sinh mã nghiệp vụ theo Org & kỳ.</summary>
public class CodeSequence : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string Prefix { get; set; } = "";
    public string PeriodKey { get; set; } = "";
    public int NextVal { get; set; } = 1;
}
