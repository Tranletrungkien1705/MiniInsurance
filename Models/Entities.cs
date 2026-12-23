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
    public decimal AutoUwMaxSumInsured { get; set; } = 1_500_000_000m;
    public int RenewalLeadDays { get; set; } = 45;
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

/// <summary>Công ty bảo hiểm đối tác.</summary>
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
    public int SettlementCycleDays { get; set; } = 15;
    public string? BankAccountNo { get; set; }
    public string? BankName { get; set; }
    public bool IsDefault { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime? UpdatedAt { get; set; }
}

/// <summary>Hợp đồng bảo hiểm xe / hàng hóa.</summary>
public class Policy : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string Code { get; set; } = "";
    public int? CustomerId { get; set; }
    public int? VehicleId { get; set; }
    public int? AgentId { get; set; }
    public string CustomerName { get; set; } = "";
    public string? CustomerPhone { get; set; }
    public string VehiclePlate { get; set; } = "";
    public string? VehicleModel { get; set; }
    public int VehicleYear { get; set; } = DateTime.Today.Year;
    public int InsurerId { get; set; }
    public InsuranceType Type { get; set; }
    public decimal SumInsured { get; set; }
    public decimal Premium { get; set; }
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
    public string? CertificateQrToken { get; set; }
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

    public decimal Paid => Receipts.Where(r => !r.IsVoided).Sum(r => r.Amount);
    public bool IsExpiringSoon => Status == PolicyStatus.Active && EndDate.Date <= DateTime.Today.AddDays(30) && EndDate.Date >= DateTime.Today;
    public int DaysToExpiry => (EndDate.Date - DateTime.Today).Days;
}

/// <summary>Biên nhận thu phí / tạm thu / hoàn phí / đảo bút toán.</summary>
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
    public bool IsVoided { get; set; }
    public string? VoidedBy { get; set; }
    public DateTime? VoidedAt { get; set; }
    public string? VoidReason { get; set; }
    public string? EinvoiceNo { get; set; }
    public string? EinvoiceLookupCode { get; set; }
    public Policy Policy { get; set; } = null!;
}

/// <summary>Yêu cầu bồi thường (5 giai đoạn + Thế quyền + SLA + Fraud RiskScore).</summary>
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
    /// <summary>Ảnh hiện trường tải lên, mảng JSON [{ id, title, tag, sub, src }].</summary>
    public string? EvidenceJson { get; set; }
    public string? GarageName { get; set; }
    public decimal DepreciationPct { get; set; }
    public decimal DepreciationAmount { get; set; }
    public decimal FaultRatioPct { get; set; } = 100m;
    public decimal DeductibleApplied { get; set; } = 500_000m;
    public decimal PenaltyDeductionAmount { get; set; }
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

    // Wave 2-3 Subrogation, Repair Invoice, SLA & Fraud Risk
    public string? RepairInvoiceNo { get; set; }
    public string? SubrogationStatus { get; set; } // None | SubrogationPending | SubrogationRecovered
    public decimal SubrogationExpected { get; set; }
    public decimal SubrogationRecovered { get; set; }
    public string? SubrogationNote { get; set; }
    public int RiskScore { get; set; }
    public DateTime? SlaDueAt { get; set; }
    public DateTime? ClosedAt { get; set; }

    public Policy Policy { get; set; } = null!;
    public List<ClaimEstimateItem> EstimateItems { get; set; } = [];
}

/// <summary>Chi tiết hạng mục báo giá sửa chữa xưởng (Garage Estimate Line).</summary>
public class ClaimEstimateItem : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int ClaimId { get; set; }
    public string ItemType { get; set; } = "Phụ tùng";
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

// ===== WAVE 2 & WAVE 3 ENTERPRISE MASTER ENTITIES =====

/// <summary>Master Khách hàng / Chủ xe (KYC & NĐ 13/2023).</summary>
public class Customer : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string CustomerCode { get; set; } = "";
    public string CustomerType { get; set; } = "Individual"; // Individual | Corporate
    public string FullName { get; set; } = "";
    public string IdentityOrTaxNo { get; set; } = "";
    public string Phone { get; set; } = "";
    public string? Email { get; set; }
    public string? Address { get; set; }
    public string? ProvinceCity { get; set; }
    public string KycStatus { get; set; } = "Verified"; // Unverified | Verified
    public string CustomerTier { get; set; } = "Standard"; // Standard | VIP | FleetCorporate
    public DateTime? ConsentPersonalDataAt { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Master Phương tiện & Số khung VIN.</summary>
public class Vehicle : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int? CustomerId { get; set; }
    public string PlateNumber { get; set; } = "";
    public string NormalizedPlate { get; set; } = "";
    public string? VinNumber { get; set; }
    public string? EngineNumber { get; set; }
    public string Brand { get; set; } = "Hyundai";
    public string Model { get; set; } = "";
    public int ManufactureYear { get; set; } = DateTime.Today.Year;
    public string VehicleCategory { get; set; } = "SedanUnder6"; // SedanUnder6 | SuvMpv6To11 | Pickup | ElectricVehicle | TruckUnder3T
    public string UsageType { get; set; } = "NonCommercial"; // NonCommercial | RideHailingTaxi | CommercialCargo
    public int SeatCount { get; set; } = 5;
    public decimal EstimatedMarketValue { get; set; }
    public int CurrentNcbLevel { get; set; }
    public bool IsElectricVehicle { get; set; }
    public bool IsBlacklisted { get; set; }
    public string? BlacklistReason { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Master Biểu phí Sản phẩm Bảo hiểm (NĐ 67/2023 & Vật chất).</summary>
public class ProductTariff : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int InsurerId { get; set; }
    public string ProductCode { get; set; } = "";
    public string ProductName { get; set; } = "";
    public InsuranceType InsuranceType { get; set; } = InsuranceType.PhysicalDamage;
    public string VehicleCategory { get; set; } = "SedanUnder6";
    public string UsageType { get; set; } = "NonCommercial";
    public int MinVehicleAge { get; set; }
    public int MaxVehicleAge { get; set; } = 15;
    public decimal FixedNetPremium { get; set; }
    public decimal BaseRatePct { get; set; } = 1.40m;
    public decimal MinPremium { get; set; } = 437_000m;
    public decimal VatRatePct { get; set; } = 10.0m;
    public decimal MotorFundPct { get; set; } = 1.0m;
    public DateTime EffectiveFrom { get; set; } = DateTime.Today;
    public bool IsActive { get; set; } = true;
}

/// <summary>Master Điều khoản Bổ sung (ĐKBS) & Mức Khấu trừ.</summary>
public class CoverageRider : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public int? InsurerId { get; set; }
    public InsuranceType ApplicableType { get; set; } = InsuranceType.PhysicalDamage;
    public string PricingMode { get; set; } = "PercentOfSumInsured"; // PercentOfSumInsured | FixedAmount
    public decimal RateOrAmount { get; set; } = 0.10m;
    public decimal MinFee { get; set; }
    public decimal DeductibleLevel { get; set; } = 500_000m;
    public string? CoverageSummary { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>Master Tư vấn viên, Đại lý con & Chứng chỉ BTC (TT67/2023).</summary>
public class BrokerAgent : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string AgentCode { get; set; } = "";
    public string FullName { get; set; } = "";
    public string Phone { get; set; } = "";
    public string? Email { get; set; }
    public string ChannelType { get; set; } = "ShowroomStaff"; // InternalSales | ShowroomStaff | CollaboratorCTV | SubAgency
    public string AgentLicenseNo { get; set; } = "";
    public DateTime? LicenseExpiryDate { get; set; }
    public string? TaxCode { get; set; }
    public string? BankAccountNo { get; set; }
    public string? BankName { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Master Gara & Xưởng Sửa chữa Bảo lãnh (Liên kết MiniService).</summary>
public class Garage : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string GarageCode { get; set; } = "";
    public string Name { get; set; } = "";
    public string GarageTier { get; set; } = "AuthorizedOEM"; // AuthorizedOEM | PartnerStandard | External
    public string? ProvinceCity { get; set; }
    public string? Address { get; set; }
    public string? Hotline { get; set; }
    public string? ServiceAdvisorName { get; set; }
    public string? TaxCode { get; set; }
    public string? BankAccountNo { get; set; }
    public string? BankName { get; set; }
    public bool IsLinkedMiniService { get; set; } = true;
    public string? MiniServiceEndpoint { get; set; }
    public bool HasDirectGuarantee { get; set; } = true;
    public decimal StandardLaborRate { get; set; } = 350_000m;
    public decimal PartsDiscountPct { get; set; } = 5.0m;
    public decimal AvgRepairTatDays { get; set; } = 3.2m;
    public bool IsActive { get; set; } = true;
}

/// <summary>Master Ngân hàng Thụ hưởng (Lienholder).</summary>
public class BankLienholder : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string BankCode { get; set; } = "";
    public string BankName { get; set; } = "";
    public string? BranchName { get; set; }
    public string? LienContactName { get; set; }
    public string? LienContactEmail { get; set; }
    public string? Hotline { get; set; }
    public string StandardLienClause { get; set; } = "";
    public decimal RequireReleaseOverAmount { get; set; } = 10_000_000m;
    public bool IsActive { get; set; } = true;
}

/// <summary>Master Cấu hình Biểu Hoa hồng Đại lý (Trần TT67/2023/TT-BTC).</summary>
public class CommissionScheme : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int InsurerId { get; set; }
    public InsuranceType InsuranceType { get; set; } = InsuranceType.PhysicalDamage;
    public string ChannelType { get; set; } = "ShowroomStaff";
    public decimal InsurerCommissionPct { get; set; } = 15.0m;
    public decimal LegalCapPct { get; set; } = 20.0m;
    public decimal AgentSharePct { get; set; } = 40.0m; // % trên hoa hồng hoặc % chia lại TVV
    public decimal ManagerOverridePct { get; set; } = 5.0m;
    public int ClawbackWindowDays { get; set; } = 365;
    public DateTime EffectiveFrom { get; set; } = DateTime.Today;
    public bool IsActive { get; set; } = true;
}

/// <summary>Sửa đổi bổ sung Hợp đồng (Endorsement / Phụ lục SĐBS).</summary>
public class PolicyEndorsement : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int PolicyId { get; set; }
    public string Code { get; set; } = "";
    public string EndorsementType { get; set; } = "PlateNumberUpdate"; // PlateNumberUpdate | OwnershipTransfer | SumInsuredOrRiderChange | LienholderUpdate
    public DateTime EffectiveDate { get; set; } = DateTime.Today;
    public string BeforeSummary { get; set; } = "";
    public string AfterSummary { get; set; } = "";
    public string? NewPlate { get; set; }
    public string? NewCustomerName { get; set; }
    public decimal? NewSumInsured { get; set; }
    public string? NewLienholderBank { get; set; }
    public decimal DeltaPremium { get; set; }
    public string Status { get; set; } = "PendingUW"; // Draft | PendingUW | Approved | Issued | Rejected
    public string? ApprovedBy { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Tác vụ Phễu Tái tục (Renewal Workflow T-45 -> Won/Lost).</summary>
public class RenewalTask : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int PolicyId { get; set; }
    public int? AgentId { get; set; }
    public DateTime DueDate { get; set; }
    public string Stage { get; set; } = "Scheduled_T45"; // Scheduled_T45 | Quoting_NCB | Contacted_T30 | FollowUp_T15 | Urgent_T7 | Won_Renewed | Lost
    public int ProposedNcbLevel { get; set; }
    public decimal QuotedRenewalPremium { get; set; }
    public string? OutcomeReason { get; set; }
    public int? RenewedPolicyId { get; set; }
    public DateTime? LastContactedAt { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Sổ cái Hoa hồng Môi giới & Thu hồi Clawback.</summary>
public class CommissionLedger : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int PolicyId { get; set; }
    public int? ReceiptId { get; set; }
    public int InsurerId { get; set; }
    public int? AgentId { get; set; }
    public string Code { get; set; } = "";
    public decimal NetPremiumBase { get; set; }
    public decimal GrossCommissionAmount { get; set; }
    public decimal AgentShareAmount { get; set; }
    public decimal ClawbackAmount { get; set; }
    public string Status { get; set; } = "Accrued"; // Accrued | Payable | Settled | ClawedBack
    public int? BordereauId { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Bảng kê Đối soát & Nộp phí Hãng Bảo hiểm (Bordereaux).</summary>
public class InsurerBordereau : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int InsurerId { get; set; }
    public string Code { get; set; } = "";
    public DateTime PeriodFrom { get; set; }
    public DateTime PeriodTo { get; set; }
    public int PolicyCount { get; set; }
    public decimal TotalCollected { get; set; }
    public decimal RetainedCommission { get; set; }
    public decimal NetPayableToInsurer { get; set; }
    public string Status { get; set; } = "Draft"; // Draft | SubmittedToInsurer | Reconciled | Remitted
    public string? RemittedRefNo { get; set; }
    public DateTime? RemittedAt { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Nhật ký Kiểm toán Nghiệp vụ (Audit Log bất biến).</summary>
public class AuditLog : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string EntityName { get; set; } = "";
    public string EntityId { get; set; } = "";
    public string Action { get; set; } = "";
    public string ActorName { get; set; } = "System";
    public string ActorRole { get; set; } = "Admin";
    public string Summary { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Hàng đợi Tích hợp Liên ứng dụng (Outbox Pattern + Idempotency).</summary>
public class IntegrationOutbox : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string TargetApp { get; set; } = ""; // MiniShowroom | MiniService | QinvoiceLite | MiniSSO
    public string EventType { get; set; } = "";
    public string IdempotencyKey { get; set; } = "";
    public string PayloadJson { get; set; } = "{}";
    public string? ResponseJson { get; set; }
    public string Status { get; set; } = "Processed"; // Processed | Pending | Failed
    public int RetryCount { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
