using Microsoft.EntityFrameworkCore;
using MiniInsurance.Models;

namespace MiniInsurance.Data;

public class AppDbContext : DbContext
{
    private readonly Guid _orgId;
    public AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenant) : base(options) => _orgId = tenant.OrgId;

    public DbSet<Org> Orgs => Set<Org>();
    public DbSet<Insurer> Insurers => Set<Insurer>();
    public DbSet<Policy> Policies => Set<Policy>();
    public DbSet<Receipt> Receipts => Set<Receipt>();
    public DbSet<Claim> Claims => Set<Claim>();
    public DbSet<ClaimEstimateItem> ClaimEstimateItems => Set<ClaimEstimateItem>();
    public DbSet<CodeSequence> CodeSequences => Set<CodeSequence>();

    // Wave 2-3 Master & Enterprise Entities
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Vehicle> Vehicles => Set<Vehicle>();
    public DbSet<ProductTariff> ProductTariffs => Set<ProductTariff>();
    public DbSet<CoverageRider> CoverageRiders => Set<CoverageRider>();
    public DbSet<BrokerAgent> BrokerAgents => Set<BrokerAgent>();
    public DbSet<Garage> Garages => Set<Garage>();
    public DbSet<BankLienholder> BankLienholders => Set<BankLienholder>();
    public DbSet<CommissionScheme> CommissionSchemes => Set<CommissionScheme>();
    public DbSet<PolicyEndorsement> PolicyEndorsements => Set<PolicyEndorsement>();
    public DbSet<RenewalTask> RenewalTasks => Set<RenewalTask>();
    public DbSet<CommissionLedger> CommissionLedgers => Set<CommissionLedger>();
    public DbSet<InsurerBordereau> InsurerBordereaux => Set<InsurerBordereau>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<IntegrationOutbox> IntegrationOutboxes => Set<IntegrationOutbox>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        if (Database.IsNpgsql()) b.HasDefaultSchema("miniinsurance");

        b.Entity<Org>(e =>
        {
            e.HasIndex(x => x.ApiKey).IsUnique();
            e.Property(x => x.ClaimApprovalLimitL1).HasPrecision(18, 2);
            e.Property(x => x.AutoUwMaxSumInsured).HasPrecision(18, 2);
        });

        b.Entity<Insurer>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.Code }).IsUnique();
            e.Property(x => x.CommissionRatePct).HasPrecision(5, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });

        b.Entity<Policy>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.Code }).IsUnique();
            e.Property(x => x.SumInsured).HasPrecision(18, 2);
            e.Property(x => x.Premium).HasPrecision(18, 2);
            e.Property(x => x.DeductibleAmount).HasPrecision(18, 2);
            e.Property(x => x.NcbDiscountPct).HasPrecision(6, 2);
            e.Property(x => x.NetPremiumBeforeVat).HasPrecision(18, 2);
            e.Property(x => x.VatAmount).HasPrecision(18, 2);
            e.Property(x => x.MotorFundAmount).HasPrecision(18, 2);
            e.Property(x => x.RefundAmount).HasPrecision(18, 2);
            e.Ignore(x => x.Paid); e.Ignore(x => x.IsExpiringSoon); e.Ignore(x => x.DaysToExpiry);
            e.HasOne(x => x.Insurer).WithMany().HasForeignKey(x => x.InsurerId).OnDelete(DeleteBehavior.Restrict);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });

        b.Entity<Receipt>(e =>
        {
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.HasOne(x => x.Policy).WithMany(x => x.Receipts).HasForeignKey(x => x.PolicyId);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });

        b.Entity<Claim>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.Code }).IsUnique();
            e.Property(x => x.ClaimAmount).HasPrecision(18, 2);
            e.Property(x => x.AssessedAmount).HasPrecision(18, 2);
            e.Property(x => x.DepreciationPct).HasPrecision(5, 2);
            e.Property(x => x.DepreciationAmount).HasPrecision(18, 2);
            e.Property(x => x.FaultRatioPct).HasPrecision(5, 2);
            e.Property(x => x.DeductibleApplied).HasPrecision(18, 2);
            e.Property(x => x.PenaltyDeductionAmount).HasPrecision(18, 2);
            e.Property(x => x.EstimatedTotalAmount).HasPrecision(18, 2);
            e.Property(x => x.NetApprovedAmount).HasPrecision(18, 2);
            e.Property(x => x.SubrogationExpected).HasPrecision(18, 2);
            e.Property(x => x.SubrogationRecovered).HasPrecision(18, 2);
            e.HasOne(x => x.Policy).WithMany(x => x.Claims).HasForeignKey(x => x.PolicyId);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });

        b.Entity<ClaimEstimateItem>(e =>
        {
            e.Property(x => x.ProposedAmount).HasPrecision(18, 2);
            e.Property(x => x.ApprovedAmount).HasPrecision(18, 2);
            e.Property(x => x.DepreciationPct).HasPrecision(5, 2);
            e.HasOne(x => x.Claim).WithMany(x => x.EstimateItems).HasForeignKey(x => x.ClaimId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });

        b.Entity<CodeSequence>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.Prefix, x.PeriodKey }).IsUnique();
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });

        b.Entity<Customer>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.CustomerCode }).IsUnique();
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });

        b.Entity<Vehicle>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.NormalizedPlate });
            e.Property(x => x.EstimatedMarketValue).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });

        b.Entity<ProductTariff>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.ProductCode }).IsUnique();
            e.Property(x => x.FixedNetPremium).HasPrecision(18, 2);
            e.Property(x => x.BaseRatePct).HasPrecision(6, 4);
            e.Property(x => x.MinPremium).HasPrecision(18, 2);
            e.Property(x => x.VatRatePct).HasPrecision(5, 2);
            e.Property(x => x.MotorFundPct).HasPrecision(5, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });

        b.Entity<CoverageRider>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.Code }).IsUnique();
            e.Property(x => x.RateOrAmount).HasPrecision(18, 4);
            e.Property(x => x.MinFee).HasPrecision(18, 2);
            e.Property(x => x.DeductibleLevel).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });

        b.Entity<BrokerAgent>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.AgentCode }).IsUnique();
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });

        b.Entity<Garage>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.GarageCode }).IsUnique();
            e.Property(x => x.StandardLaborRate).HasPrecision(18, 2);
            e.Property(x => x.PartsDiscountPct).HasPrecision(5, 2);
            e.Property(x => x.AvgRepairTatDays).HasPrecision(5, 1);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });

        b.Entity<BankLienholder>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.BankCode }).IsUnique();
            e.Property(x => x.RequireReleaseOverAmount).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });

        b.Entity<CommissionScheme>(e =>
        {
            e.Property(x => x.InsurerCommissionPct).HasPrecision(5, 2);
            e.Property(x => x.LegalCapPct).HasPrecision(5, 2);
            e.Property(x => x.AgentSharePct).HasPrecision(5, 2);
            e.Property(x => x.ManagerOverridePct).HasPrecision(5, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });

        b.Entity<PolicyEndorsement>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.Code }).IsUnique();
            e.Property(x => x.NewSumInsured).HasPrecision(18, 2);
            e.Property(x => x.DeltaPremium).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });

        b.Entity<RenewalTask>(e =>
        {
            e.Property(x => x.QuotedRenewalPremium).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });

        b.Entity<CommissionLedger>(e =>
        {
            e.Property(x => x.NetPremiumBase).HasPrecision(18, 2);
            e.Property(x => x.GrossCommissionAmount).HasPrecision(18, 2);
            e.Property(x => x.AgentShareAmount).HasPrecision(18, 2);
            e.Property(x => x.ClawbackAmount).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });

        b.Entity<InsurerBordereau>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.Code }).IsUnique();
            e.Property(x => x.TotalCollected).HasPrecision(18, 2);
            e.Property(x => x.RetainedCommission).HasPrecision(18, 2);
            e.Property(x => x.NetPayableToInsurer).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });

        b.Entity<AuditLog>(e => e.HasQueryFilter(x => x.OrgId == _orgId));
        b.Entity<IntegrationOutbox>(e => e.HasQueryFilter(x => x.OrgId == _orgId));
    }

    public override int SaveChanges() { StampOrg(); return base.SaveChanges(); }
    public override Task<int> SaveChangesAsync(CancellationToken ct = default) { StampOrg(); return base.SaveChangesAsync(ct); }
    private void StampOrg()
    {
        foreach (var e in ChangeTracker.Entries<IOrgOwned>())
            if (e.State == EntityState.Added) e.Entity.OrgId = _orgId;   // không nhận mã tổ chức từ thân yêu cầu
            else if (e.State == EntityState.Modified && e.Property(x => x.OrgId).IsModified) e.Entity.OrgId = e.Property(x => x.OrgId).OriginalValue;
    }
}
