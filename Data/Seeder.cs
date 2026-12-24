using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using MiniInsurance.Models;
using Serilog;

namespace MiniInsurance.Data;

public static class Seeder
{
    private static readonly SemaphoreSlim SeedLock = new(1, 1);

    public static async Task SeedAsync(AppDbContext db)
    {
        await SeedLock.WaitAsync();
        try
        {
            await db.Database.EnsureCreatedAsync();
            await VinaCore.Data.VinaEfSchemaHealer.EnsureSchemaAsync(db);
            await MigrateSqliteAutoAsync(db);
            await MigratePostgresAsync(db);

        if (!await db.Orgs.AnyAsync(o => o.Id == TenantContext.DefaultOrgId))
        {
            db.Orgs.Add(new Org
            {
                Id = TenantContext.DefaultOrgId,
                Name = "Đại lý Bảo hiểm Trung tâm",
                Code = "HQ-CENTER",
                TaxCode = "0109988776",
                Address = "18 Phạm Hùng, Nam Từ Liêm, Hà Nội",
                ApiKey = TenantContext.DefaultApiKey,
                ClaimApprovalLimitL1 = 30_000_000m,
                AutoUwMaxSumInsured = 1_500_000_000m,
                RenewalLeadDays = 45,
                IsActive = true
            });
            await db.SaveChangesAsync();
        }
        else
        {
            var defOrg = await db.Orgs.FirstOrDefaultAsync(o => o.Id == TenantContext.DefaultOrgId);
            if (defOrg != null && string.IsNullOrWhiteSpace(defOrg.Code))
            {
                defOrg.Code = "HQ-CENTER";
                defOrg.TaxCode ??= "0109988776";
                defOrg.Address ??= "18 Phạm Hùng, Nam Từ Liêm, Hà Nội";
                if (defOrg.ClaimApprovalLimitL1 <= 0) defOrg.ClaimApprovalLimitL1 = 30_000_000m;
                if (defOrg.AutoUwMaxSumInsured <= 0) defOrg.AutoUwMaxSumInsured = 1_500_000_000m;
                if (defOrg.RenewalLeadDays <= 0) defOrg.RenewalLeadDays = 45;
                await db.SaveChangesAsync();
            }
        }

        await SeedRichEnterpriseDataAsync(db);
        }
        finally
        {
            SeedLock.Release();
        }
    }

    public static async Task SeedRichEnterpriseDataAsync(AppDbContext db)
    {
        var orgId = TenantContext.DefaultOrgId;
        var now = DateTime.Now;
        var today = DateTime.Today;

        // 1. Backfill 5 Nhà bảo hiểm lớn (Bảo Việt, PVI, PTI, MIC, BIC) idempotent theo Code
        var seedInsurers = new[]
        {
            new Insurer { OrgId = orgId, Code = "BV", Name = "Bảo hiểm Bảo Việt", Hotline = "1900558899", TaxCode = "0100111761", ClaimsHotline = "1800558899", CommissionRatePct = 15.0m, SettlementCycleDays = 15, BankAccountNo = "12210000889911", BankName = "BIDV Sở giao dịch 1", IsDefault = true, IsActive = true, UpdatedAt = now },
            new Insurer { OrgId = orgId, Code = "PVI", Name = "Bảo hiểm PVI", Hotline = "1900545458", TaxCode = "0105392826", ClaimsHotline = "1900545458", CommissionRatePct = 16.5m, SettlementCycleDays = 15, BankAccountNo = "0451000334455", BankName = "Vietcombank Thanh Xuân", IsDefault = false, IsActive = true, UpdatedAt = now },
            new Insurer { OrgId = orgId, Code = "PTI", Name = "Bảo hiểm Bưu điện PTI", Hotline = "1900545475", TaxCode = "0100774680", ClaimsHotline = "1900545475", CommissionRatePct = 15.5m, SettlementCycleDays = 15, BankAccountNo = "112000118899", BankName = "VietinBank Hà Nội", IsDefault = false, IsActive = true, UpdatedAt = now },
            new Insurer { OrgId = orgId, Code = "MIC", Name = "Bảo hiểm Quân đội MIC", Hotline = "1900558891", TaxCode = "0102385623", ClaimsHotline = "1900558891", CommissionRatePct = 17.0m, SettlementCycleDays = 30, BankAccountNo = "0051100998877", BankName = "MBBank Sở giao dịch 1", IsDefault = false, IsActive = true, UpdatedAt = now },
            new Insurer { OrgId = orgId, Code = "BIC", Name = "Bảo hiểm BIDV BIC", Hotline = "19009456", TaxCode = "0101916518", ClaimsHotline = "19009456", CommissionRatePct = 14.5m, SettlementCycleDays = 15, BankAccountNo = "21110000776655", BankName = "BIDV Hoàn Kiếm", IsDefault = false, IsActive = true, UpdatedAt = now }
        };

        var existingInsurers = await db.Insurers.IgnoreQueryFilters()
            .Where(x => x.OrgId == orgId)
            .ToListAsync();
        var existingInsurerMap = existingInsurers.ToDictionary(x => x.Code, StringComparer.OrdinalIgnoreCase);
        var hasAnyDefault = existingInsurers.Any(i => i.IsDefault);

        foreach (var ins in seedInsurers)
        {
            if (!existingInsurerMap.TryGetValue(ins.Code, out var cur))
            {
                if (hasAnyDefault) ins.IsDefault = false;
                db.Insurers.Add(ins);
            }
            else
            {
                if (string.IsNullOrWhiteSpace(cur.TaxCode)) cur.TaxCode = ins.TaxCode;
                if (string.IsNullOrWhiteSpace(cur.ClaimsHotline)) cur.ClaimsHotline = ins.ClaimsHotline;
                if (cur.CommissionRatePct <= 0) cur.CommissionRatePct = ins.CommissionRatePct;
                if (string.IsNullOrWhiteSpace(cur.BankAccountNo)) { cur.BankAccountNo = ins.BankAccountNo; cur.BankName = ins.BankName; }
                if (!hasAnyDefault && ins.IsDefault) { cur.IsDefault = true; hasAnyDefault = true; }
            }
        }
        await db.SaveChangesAsync();

        var insurersByCode = await db.Insurers.IgnoreQueryFilters()
            .Where(i => i.OrgId == orgId)
            .ToDictionaryAsync(i => i.Code, StringComparer.OrdinalIgnoreCase);

        // 1B. Seed Master Data Wave 2-3 (Customers, Vehicles, ProductTariffs, CoverageRiders, BrokerAgents, Garages, BankLienholders, CommissionSchemes)
        if (!await db.BankLienholders.IgnoreQueryFilters().AnyAsync(b => b.OrgId == orgId))
        {
            db.BankLienholders.AddRange(
                new BankLienholder { OrgId = orgId, BankCode = "VCB", BankName = "Ngân hàng TMCP Ngoại thương Việt Nam (Vietcombank)", BranchName = "Chi nhánh Sở giao dịch", LienContactName = "Phòng Tín dụng Bán lẻ", LienContactEmail = "lien.vcb@example.vn", Hotline = "1900545413", StandardLienClause = "Quyền thụ hưởng bồi thường ưu tiên cho Vietcombank đối với tổn thất toàn bộ hoặc trên 10.000.000 VNĐ theo HĐTD.", RequireReleaseOverAmount = 10_000_000m, IsActive = true },
                new BankLienholder { OrgId = orgId, BankCode = "BIDV", BankName = "Ngân hàng TMCP Đầu tư & Phát triển VN (BIDV)", BranchName = "Chi nhánh Cầu Giấy", LienContactName = "Ban Hỗ trợ Khách hàng Xe", LienContactEmail = "lien.bidv@example.vn", Hotline = "19009247", StandardLienClause = "BIDV là người thụ hưởng thứ nhất trên GCN BH; mọi chi trả trực tiếp chủ xe >= 10tr phải có văn bản giải chấp.", RequireReleaseOverAmount = 10_000_000m, IsActive = true },
                new BankLienholder { OrgId = orgId, BankCode = "TCB", BankName = "Ngân hàng TMCP Kỹ thương VN (Techcombank)", BranchName = "Trung tâm Vay mua Ô tô", LienContactName = "Tổ Giải chấp Tài sản", LienContactEmail = "lien.tcb@example.vn", Hotline = "1800588822", StandardLienClause = "Techcombank thụ hưởng quyền lợi bảo hiểm vật chất xe theo Hợp đồng thế chấp phương tiện.", RequireReleaseOverAmount = 15_000_000m, IsActive = true },
                new BankLienholder { OrgId = orgId, BankCode = "VPB", BankName = "Ngân hàng TMCP Việt Nam Thịnh Vượng (VPBank)", BranchName = "VPBank Auto Finance", LienContactName = "Khối Tài sản Bảo đảm", LienContactEmail = "lien.vpb@example.vn", Hotline = "1900545415", StandardLienClause = "VPBank giữ quyền thụ hưởng bảo hiểm vật chất xe cơ giới trong suốt thời gian dư nợ tín dụng.", RequireReleaseOverAmount = 10_000_000m, IsActive = true },
                new BankLienholder { OrgId = orgId, BankCode = "ACB", BankName = "Ngân hàng TMCP Á Châu (ACB)", BranchName = "Chi nhánh Sài Gòn", LienContactName = "Phòng Xử lý Khoản vay", LienContactEmail = "lien.acb@example.vn", Hotline = "1900545486", StandardLienClause = "ACB được ưu tiên chi trả quyền lợi bồi thường đối với tổn thất thân vỏ xe đang thế chấp.", RequireReleaseOverAmount = 10_000_000m, IsActive = true }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.Garages.IgnoreQueryFilters().AnyAsync(g => g.OrgId == orgId))
        {
            db.Garages.AddRange(
                new Garage { OrgId = orgId, GarageCode = "GAR-MS-CG", Name = "MiniService Cầu Giấy", GarageTier = "AuthorizedOEM", ProvinceCity = "Hà Nội", Address = "99 Phạm Văn Đồng, Cầu Giấy, Hà Nội", Hotline = "02437959999", ServiceAdvisorName = "Nguyễn Trọng Nghĩa", TaxCode = "0108899111", BankAccountNo = "19033445566", BankName = "Techcombank", IsLinkedMiniService = true, MiniServiceEndpoint = "https://miniservice-ev12.onrender.com", HasDirectGuarantee = true, StandardLaborRate = 380_000m, PartsDiscountPct = 6.0m, AvgRepairTatDays = 2.8m, IsActive = true },
                new Garage { OrgId = orgId, GarageCode = "GAR-MS-LB", Name = "MiniService Long Biên", GarageTier = "AuthorizedOEM", ProvinceCity = "Hà Nội", Address = "55 Nguyễn Văn Linh, Long Biên, Hà Nội", Hotline = "02436528888", ServiceAdvisorName = "Trần Đức Thắng", TaxCode = "0108899222", BankAccountNo = "12210003344", BankName = "BIDV", IsLinkedMiniService = true, MiniServiceEndpoint = "https://miniservice-ev12.onrender.com", HasDirectGuarantee = true, StandardLaborRate = 370_000m, PartsDiscountPct = 5.0m, AvgRepairTatDays = 3.1m, IsActive = true },
                new Garage { OrgId = orgId, GarageCode = "GAR-MS-EV", Name = "MiniService EV Hà Nội", GarageTier = "AuthorizedOEM", ProvinceCity = "Hà Nội", Address = "128 Giải Phóng, Hoàng Mai, Hà Nội", Hotline = "02438647777", ServiceAdvisorName = "Lê Hoàng Anh", TaxCode = "0108899333", BankAccountNo = "04510007788", BankName = "Vietcombank", IsLinkedMiniService = true, MiniServiceEndpoint = "https://miniservice-ev12.onrender.com", HasDirectGuarantee = true, StandardLaborRate = 420_000m, PartsDiscountPct = 5.0m, AvgRepairTatDays = 3.5m, IsActive = true },
                new Garage { OrgId = orgId, GarageCode = "GAR-MS-Q7", Name = "MiniService Quận 7", GarageTier = "AuthorizedOEM", ProvinceCity = "TP.HCM", Address = "420 Nguyễn Văn Linh, Quận 7, TP.HCM", Hotline = "02837756666", ServiceAdvisorName = "Phạm Văn Hải", TaxCode = "0312233444", BankAccountNo = "00710008899", BankName = "Vietcombank", IsLinkedMiniService = true, MiniServiceEndpoint = "https://miniservice-ev12.onrender.com", HasDirectGuarantee = true, StandardLaborRate = 390_000m, PartsDiscountPct = 5.5m, AvgRepairTatDays = 2.9m, IsActive = true },
                new Garage { OrgId = orgId, GarageCode = "GAR-PARTNER-MD", Name = "Gara Liên kết Mỹ Đình Auto", GarageTier = "PartnerStandard", ProvinceCity = "Hà Nội", Address = "22 Lê Quang Đạo, Nam Từ Liêm, Hà Nội", Hotline = "02437851234", ServiceAdvisorName = "Đỗ Quốc Việt", TaxCode = "0107766554", BankAccountNo = "1120004455", BankName = "VietinBank", IsLinkedMiniService = false, HasDirectGuarantee = true, StandardLaborRate = 320_000m, PartsDiscountPct = 8.0m, AvgRepairTatDays = 3.8m, IsActive = true }
            );
            await db.SaveChangesAsync();
        }

        // Máy chủ MiniService cũ đã bị xóa: chỉ đổi dòng còn đúng địa chỉ mẫu cũ, không đụng địa chỉ người dùng đã sửa.
        await db.Garages.IgnoreQueryFilters().Where(g => g.MiniServiceEndpoint == "https://miniservice.onrender.com")
            .ExecuteUpdateAsync(u => u.SetProperty(g => g.MiniServiceEndpoint, "https://miniservice-ev12.onrender.com"));

        if (!await db.BrokerAgents.IgnoreQueryFilters().AnyAsync(a => a.OrgId == orgId))
        {
            db.BrokerAgents.AddRange(
                new BrokerAgent { OrgId = orgId, AgentCode = "TVV-001", FullName = "Nguyễn Thu Hà", Phone = "0912345001", Email = "ha.nt@miniinsurance.vn", ChannelType = "ShowroomStaff", AgentLicenseNo = "BTC-DLBH-26011", LicenseExpiryDate = today.AddDays(540), TaxCode = "8011223301", BankAccountNo = "19022113344", BankName = "Techcombank", IsActive = true },
                new BrokerAgent { OrgId = orgId, AgentCode = "TVV-002", FullName = "Trần Minh Quân", Phone = "0912345002", Email = "quan.tm@miniinsurance.vn", ChannelType = "InternalSales", AgentLicenseNo = "BTC-DLBH-26018", LicenseExpiryDate = today.AddDays(22), TaxCode = "8011223302", BankAccountNo = "04510005566", BankName = "Vietcombank", IsActive = true },
                new BrokerAgent { OrgId = orgId, AgentCode = "TVV-003", FullName = "Lê Thị Mai Hương", Phone = "0912345003", Email = "huong.ltm@miniinsurance.vn", ChannelType = "ShowroomStaff", AgentLicenseNo = "BTC-DLBH-26029", LicenseExpiryDate = today.AddDays(410), TaxCode = "8011223303", BankAccountNo = "12210007788", BankName = "BIDV", IsActive = true },
                new BrokerAgent { OrgId = orgId, AgentCode = "TVV-004", FullName = "Phạm Quốc Khánh", Phone = "0912345004", Email = "khanh.pq@miniinsurance.vn", ChannelType = "CollaboratorCTV", AgentLicenseNo = "BTC-DLBH-25902", LicenseExpiryDate = today.AddDays(195), TaxCode = "8011223304", BankAccountNo = "00511002233", BankName = "MBBank", IsActive = true },
                new BrokerAgent { OrgId = orgId, AgentCode = "TVV-005", FullName = "Đại lý Ủy quyền Gia Lâm", Phone = "02438279999", Email = "gialam@miniinsurance.vn", ChannelType = "SubAgency", AgentLicenseNo = "BTC-DLBH-25440", LicenseExpiryDate = today.AddDays(620), TaxCode = "0108911223", BankAccountNo = "1120008899", BankName = "VietinBank", IsActive = true }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.ProductTariffs.IgnoreQueryFilters().AnyAsync(t => t.OrgId == orgId))
        {
            var bvId = insurersByCode.TryGetValue("BV", out var bv) ? bv.Id : existingInsurers[0].Id;
            var pviId = insurersByCode.TryGetValue("PVI", out var pvi) ? pvi.Id : bvId;
            var ptiId = insurersByCode.TryGetValue("PTI", out var pti) ? pti.Id : bvId;
            var micId = insurersByCode.TryGetValue("MIC", out var mic) ? mic.Id : bvId;
            db.ProductTariffs.AddRange(
                new ProductTariff { OrgId = orgId, InsurerId = bvId, ProductCode = "TNDS-ND67-6N", ProductName = "TNDS Bắt buộc Xe <= 6 chỗ Không KDVT (NĐ 67)", InsuranceType = InsuranceType.CompulsoryTPL, VehicleCategory = "SedanUnder6", UsageType = "NonCommercial", MinVehicleAge = 0, MaxVehicleAge = 25, FixedNetPremium = 437_000m, BaseRatePct = 0m, MinPremium = 480_700m, VatRatePct = 10m, MotorFundPct = 1m, EffectiveFrom = today.AddMonths(-6), IsActive = true },
                new ProductTariff { OrgId = orgId, InsurerId = ptiId, ProductCode = "TNDS-ND67-7C", ProductName = "TNDS Bắt buộc Xe 7-11 chỗ Không KDVT (NĐ 67)", InsuranceType = InsuranceType.CompulsoryTPL, VehicleCategory = "SuvMpv6To11", UsageType = "NonCommercial", MinVehicleAge = 0, MaxVehicleAge = 25, FixedNetPremium = 794_000m, BaseRatePct = 0m, MinPremium = 873_400m, VatRatePct = 10m, MotorFundPct = 1m, EffectiveFrom = today.AddMonths(-6), IsActive = true },
                new ProductTariff { OrgId = orgId, InsurerId = micId, ProductCode = "TNDS-ND67-KDVT", ProductName = "TNDS Bắt buộc Xe <= 5 chỗ Kinh doanh vận tải", InsuranceType = InsuranceType.CompulsoryTPL, VehicleCategory = "SedanUnder6", UsageType = "RideHailingTaxi", MinVehicleAge = 0, MaxVehicleAge = 20, FixedNetPremium = 756_000m, BaseRatePct = 0m, MinPremium = 831_600m, VatRatePct = 10m, MotorFundPct = 1m, EffectiveFrom = today.AddMonths(-6), IsActive = true },
                new ProductTariff { OrgId = orgId, InsurerId = bvId, ProductCode = "VCX-VIP-02", ProductName = "Vật chất thân vỏ Xe mới (0-2 năm) Bảo Việt", InsuranceType = InsuranceType.PhysicalDamage, VehicleCategory = "SedanUnder6", UsageType = "NonCommercial", MinVehicleAge = 0, MaxVehicleAge = 2, FixedNetPremium = 0m, BaseRatePct = 1.35m, MinPremium = 4_000_000m, VatRatePct = 10m, MotorFundPct = 0m, EffectiveFrom = today.AddMonths(-6), IsActive = true },
                new ProductTariff { OrgId = orgId, InsurerId = pviId, ProductCode = "VCX-STD-35", ProductName = "Vật chất thân vỏ Xe 3-5 năm PVI", InsuranceType = InsuranceType.PhysicalDamage, VehicleCategory = "SuvMpv6To11", UsageType = "NonCommercial", MinVehicleAge = 3, MaxVehicleAge = 5, FixedNetPremium = 0m, BaseRatePct = 1.50m, MinPremium = 4_500_000m, VatRatePct = 10m, MotorFundPct = 0m, EffectiveFrom = today.AddMonths(-6), IsActive = true },
                new ProductTariff { OrgId = orgId, InsurerId = bvId, ProductCode = "VCX-EV-PIN", ProductName = "Vật chất Xe điện EV & Cụm pin cao áp", InsuranceType = InsuranceType.PhysicalDamage, VehicleCategory = "ElectricVehicle", UsageType = "NonCommercial", MinVehicleAge = 0, MaxVehicleAge = 6, FixedNetPremium = 0m, BaseRatePct = 1.45m, MinPremium = 6_000_000m, VatRatePct = 10m, MotorFundPct = 0m, EffectiveFrom = today.AddMonths(-6), IsActive = true },
                new ProductTariff { OrgId = orgId, InsurerId = pviId, ProductCode = "TNNN-STD", ProductName = "Tai nạn lái, phụ xe và người ngồi trên xe", InsuranceType = InsuranceType.PassengerAccident, VehicleCategory = "SedanUnder6", UsageType = "NonCommercial", MinVehicleAge = 0, MaxVehicleAge = 25, FixedNetPremium = 0m, BaseRatePct = 0.60m, MinPremium = 100_000m, VatRatePct = 0m, MotorFundPct = 0m, EffectiveFrom = today.AddMonths(-6), IsActive = true }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.CoverageRiders.IgnoreQueryFilters().AnyAsync(r => r.OrgId == orgId))
        {
            db.CoverageRiders.AddRange(
                new CoverageRider { OrgId = orgId, Code = "DKBS-001", Name = "Thủy kích động cơ (Flood / Hydro-lock)", ApplicableType = InsuranceType.PhysicalDamage, PricingMode = "PercentOfSumInsured", RateOrAmount = 0.10m, MinFee = 500_000m, DeductibleLevel = 500_000m, CoverageSummary = "Bồi thường thiệt hại động cơ do xe đi vào vùng ngập nước (khấu trừ 20% tối thiểu 3tr).", IsActive = true },
                new CoverageRider { OrgId = orgId, Code = "DKBS-002", Name = "Lựa chọn Xưởng sửa chữa chính hãng (Genuine Garage)", ApplicableType = InsuranceType.PhysicalDamage, PricingMode = "PercentOfSumInsured", RateOrAmount = 0.10m, MinFee = 600_000m, DeductibleLevel = 500_000m, CoverageSummary = "Được chỉ định sửa chữa tại hệ thống MiniService / OEM chính hãng.", IsActive = true },
                new CoverageRider { OrgId = orgId, Code = "DKBS-003", Name = "Mất cắp bộ phận (Part Theft)", ApplicableType = InsuranceType.PhysicalDamage, PricingMode = "PercentOfSumInsured", RateOrAmount = 0.10m, MinFee = 450_000m, DeductibleLevel = 500_000m, CoverageSummary = "Bảo hiểm tối đa 2 vụ mất cắp gương, logo, bánh dự phòng, gạt mưa/năm.", IsActive = true },
                new CoverageRider { OrgId = orgId, Code = "DKBS-004", Name = "Không khấu hao thay mới bộ phận (New-for-Old)", ApplicableType = InsuranceType.PhysicalDamage, PricingMode = "PercentOfSumInsured", RateOrAmount = 0.08m, MinFee = 400_000m, DeductibleLevel = 500_000m, CoverageSummary = "Miễn áp dụng tỷ lệ khấu hao phụ tùng thay thế mới cho xe dưới 8 năm.", IsActive = true },
                new CoverageRider { OrgId = orgId, Code = "DKBS-005", Name = "Cứu hộ miễn phí 24/7 phạm vi 150km", ApplicableType = InsuranceType.PhysicalDamage, PricingMode = "FixedAmount", RateOrAmount = 250_000m, MinFee = 250_000m, DeductibleLevel = 500_000m, CoverageSummary = "Hỗ trợ kéo xe về Gara gần nhất trong bán kính 150km miễn phí.", IsActive = true }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.CommissionSchemes.IgnoreQueryFilters().AnyAsync(s => s.OrgId == orgId))
        {
            foreach (var ins in await db.Insurers.IgnoreQueryFilters().Where(i => i.OrgId == orgId).ToListAsync())
            {
                db.CommissionSchemes.Add(new CommissionScheme
                {
                    OrgId = orgId,
                    InsurerId = ins.Id,
                    InsuranceType = InsuranceType.PhysicalDamage,
                    ChannelType = "ShowroomStaff",
                    InsurerCommissionPct = Math.Min(20m, ins.CommissionRatePct),
                    LegalCapPct = 20.0m,
                    AgentSharePct = 40.0m,
                    ManagerOverridePct = 5.0m,
                    ClawbackWindowDays = 365,
                    EffectiveFrom = today.AddMonths(-6),
                    IsActive = true
                });
            }
            await db.SaveChangesAsync();
        }

        // 2. Backfill 16 Hợp đồng bảo hiểm (13 Motor + 3 MarineCargo tách riêng ProductCategory không làm hỏng số đếm)
        var policySpecs = new (string Code, string Cust, string Phone, string Plate, string Model, int Year, string InsCode, InsuranceType Type, decimal Sum, decimal Prem, PolicyStatus Status, UnderwritingStatus Uw, int EndOffsetDays, string Category, string? Lienholder, int Seats, bool Commercial, string? Note)[]
        {
            ("HDBH-2603-0001", "Nguyễn Văn An", "0901111111", "30A-123.45", "Hyundai Accent 1.5 AT", 2025, "PVI", InsuranceType.PhysicalDamage, 569_000_000m, 7_681_500m, PolicyStatus.Active, UnderwritingStatus.Approved, 300, "Motor", null, 5, false, "Vật chất thân vỏ + miễn khấu trừ 500k"),
            ("HDBH-2603-0002", "Trần Thị Bình", "0902222222", "51G-678.90", "Hyundai Tucson 2.0", 2024, "BV", InsuranceType.CompulsoryTPL, 150_000_000m, 480_700m, PolicyStatus.Active, UnderwritingStatus.Approved, 6, "Motor", null, 5, false, "TNDS bắt buộc sắp đến hạn tái tục khẩn cấp (<= 7 ngày)"),
            ("HDBH-2603-0003", "Lê Hoàng Cường", "0903333333", "29H-111.22", "Hyundai Santa Fe 2.5", 2026, "PTI", InsuranceType.PhysicalDamage, 1_365_000_000m, 18_427_500m, PolicyStatus.Quoted, UnderwritingStatus.Pending, 365, "Motor", "Techcombank", 7, false, "Chờ duyệt thẩm định ảnh xe mới"),
            ("HDBH-2603-0004", "Phạm Thu Trang", "0904445566", "30K-886.12", "Hyundai Creta 1.5", 2025, "PVI", InsuranceType.PassengerAccident, 200_000_000m, 1_200_000m, PolicyStatus.Active, UnderwritingStatus.Approved, 210, "Motor", null, 5, false, "Tai nạn người ngồi 5 chỗ mức 40tr/người"),
            ("HDBH-2603-0005", "Công ty CP Vận tải An Phát", "0988123456", "29A-999.66", "Hyundai Palisade 2.2D", 2026, "BV", InsuranceType.PhysicalDamage, 1_469_000_000m, 19_831_500m, PolicyStatus.Active, UnderwritingStatus.Approved, 280, "Motor", "Vietcombank", 7, false, "Gói VIP sửa chữa tại xưởng chính hãng MiniService"),
            ("HDBH-2603-0006", "Nguyễn Hoàng Nam", "0903112233", "30K-688.88", "Hyundai Custin 1.5T", 2026, "MIC", InsuranceType.PhysicalDamage, 850_000_000m, 11_475_000m, PolicyStatus.Active, UnderwritingStatus.Approved, 48, "Motor", null, 7, false, "Bao gồm điều khoản thủy kích & mất cắp bộ phận"),
            ("HDBH-2603-0007", "Công ty TNHH Công nghệ Xanh", "0913889977", "30L-518.90", "Hyundai IONIQ 5 Prestige", 2026, "BIC", InsuranceType.PhysicalDamage, 1_450_000_000m, 19_575_000m, PolicyStatus.Active, UnderwritingStatus.Approved, 320, "Motor", "BIDV", 5, false, "Bảo hiểm vật chất xe điện bao gồm cụm pin cao áp"),
            ("HDBH-2603-0008", "Vũ Mạnh Cường", "0904882211", "30K-519.72", "Hyundai Santa Fe Hybrid", 2025, "PTI", InsuranceType.CompulsoryTPL, 150_000_000m, 873_400m, PolicyStatus.Active, UnderwritingStatus.Approved, 14, "Motor", null, 7, false, "TNDS xe 7 chỗ không kinh doanh - sắp hết hạn"),
            ("HDBH-2603-0009", "Công ty XNK Linh kiện Đông Á", "0243778811", "BL-HPH-260301", "Lô phụ tùng CKD & Bo mạch USB-C", 2026, "BV", InsuranceType.PhysicalDamage, 2_860_000_000m, 14_300_000m, PolicyStatus.Active, UnderwritingStatus.Approved, 180, "MarineCargo", null, 5, true, "Bảo hiểm hàng hóa xuất nhập khẩu CIF 110% (ICC A) tuyến Busan - Hải Phòng"),
            ("HDBH-2603-0010", "Công ty Logistics Biển Đông", "0283990022", "CONT-MSCU8821", "Lô Pin Lithium & Củ sạc GaN XNK", 2026, "PVI", InsuranceType.PhysicalDamage, 4_180_000_000m, 20_900_000m, PolicyStatus.Active, UnderwritingStatus.Approved, 52, "MarineCargo", null, 5, true, "Bảo hiểm hàng hóa xuất nhập khẩu CIF 110% (All Risks) cảng Cát Lái"),
            ("HDBH-2603-0011", "Công ty CP Thương mại Nam Việt", "0243885500", "AWB-VN-260309", "Cụm cảm biến & Bộ lọc HEPA nhập khẩu", 2026, "MIC", InsuranceType.PhysicalDamage, 1_650_000_000m, 8_250_000m, PolicyStatus.Quoted, UnderwritingStatus.Pending, 120, "MarineCargo", null, 5, true, "Bảo hiểm hàng hóa xuất nhập khẩu CIF 110% đường hàng không Nội Bài"),
            ("HDBH-2603-0012", "Trần Thị Minh Châu", "0903889911", "51K-772.19", "Hyundai Tucson 1.6 Turbo", 2026, "BIC", InsuranceType.PhysicalDamage, 1_019_000_000m, 13_756_500m, PolicyStatus.Active, UnderwritingStatus.Approved, 350, "Motor", "BIDV", 5, false, "Bảo hiểm vật chất thân vỏ liên kết ngân hàng BIDV"),
            ("HDBH-2603-0013", "Phạm Quốc Bảo", "0936778899", "30L-115.42", "Hyundai Accent 1.5 Cao cấp", 2025, "MIC", InsuranceType.CompulsoryTPL, 150_000_000m, 480_700m, PolicyStatus.Active, UnderwritingStatus.Approved, 25, "Motor", null, 5, false, "TNDS bắt buộc kèm người ngồi trên xe"),
            ("HDBH-2603-0014", "Đặng Tiến Dũng", "0988445511", "29D-332.09", "Hyundai Stargazer X", 2023, "PTI", InsuranceType.PhysicalDamage, 520_000_000m, 7_800_000m, PolicyStatus.Expired, UnderwritingStatus.Approved, -10, "Motor", null, 7, false, "Hợp đồng đã hết hạn, chờ liên hệ tái tục"),
            ("HDBH-2603-0015", "Lê Văn Sơn", "0978445511", "30F-441.80", "Hyundai Elantra 2.0", 2022, "BIC", InsuranceType.PhysicalDamage, 610_000_000m, 9_150_000m, PolicyStatus.Cancelled, UnderwritingStatus.Rejected, 300, "Motor", null, 5, false, "Từ chối thẩm định do xe có vết va chạm chưa sửa chữa"),
            ("HDBH-2603-0016", "Hoàng Đức Thịnh", "0902778899", "30K-661.09", "Hyundai Santa Fe Exclusive", 2026, "BV", InsuranceType.PassengerAccident, 350_000_000m, 2_100_000m, PolicyStatus.Active, UnderwritingStatus.Approved, 330, "Motor", null, 7, false, "Tai nạn người ngồi 7 chỗ mức 50tr/người")
        };

        // 1C. Seed Customers & Vehicles tương ứng 16 Policies
        if (!await db.Customers.IgnoreQueryFilters().AnyAsync(c => c.OrgId == orgId))
        {
            var idx = 1;
            foreach (var ps in policySpecs)
            {
                var isCorp = ps.Cust.Contains("Công ty", StringComparison.OrdinalIgnoreCase);
                db.Customers.Add(new Customer
                {
                    OrgId = orgId,
                    CustomerCode = $"KH-{idx:D4}",
                    CustomerType = isCorp ? "Corporate" : "Individual",
                    FullName = ps.Cust,
                    IdentityOrTaxNo = isCorp ? $"010{idx:D7}" : $"00109{idx:D7}",
                    Phone = ps.Phone,
                    Email = $"kh{idx}@miniinsurance.vn",
                    Address = idx % 2 == 0 ? "Quận 7, TP.HCM" : "Cầu Giấy, Hà Nội",
                    ProvinceCity = idx % 2 == 0 ? "TP.HCM" : "Hà Nội",
                    KycStatus = "Verified",
                    CustomerTier = ps.Sum >= 1_000_000_000m ? "VIP" : (isCorp ? "FleetCorporate" : "Standard"),
                    ConsentPersonalDataAt = now.AddDays(-15),
                    IsActive = true
                });
                idx++;
            }
            await db.SaveChangesAsync();
        }

        var customersByName = await db.Customers.IgnoreQueryFilters()
            .Where(c => c.OrgId == orgId)
            .ToDictionaryAsync(c => c.FullName, StringComparer.OrdinalIgnoreCase);

        if (!await db.Vehicles.IgnoreQueryFilters().AnyAsync(v => v.OrgId == orgId))
        {
            var idx = 1;
            foreach (var ps in policySpecs.Where(x => x.Category == "Motor"))
            {
                customersByName.TryGetValue(ps.Cust, out var cust);
                var isEv = ps.Model.Contains("IONIQ", StringComparison.OrdinalIgnoreCase);
                db.Vehicles.Add(new Vehicle
                {
                    OrgId = orgId,
                    CustomerId = cust?.Id,
                    PlateNumber = ps.Plate,
                    NormalizedPlate = Services.InsuranceService.NormalizePlate(ps.Plate),
                    VinNumber = $"KMH{ps.Year % 100}810{idx:D9}",
                    EngineNumber = $"G4F{idx:D7}",
                    Brand = "Hyundai",
                    Model = ps.Model,
                    ManufactureYear = ps.Year,
                    VehicleCategory = isEv ? "ElectricVehicle" : (ps.Seats >= 7 ? "SuvMpv6To11" : "SedanUnder6"),
                    UsageType = ps.Commercial ? "CommercialCargo" : "NonCommercial",
                    SeatCount = ps.Seats,
                    EstimatedMarketValue = ps.Sum,
                    CurrentNcbLevel = idx % 3,
                    IsElectricVehicle = isEv,
                    IsBlacklisted = ps.Status == PolicyStatus.Cancelled,
                    BlacklistReason = ps.Status == PolicyStatus.Cancelled ? "Xe có tổn thất thân vỏ chưa khắc phục khi thẩm định" : null,
                    IsActive = true
                });
                idx++;
            }
            await db.SaveChangesAsync();
        }

        var vehiclesByPlate = await db.Vehicles.IgnoreQueryFilters()
            .Where(v => v.OrgId == orgId)
            .ToDictionaryAsync(v => v.NormalizedPlate, StringComparer.OrdinalIgnoreCase);

        var agents = await db.BrokerAgents.IgnoreQueryFilters().Where(a => a.OrgId == orgId).OrderBy(a => a.Id).ToListAsync();
        var defaultAgentId = agents.FirstOrDefault()?.Id;

        var existingPolicies = await db.Policies.IgnoreQueryFilters()
            .Where(p => p.OrgId == orgId)
            .ToListAsync();
        var existingPolicyMap = existingPolicies.ToDictionary(p => p.Code, StringComparer.OrdinalIgnoreCase);

        foreach (var ps in policySpecs)
        {
            var netBeforeVat = Math.Round(ps.Prem / 1.1m, 0);
            var vat = ps.Prem - netBeforeVat;
            var fund = ps.Type == InsuranceType.CompulsoryTPL ? Math.Round(netBeforeVat * 0.01m, 0) : 0m;
            var qrToken = $"QR-{ps.Code.Replace("-", "")}-67";
            customersByName.TryGetValue(ps.Cust, out var cust);
            vehiclesByPlate.TryGetValue(Services.InsuranceService.NormalizePlate(ps.Plate), out var veh);

            if (!existingPolicyMap.TryGetValue(ps.Code, out var cur))
            {
                if (!insurersByCode.TryGetValue(ps.InsCode, out var ins)) continue;
                var paidOffsetDays = ps.EndOffsetDays > 300 ? -2 : -26;
                var policy = new Policy
                {
                    OrgId = orgId,
                    Code = ps.Code,
                    CustomerId = cust?.Id,
                    VehicleId = veh?.Id,
                    AgentId = defaultAgentId,
                    CustomerName = ps.Cust,
                    CustomerPhone = ps.Phone,
                    VehiclePlate = ps.Plate,
                    VehicleModel = ps.Model,
                    VehicleYear = ps.Year,
                    InsurerId = ins.Id,
                    Type = ps.Type,
                    SumInsured = ps.Sum,
                    Premium = ps.Prem,
                    NetPremiumBeforeVat = netBeforeVat,
                    VatAmount = vat,
                    MotorFundAmount = fund,
                    ProductCategory = ps.Category,
                    LienholderBank = ps.Lienholder,
                    SeatCount = ps.Seats,
                    IsCommercialUse = ps.Commercial,
                    DeductibleAmount = 500_000m,
                    CertificateQrToken = qrToken,
                    Status = ps.Status,
                    UnderwritingStatus = ps.Uw,
                    UnderwrittenBy = ps.Uw != UnderwritingStatus.Pending ? "Giám định viên Trần Minh" : null,
                    UnderwrittenAt = ps.Uw != UnderwritingStatus.Pending ? now.AddDays(paidOffsetDays) : null,
                    UnderwritingNote = ps.Uw == UnderwritingStatus.Rejected ? "Hồ sơ ảnh giám định không đạt điều kiện cấp đơn" : null,
                    StartDate = today.AddDays(ps.EndOffsetDays - 365),
                    EndDate = today.AddDays(ps.EndOffsetDays),
                    Note = ps.Note,
                    CreatedAt = now.AddDays(paidOffsetDays - 1),
                    Receipts = ps.Status is PolicyStatus.Active or PolicyStatus.Expired
                        ? new List<Receipt> { new Receipt { OrgId = orgId, Amount = ps.Prem, Method = "Chuyển khoản", ReceiptType = "Payment", ReferenceNo = $"PT-{ps.Code}", EinvoiceNo = $"000{ps.Code[^4..]}", EinvoiceLookupCode = $"MI{ps.Code.Replace("-", "")}", PaidAt = now.AddDays(paidOffsetDays) } }
                        : new List<Receipt>()
                };
                db.Policies.Add(policy);
            }
            else
            {
                cur.ProductCategory = ps.Category;
                if (cur.CustomerId == null && cust != null) cur.CustomerId = cust.Id;
                if (cur.VehicleId == null && veh != null) cur.VehicleId = veh.Id;
                if (cur.AgentId == null && defaultAgentId.HasValue) cur.AgentId = defaultAgentId;
                if (string.IsNullOrWhiteSpace(cur.CertificateQrToken)) cur.CertificateQrToken = qrToken;
                if (string.IsNullOrWhiteSpace(cur.LienholderBank) && !string.IsNullOrWhiteSpace(ps.Lienholder))
                    cur.LienholderBank = ps.Lienholder;
                if (cur.NetPremiumBeforeVat <= 0)
                {
                    cur.NetPremiumBeforeVat = netBeforeVat;
                    cur.VatAmount = vat;
                    cur.MotorFundAmount = fund;
                }
                if (cur.SeatCount <= 0) cur.SeatCount = ps.Seats;
                if (cur.DeductibleAmount <= 0) cur.DeductibleAmount = 500_000m;
            }
        }
        await db.SaveChangesAsync();

        var policiesByCode = await db.Policies.IgnoreQueryFilters()
            .Include(p => p.Insurer)
            .Include(p => p.Receipts)
            .Where(p => p.OrgId == orgId)
            .ToDictionaryAsync(p => p.Code, StringComparer.OrdinalIgnoreCase);

        // 3. Backfill 12 Hồ sơ bồi thường (minh họa đầy đủ 5 bước FNOL -> LossSurvey -> GarageEstimate -> Approved -> Paid + Rejected)
        var claimSpecs = new (string Code, string PolicyCode, int IncidentDaysAgo, string Desc, decimal ClaimAmt, decimal? AssessedAmt, ClaimStatus Status, string? By, string? Note, string? PayoutRef, string? Surveyor, string? Garage, bool PhotosChecked, string SubStatus, decimal SubExp, decimal SubRec)[]
        {
            ("BT-2603-001", "HDBH-2603-0001", 6, "Va chạm nhẹ cản trước phải tại ngã tư", 8_500_000m, 8_000_000m, ClaimStatus.Approved, "GĐV Nguyễn Hải", "Đã duyệt bồi thường sửa chữa tại xưởng MiniService Cầu Giấy", null, "GĐV Nguyễn Hải", "MiniService Cầu Giấy", true, "SubrogationPending", 4_000_000m, 0m),
            ("BT-2603-002", "HDBH-2603-0002", 1, "Trầy xước gương chiếu hậu và cửa phụ", 4_200_000m, null, ClaimStatus.FNOL_Filed, null, "Mới tiếp nhận FNOL qua hotline", null, null, null, false, "None", 0m, 0m),
            ("BT-2603-003", "HDBH-2603-0004", 20, "Thay kính chắn gió nứt do đá văng trên cao tốc", 9_500_000m, 9_500_000m, ClaimStatus.Paid, "GĐV Nguyễn Hải", "Đủ hồ sơ và hóa đơn xưởng chính hãng", "UNC-PVI-260301", "GĐV Nguyễn Hải", "MiniService Long Biên", true, "None", 0m, 0m),
            ("BT-2603-004", "HDBH-2603-0005", 10, "Móp cửa sau và vỡ đèn hậu trái khi lùi bãi xe", 18_400_000m, 17_500_000m, ClaimStatus.Paid, "GĐV Trần Tuấn", "Đã duyệt thay thế phụ tùng chính hãng tại xưởng MiniService", "UNC-BV-260312", "GĐV Trần Tuấn", "MiniService Giải Phóng", true, "SubrogationRecovered", 8_500_000m, 8_500_000m),
            ("BT-2603-005", "HDBH-2603-0006", 4, "Sơn gò lại vè bánh sau bên lái do va quẹt", 5_600_000m, 5_100_000m, ClaimStatus.Approved, "GĐV Lê Minh", "Đã duyệt bồi thường xưởng MiniService (khấu trừ 500k)", null, "GĐV Lê Minh", "MiniService Mỹ Đình", true, "None", 0m, 0m),
            ("BT-2603-006", "HDBH-2603-0007", 2, "Vỡ cản trước dưới & hỏng cảm biến radar ADAS", 24_500_000m, 22_300_000m, ClaimStatus.GarageEstimate, null, "Xưởng đã gửi bảng kê báo giá chi tiết chờ duyệt L1", null, "GĐV Trần Tuấn", "MiniService EV Hà Nội", true, "None", 0m, 0m),
            ("BT-2603-007", "HDBH-2603-0009", 15, "Ẩm ướt 2 thùng bo mạch điện tử do rò nước container", 32_000_000m, 29_800_000m, ClaimStatus.Paid, "GĐV Bảo Việt Cargo", "Bồi thường tổn thất hàng hóa CIF 110% theo biên bản giám định SGS", "UNC-BV-CIF-09", "GĐV Bảo Việt Cargo", "Kho Cảng Hải Phòng", true, "SubrogationPending", 15_000_000m, 0m),
            ("BT-2603-008", "HDBH-2603-0010", 5, "Móp vỏ 1 kiện pin Lithium do xếp dỡ tại cảng", 14_200_000m, 13_500_000m, ClaimStatus.Approved, "GĐV PVI Cargo", "Đã duyệt chi trả theo điều khoản bảo hiểm hàng hóa ICC A", null, "GĐV PVI Cargo", "Cảng Cát Lái", true, "None", 0m, 0m),
            ("BT-2603-009", "HDBH-2603-0012", 3, "Vỡ đèn pha LED phải và xước tai xe trước", 15_800_000m, 15_000_000m, ClaimStatus.Approved, "GĐV Nguyễn Hải", "Đã duyệt bồi thường xưởng MiniService Quận 7 (Thụ hưởng BIDV)", null, "GĐV Nguyễn Hải", "MiniService Quận 7", true, "None", 0m, 0m),
            ("BT-2603-010", "HDBH-2603-0013", 12, "Yêu cầu bồi thường tự ý thay lốp không rõ nguyên nhân", 6_200_000m, 0m, ClaimStatus.Rejected, "GĐV MIC", "Từ chối: hao mòn lốp thông thường không thuộc phạm vi bảo hiểm", null, "GĐV MIC", null, true, "None", 0m, 0m),
            ("BT-2603-011", "HDBH-2603-0001", 18, "Gãy tay nắm cửa lái do kẹt cơ học", 3_100_000m, 0m, ClaimStatus.Rejected, "GĐV PVI", "Từ chối: hư hỏng kỹ thuật nội tại thuộc bảo hành hãng", null, "GĐV PVI", null, true, "None", 0m, 0m),
            ("BT-2603-012", "HDBH-2603-0016", 1, "Hỗ trợ y tế hành khách va chạm nhẹ giao thông", 7_500_000m, null, ClaimStatus.LossSurvey, null, "Đang giám định hiện trường & thu thập hóa đơn bệnh viện", null, "GĐV Lê Minh", "Bệnh viện 108 / Gara đối tác", true, "None", 0m, 0m)
        };

        var existingClaims = await db.Claims.IgnoreQueryFilters()
            .Where(c => c.OrgId == orgId)
            .Include(c => c.EstimateItems)
            .ToListAsync();
        var existingClaimMap = existingClaims.ToDictionary(c => c.Code, StringComparer.OrdinalIgnoreCase);

        foreach (var cs in claimSpecs)
        {
            if (!existingClaimMap.TryGetValue(cs.Code, out var cur))
            {
                if (!policiesByCode.TryGetValue(cs.PolicyCode, out var pol)) continue;
                var claim = new Claim
                {
                    OrgId = orgId,
                    PolicyId = pol.Id,
                    Code = cs.Code,
                    IncidentDate = today.AddDays(-cs.IncidentDaysAgo),
                    Description = cs.Desc,
                    ClaimAmount = cs.ClaimAmt,
                    AssessedAmount = cs.AssessedAmt,
                    NetApprovedAmount = cs.AssessedAmt,
                    EstimatedTotalAmount = cs.AssessedAmt.HasValue ? cs.ClaimAmt : null,
                    AssessmentNote = cs.Note,
                    AssessedBy = cs.By,
                    AssessedAt = cs.Status is ClaimStatus.Approved or ClaimStatus.Paid or ClaimStatus.Rejected ? now.AddDays(-Math.Max(0, cs.IncidentDaysAgo - 2)) : null,
                    PaidAt = cs.Status == ClaimStatus.Paid ? now.AddDays(-Math.Max(0, cs.IncidentDaysAgo - 4)) : null,
                    PayoutRefNo = cs.PayoutRef,
                    PayeeType = cs.Status == ClaimStatus.Paid ? "Garage" : null,
                    PayeeName = cs.Status == ClaimStatus.Paid ? cs.Garage : null,
                    SurveyorName = cs.Surveyor,
                    SurveyAssignedAt = cs.Surveyor != null ? now.AddDays(-cs.IncidentDaysAgo) : null,
                    SurveyCompletedAt = cs.PhotosChecked ? now.AddDays(-Math.Max(0, cs.IncidentDaysAgo - 1)) : null,
                    SurveyNote = cs.PhotosChecked ? "Đã kiểm tra 6 ảnh hiện trường, VIN & Odo hợp lệ" : null,
                    PhotosChecked = cs.PhotosChecked,
                    GarageName = cs.Garage,
                    FaultRatioPct = 100m,
                    DeductibleApplied = pol.DeductibleAmount > 0 ? pol.DeductibleAmount : 500_000m,
                    ApprovalLevel = (cs.AssessedAmt ?? cs.ClaimAmt) > 30_000_000m ? 2 : 1,
                    ApprovedByL1 = cs.Status is ClaimStatus.Approved or ClaimStatus.Paid ? cs.By : null,
                    ApprovedAtL1 = cs.Status is ClaimStatus.Approved or ClaimStatus.Paid ? now.AddDays(-Math.Max(0, cs.IncidentDaysAgo - 2)) : null,
                    SubrogationStatus = cs.SubStatus,
                    SubrogationExpected = cs.SubExp,
                    SubrogationRecovered = cs.SubRec,
                    RepairInvoiceNo = cs.Status == ClaimStatus.Paid ? $"HDGT-{cs.Code}" : null,
                    SlaDueAt = now.AddDays(-cs.IncidentDaysAgo + 5),
                    ClosedAt = cs.Status == ClaimStatus.Paid ? now.AddDays(-Math.Max(0, cs.IncidentDaysAgo - 4)) : null,
                    Status = cs.Status,
                    CreatedAt = now.AddDays(-cs.IncidentDaysAgo)
                };

                if (cs.Status is ClaimStatus.GarageEstimate or ClaimStatus.Approved or ClaimStatus.Paid && cs.AssessedAmt.HasValue)
                {
                    var partAmt = Math.Round(cs.ClaimAmt * 0.72m, 0);
                    var laborAmt = cs.ClaimAmt - partAmt;
                    claim.EstimateItems.Add(new ClaimEstimateItem
                    {
                        OrgId = orgId,
                        ItemType = "Phụ tùng",
                        PartName = "Cụm vật tư & linh kiện thay thế chính hãng",
                        Quantity = 1,
                        ProposedAmount = partAmt,
                        ApprovedAmount = Math.Max(0m, partAmt - (cs.ClaimAmt - cs.AssessedAmt.Value) + 500_000m),
                        DepreciationPct = 0m,
                        Note = "Theo báo giá Gara liên kết"
                    });
                    claim.EstimateItems.Add(new ClaimEstimateItem
                    {
                        OrgId = orgId,
                        ItemType = "Nhân công",
                        PartName = "Nhân công gò sơn, tháo lắp & cân chỉnh",
                        Quantity = 1,
                        ProposedAmount = laborAmt,
                        ApprovedAmount = laborAmt,
                        DepreciationPct = 0m,
                        Note = "Đơn giá nhân công chuẩn"
                    });
                }

                db.Claims.Add(claim);
            }
            else
            {
                if (string.IsNullOrWhiteSpace(cur.SurveyorName) && cs.Surveyor != null) cur.SurveyorName = cs.Surveyor;
                if (string.IsNullOrWhiteSpace(cur.GarageName) && cs.Garage != null) cur.GarageName = cs.Garage;
                if (!cur.PhotosChecked && cs.PhotosChecked) cur.PhotosChecked = true;
                if (!cur.NetApprovedAmount.HasValue && cur.AssessedAmount.HasValue) cur.NetApprovedAmount = cur.AssessedAmount;
                if (string.IsNullOrWhiteSpace(cur.SubrogationStatus))
                {
                    cur.SubrogationStatus = cs.SubStatus;
                    cur.SubrogationExpected = cs.SubExp;
                    cur.SubrogationRecovered = cs.SubRec;
                }
            }
        }
        await db.SaveChangesAsync();

        // 4. Seed Wave 2-3: PolicyEndorsements, RenewalTasks, CommissionLedgers, InsurerBordereaux, AuditLogs, IntegrationOutboxes
        if (!await db.PolicyEndorsements.IgnoreQueryFilters().AnyAsync(e => e.OrgId == orgId))
        {
            if (policiesByCode.TryGetValue("HDBH-2603-0001", out var p1) && policiesByCode.TryGetValue("HDBH-2603-0005", out var p5))
            {
                db.PolicyEndorsements.AddRange(
                    new PolicyEndorsement { OrgId = orgId, PolicyId = p1.Id, Code = "SDBS-2603-001", EndorsementType = "PlateNumberUpdate", EffectiveDate = today.AddDays(-5), BeforeSummary = "Biển tạm TMP-ACCENT01", AfterSummary = p1.VehiclePlate, NewPlate = p1.VehiclePlate, DeltaPremium = 0m, Status = "Issued", ApprovedBy = "Thẩm định viên Trần Minh", ApprovedAt = now.AddDays(-5), Note = "Cập nhật biển số chính thức sau đăng ký CA", CreatedAt = now.AddDays(-6) },
                    new PolicyEndorsement { OrgId = orgId, PolicyId = p5.Id, Code = "SDBS-2603-002", EndorsementType = "SumInsuredOrRiderChange", EffectiveDate = today.AddDays(-2), BeforeSummary = "STBH 1.400.000.000đ (Cơ bản)", AfterSummary = "STBH 1.469.000.000đ + Sửa chữa chính hãng", NewSumInsured = 1_469_000_000m, DeltaPremium = 1_250_000m, Status = "Approved", ApprovedBy = "Thẩm định viên Trần Minh", ApprovedAt = now.AddDays(-2), Note = "Bổ sung điều khoản sửa chữa chính hãng MiniService", CreatedAt = now.AddDays(-3) },
                    new PolicyEndorsement { OrgId = orgId, PolicyId = p1.Id, Code = "SDBS-2603-003", EndorsementType = "LienholderUpdate", EffectiveDate = today, BeforeSummary = "Chưa gắn Ngân hàng thụ hưởng", AfterSummary = "Bổ sung thụ hưởng VPBank (HĐTD 2026)", NewLienholderBank = "VPBank", DeltaPremium = 0m, Status = "PendingUW", Note = "Chờ duyệt bổ sung điều khoản thụ hưởng ngân hàng", CreatedAt = now.AddDays(-1) }
                );
                await db.SaveChangesAsync();
            }
        }

        if (!await db.RenewalTasks.IgnoreQueryFilters().AnyAsync(t => t.OrgId == orgId))
        {
            var pool = policiesByCode.Values.Where(p => p.DaysToExpiry <= 60 && p.Status != PolicyStatus.Cancelled).ToList();
            foreach (var p in pool)
            {
                var stage = p.DaysToExpiry < 0 ? "Lost" : p.DaysToExpiry <= 7 ? "Urgent_T7" : p.DaysToExpiry <= 15 ? "FollowUp_T15" : p.DaysToExpiry <= 30 ? "Contacted_T30" : "Scheduled_T45";
                db.RenewalTasks.Add(new RenewalTask
                {
                    OrgId = orgId,
                    PolicyId = p.Id,
                    AgentId = defaultAgentId,
                    DueDate = p.EndDate,
                    Stage = stage,
                    ProposedNcbLevel = 1,
                    QuotedRenewalPremium = Math.Round(p.Premium * 0.90m, 0),
                    OutcomeReason = p.DaysToExpiry < 0 ? "Chờ khách phản hồi tái tục" : null,
                    LastContactedAt = p.DaysToExpiry <= 30 ? now.AddDays(-2) : null,
                    Note = $"Task tái tục tự động trước hạn ({p.DaysToExpiry} ngày)"
                });
            }
            await db.SaveChangesAsync();
        }

        if (!await db.CommissionLedgers.IgnoreQueryFilters().AnyAsync(l => l.OrgId == orgId))
        {
            var bvPols = policiesByCode.Values.Where(p => p.Status is PolicyStatus.Active or PolicyStatus.Expired).ToList();
            var lIdx = 1;
            foreach (var p in bvPols)
            {
                var netBase = p.NetPremiumBeforeVat > 0 ? p.NetPremiumBeforeVat : Math.Round(p.Premium / 1.1m, 0);
                var commRate = p.Insurer?.CommissionRatePct ?? 15.0m;
                var gross = Math.Round(netBase * (commRate / 100m), 0);
                var share = Math.Round(gross * 0.40m, 0);
                db.CommissionLedgers.Add(new CommissionLedger
                {
                    OrgId = orgId,
                    PolicyId = p.Id,
                    ReceiptId = p.Receipts.FirstOrDefault()?.Id,
                    InsurerId = p.InsurerId,
                    AgentId = defaultAgentId,
                    Code = $"HH-2603-{lIdx:D4}",
                    NetPremiumBase = netBase,
                    GrossCommissionAmount = gross,
                    AgentShareAmount = share,
                    ClawbackAmount = 0m,
                    Status = lIdx <= 6 ? "Settled" : "Payable",
                    Note = $"Hoa hồng {commRate}% theo TT67/2023 cho {p.Code}",
                    CreatedAt = p.CreatedAt
                });
                lIdx++;
            }
            await db.SaveChangesAsync();
        }

        if (!await db.InsurerBordereaux.IgnoreQueryFilters().AnyAsync(b => b.OrgId == orgId))
        {
            var bvId = insurersByCode["BV"].Id;
            var pviId = insurersByCode["PVI"].Id;
            var bvPols = policiesByCode.Values.Where(p => p.InsurerId == bvId && p.Paid > 0).ToList();
            var pviPols = policiesByCode.Values.Where(p => p.InsurerId == pviId && p.Paid > 0).ToList();

            var bvCol = bvPols.Sum(p => p.Paid);
            var bvComm = Math.Round(bvPols.Sum(p => p.NetPremiumBeforeVat) * (insurersByCode["BV"].CommissionRatePct / 100m), 0);
            var pviCol = pviPols.Sum(p => p.Paid);
            var pviComm = Math.Round(pviPols.Sum(p => p.NetPremiumBeforeVat) * (insurersByCode["PVI"].CommissionRatePct / 100m), 0);

            db.InsurerBordereaux.AddRange(
                new InsurerBordereau { OrgId = orgId, InsurerId = bvId, Code = "BDX-BV-2603-01", PeriodFrom = today.AddDays(-30), PeriodTo = today, PolicyCount = bvPols.Count, TotalCollected = bvCol, RetainedCommission = bvComm, NetPayableToInsurer = Math.Max(0m, bvCol - bvComm), Status = "Reconciled", Note = "Bảng kê đối soát kỳ T3/2026 Bảo Việt", CreatedAt = now.AddDays(-1) },
                new InsurerBordereau { OrgId = orgId, InsurerId = pviId, Code = "BDX-PVI-2603-01", PeriodFrom = today.AddDays(-30), PeriodTo = today, PolicyCount = pviPols.Count, TotalCollected = pviCol, RetainedCommission = pviComm, NetPayableToInsurer = Math.Max(0m, pviCol - pviComm), Status = "Remitted", RemittedRefNo = "UNC-BDX-PVI-2603", RemittedAt = now.AddDays(-2), Note = "Đã chuyển khoản nộp phí ròng sau cấn trừ hoa hồng", CreatedAt = now.AddDays(-3) }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.AuditLogs.IgnoreQueryFilters().AnyAsync(a => a.OrgId == orgId))
        {
            db.AuditLogs.AddRange(
                new AuditLog { OrgId = orgId, EntityName = "Policy", EntityId = "HDBH-2603-0005", Action = "UnderwriteApprove", ActorName = "Trần Minh (UW)", ActorRole = "Underwriter", Summary = "Duyệt thẩm định gói VIP Hyundai Palisade (thụ hưởng Vietcombank)", CreatedAt = now.AddDays(-20) },
                new AuditLog { OrgId = orgId, EntityName = "Claim", EntityId = "BT-2603-004", Action = "PayoutApproved", ActorName = "Lê Kế Toán", ActorRole = "Finance", Summary = "Chi trả bồi thường UNC-BV-260312 cho MiniService Giải Phóng & ghi thu hồi thế quyền", CreatedAt = now.AddDays(-6) },
                new AuditLog { OrgId = orgId, EntityName = "InsurerBordereau", EntityId = "BDX-PVI-2603-01", Action = "Remitted", ActorName = "Lê Kế Toán", ActorRole = "Finance", Summary = "Chốt và chuyển khoản nộp phí PVI kỳ 2603 qua UNC-BDX-PVI-2603", CreatedAt = now.AddDays(-2) }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.IntegrationOutboxes.IgnoreQueryFilters().AnyAsync(o => o.OrgId == orgId))
        {
            db.IntegrationOutboxes.AddRange(
                new IntegrationOutbox { OrgId = orgId, TargetApp = "MiniShowroom", EventType = "PolicyIssued", IdempotencyKey = "SHOWROOM-SEED-001", PayloadJson = "{\"plate\":\"30A-123.45\",\"policyCode\":\"HDBH-2603-0001\"}", ResponseJson = "{\"status\":\"ok\"}", Status = "Processed", CreatedAt = now.AddDays(-10) },
                new IntegrationOutbox { OrgId = orgId, TargetApp = "MiniService", EventType = "RepairGuaranteeIssued", IdempotencyKey = "GARAGE-SEED-001", PayloadJson = "{\"claimCode\":\"BT-2603-001\",\"garage\":\"MiniService Cầu Giấy\"}", ResponseJson = "{\"status\":\"ok\"}", Status = "Processed", CreatedAt = now.AddDays(-4) },
                new IntegrationOutbox { OrgId = orgId, TargetApp = "QinvoiceLite", EventType = "Tt78InvoiceSynced", IdempotencyKey = "TT78-SEED-001", PayloadJson = "{\"policyCode\":\"HDBH-2603-0005\",\"serial\":\"1C26TMI\"}", ResponseJson = "{\"hiloStatus\":\"Accepted\"}", Status = "Processed", CreatedAt = now.AddDays(-2) }
            );
            await db.SaveChangesAsync();
        }
    }

    private static async Task ExecuteDbCommandsAsync(DbConnection conn, IEnumerable<string> sqls, bool ignoreErrors = false)
    {
        if (conn.State != ConnectionState.Open)
            await conn.OpenAsync();
        foreach (var s in sqls)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = s;
            try
            {
                await cmd.ExecuteNonQueryAsync();
            }
            catch (Exception ex) when (ignoreErrors)
            {
                Log.Debug("DB migration step ({Sql}): {Msg}", s.Length > 90 ? s[..90] : s, ex.Message);
            }
        }
    }

    private static async Task MigrateSqliteAutoAsync(AppDbContext db)
    {
        if (!db.Database.IsSqlite()) return;
        var def = TenantContext.DefaultOrgId;
        var sqls = new[]
        {
            // Orgs new columns
            "ALTER TABLE Orgs ADD COLUMN Code TEXT NOT NULL DEFAULT ''",
            "ALTER TABLE Orgs ADD COLUMN TaxCode TEXT NULL",
            "ALTER TABLE Orgs ADD COLUMN Address TEXT NULL",
            "ALTER TABLE Orgs ADD COLUMN ClaimApprovalLimitL1 REAL NOT NULL DEFAULT 30000000",
            "ALTER TABLE Orgs ADD COLUMN AutoUwMaxSumInsured REAL NOT NULL DEFAULT 1500000000",
            "ALTER TABLE Orgs ADD COLUMN RenewalLeadDays INTEGER NOT NULL DEFAULT 45",
            "ALTER TABLE Orgs ADD COLUMN IsActive INTEGER NOT NULL DEFAULT 1",

            // Insurers new columns
            "ALTER TABLE Insurers ADD COLUMN TaxCode TEXT NULL",
            "ALTER TABLE Insurers ADD COLUMN ClaimsHotline TEXT NULL",
            "ALTER TABLE Insurers ADD COLUMN CommissionRatePct REAL NOT NULL DEFAULT 15.0",
            "ALTER TABLE Insurers ADD COLUMN SettlementCycleDays INTEGER NOT NULL DEFAULT 15",
            "ALTER TABLE Insurers ADD COLUMN BankAccountNo TEXT NULL",
            "ALTER TABLE Insurers ADD COLUMN BankName TEXT NULL",
            "ALTER TABLE Insurers ADD COLUMN IsDefault INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE Insurers ADD COLUMN IsActive INTEGER NOT NULL DEFAULT 1",
            "ALTER TABLE Insurers ADD COLUMN UpdatedAt TEXT NULL",

            // Policies existing + Wave 2-3 columns
            "ALTER TABLE Policies ADD COLUMN CustomerId INTEGER NULL",
            "ALTER TABLE Policies ADD COLUMN VehicleId INTEGER NULL",
            "ALTER TABLE Policies ADD COLUMN AgentId INTEGER NULL",
            "ALTER TABLE Policies ADD COLUMN VehicleYear INTEGER NOT NULL DEFAULT 2026",
            "ALTER TABLE Policies ADD COLUMN UnderwritingStatus INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE Policies ADD COLUMN UnderwrittenBy TEXT NULL",
            "ALTER TABLE Policies ADD COLUMN UnderwrittenAt TEXT NULL",
            "ALTER TABLE Policies ADD COLUMN UnderwritingNote TEXT NULL",
            "ALTER TABLE Policies ADD COLUMN ParentPolicyId INTEGER NULL",
            "ALTER TABLE Policies ADD COLUMN LienholderBank TEXT NULL",
            "ALTER TABLE Policies ADD COLUMN IsCommercialUse INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE Policies ADD COLUMN SeatCount INTEGER NOT NULL DEFAULT 5",
            "ALTER TABLE Policies ADD COLUMN DeductibleAmount REAL NOT NULL DEFAULT 500000",
            "ALTER TABLE Policies ADD COLUMN NcbLevel INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE Policies ADD COLUMN NcbDiscountPct REAL NOT NULL DEFAULT 0",
            "ALTER TABLE Policies ADD COLUMN IncludesFloodClause INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE Policies ADD COLUMN IncludesTheftClause INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE Policies ADD COLUMN IncludesGenuineGarage INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE Policies ADD COLUMN NetPremiumBeforeVat REAL NOT NULL DEFAULT 0",
            "ALTER TABLE Policies ADD COLUMN VatAmount REAL NOT NULL DEFAULT 0",
            "ALTER TABLE Policies ADD COLUMN MotorFundAmount REAL NOT NULL DEFAULT 0",
            "ALTER TABLE Policies ADD COLUMN ProductCategory TEXT NOT NULL DEFAULT 'Motor'",
            "ALTER TABLE Policies ADD COLUMN CertificateQrToken TEXT NULL",
            "ALTER TABLE Policies ADD COLUMN RenewalContactCount INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE Policies ADD COLUMN LastRenewalContactAt TEXT NULL",
            "ALTER TABLE Policies ADD COLUMN LastRenewalContactNote TEXT NULL",
            "ALTER TABLE Policies ADD COLUMN RenewalOutcome TEXT NULL",
            "ALTER TABLE Policies ADD COLUMN CancelledAt TEXT NULL",
            "ALTER TABLE Policies ADD COLUMN CancelReason TEXT NULL",
            "ALTER TABLE Policies ADD COLUMN RefundAmount REAL NOT NULL DEFAULT 0",

            // Receipts columns
            "ALTER TABLE Receipts ADD COLUMN ReceiptType TEXT NOT NULL DEFAULT 'Payment'",
            "ALTER TABLE Receipts ADD COLUMN ReferenceNo TEXT NULL",
            "ALTER TABLE Receipts ADD COLUMN IsVoided INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE Receipts ADD COLUMN VoidedBy TEXT NULL",
            "ALTER TABLE Receipts ADD COLUMN VoidedAt TEXT NULL",
            "ALTER TABLE Receipts ADD COLUMN VoidReason TEXT NULL",
            "ALTER TABLE Receipts ADD COLUMN EinvoiceNo TEXT NULL",
            "ALTER TABLE Receipts ADD COLUMN EinvoiceLookupCode TEXT NULL",

            // Claims columns
            "ALTER TABLE Claims ADD COLUMN AssessedAmount REAL NULL",
            "ALTER TABLE Claims ADD COLUMN AssessmentNote TEXT NULL",
            "ALTER TABLE Claims ADD COLUMN AssessedBy TEXT NULL",
            "ALTER TABLE Claims ADD COLUMN AssessedAt TEXT NULL",
            "ALTER TABLE Claims ADD COLUMN PaidAt TEXT NULL",
            "ALTER TABLE Claims ADD COLUMN PayoutRefNo TEXT NULL",
            "ALTER TABLE Claims ADD COLUMN SurveyorName TEXT NULL",
            "ALTER TABLE Claims ADD COLUMN SurveyAssignedAt TEXT NULL",
            "ALTER TABLE Claims ADD COLUMN SurveyCompletedAt TEXT NULL",
            "ALTER TABLE Claims ADD COLUMN SurveyNote TEXT NULL",
            "ALTER TABLE Claims ADD COLUMN PhotosChecked INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE Claims ADD COLUMN GarageName TEXT NULL",
            "ALTER TABLE Claims ADD COLUMN DepreciationPct REAL NOT NULL DEFAULT 0",
            "ALTER TABLE Claims ADD COLUMN DepreciationAmount REAL NOT NULL DEFAULT 0",
            "ALTER TABLE Claims ADD COLUMN FaultRatioPct REAL NOT NULL DEFAULT 100",
            "ALTER TABLE Claims ADD COLUMN DeductibleApplied REAL NOT NULL DEFAULT 500000",
            "ALTER TABLE Claims ADD COLUMN PenaltyDeductionAmount REAL NOT NULL DEFAULT 0",
            "ALTER TABLE Claims ADD COLUMN EstimatedTotalAmount REAL NULL",
            "ALTER TABLE Claims ADD COLUMN NetApprovedAmount REAL NULL",
            "ALTER TABLE Claims ADD COLUMN ApprovalLevel INTEGER NOT NULL DEFAULT 1",
            "ALTER TABLE Claims ADD COLUMN ApprovedByL1 TEXT NULL",
            "ALTER TABLE Claims ADD COLUMN ApprovedAtL1 TEXT NULL",
            "ALTER TABLE Claims ADD COLUMN ApprovedByL2 TEXT NULL",
            "ALTER TABLE Claims ADD COLUMN ApprovedAtL2 TEXT NULL",
            "ALTER TABLE Claims ADD COLUMN PayeeType TEXT NULL",
            "ALTER TABLE Claims ADD COLUMN PayeeName TEXT NULL",
            "ALTER TABLE Claims ADD COLUMN LienholderReleased INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE Claims ADD COLUMN LienholderReleaseRef TEXT NULL",
            "ALTER TABLE Claims ADD COLUMN RepairInvoiceNo TEXT NULL",
            "ALTER TABLE Claims ADD COLUMN SubrogationStatus TEXT NULL",
            "ALTER TABLE Claims ADD COLUMN SubrogationExpected REAL NOT NULL DEFAULT 0",
            "ALTER TABLE Claims ADD COLUMN SubrogationRecovered REAL NOT NULL DEFAULT 0",
            "ALTER TABLE Claims ADD COLUMN SubrogationNote TEXT NULL",
            "ALTER TABLE Claims ADD COLUMN RiskScore INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE Claims ADD COLUMN SlaDueAt TEXT NULL",
            "ALTER TABLE Claims ADD COLUMN ClosedAt TEXT NULL",

            // Wave 1-3 Tables
            $"CREATE TABLE IF NOT EXISTS ClaimEstimateItems (Id INTEGER PRIMARY KEY AUTOINCREMENT, OrgId TEXT NOT NULL DEFAULT '{def}', ClaimId INTEGER NOT NULL REFERENCES Claims(Id) ON DELETE CASCADE, ItemType TEXT NOT NULL DEFAULT 'Phụ tùng', PartName TEXT NOT NULL DEFAULT '', Quantity INTEGER NOT NULL DEFAULT 1, ProposedAmount REAL NOT NULL DEFAULT 0, ApprovedAmount REAL NOT NULL DEFAULT 0, DepreciationPct REAL NOT NULL DEFAULT 0, Note TEXT NULL)",
            $"CREATE TABLE IF NOT EXISTS CodeSequences (Id INTEGER PRIMARY KEY AUTOINCREMENT, OrgId TEXT NOT NULL DEFAULT '{def}', Prefix TEXT NOT NULL DEFAULT '', PeriodKey TEXT NOT NULL DEFAULT '', NextVal INTEGER NOT NULL DEFAULT 1)",
            $"CREATE TABLE IF NOT EXISTS Customers (Id INTEGER PRIMARY KEY AUTOINCREMENT, OrgId TEXT NOT NULL DEFAULT '{def}', CustomerCode TEXT NOT NULL DEFAULT '', CustomerType TEXT NOT NULL DEFAULT 'Individual', FullName TEXT NOT NULL DEFAULT '', IdentityOrTaxNo TEXT NOT NULL DEFAULT '', Phone TEXT NOT NULL DEFAULT '', Email TEXT NULL, Address TEXT NULL, ProvinceCity TEXT NULL, KycStatus TEXT NOT NULL DEFAULT 'Verified', CustomerTier TEXT NOT NULL DEFAULT 'Standard', ConsentPersonalDataAt TEXT NULL, IsActive INTEGER NOT NULL DEFAULT 1, CreatedAt TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP)",
            $"CREATE TABLE IF NOT EXISTS Vehicles (Id INTEGER PRIMARY KEY AUTOINCREMENT, OrgId TEXT NOT NULL DEFAULT '{def}', CustomerId INTEGER NULL, PlateNumber TEXT NOT NULL DEFAULT '', NormalizedPlate TEXT NOT NULL DEFAULT '', VinNumber TEXT NULL, EngineNumber TEXT NULL, Brand TEXT NOT NULL DEFAULT 'Hyundai', Model TEXT NOT NULL DEFAULT '', ManufactureYear INTEGER NOT NULL DEFAULT 2026, VehicleCategory TEXT NOT NULL DEFAULT 'SedanUnder6', UsageType TEXT NOT NULL DEFAULT 'NonCommercial', SeatCount INTEGER NOT NULL DEFAULT 5, EstimatedMarketValue REAL NOT NULL DEFAULT 0, CurrentNcbLevel INTEGER NOT NULL DEFAULT 0, IsElectricVehicle INTEGER NOT NULL DEFAULT 0, IsBlacklisted INTEGER NOT NULL DEFAULT 0, BlacklistReason TEXT NULL, IsActive INTEGER NOT NULL DEFAULT 1, CreatedAt TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP)",
            $"CREATE TABLE IF NOT EXISTS ProductTariffs (Id INTEGER PRIMARY KEY AUTOINCREMENT, OrgId TEXT NOT NULL DEFAULT '{def}', InsurerId INTEGER NOT NULL, ProductCode TEXT NOT NULL DEFAULT '', ProductName TEXT NOT NULL DEFAULT '', InsuranceType INTEGER NOT NULL DEFAULT 1, VehicleCategory TEXT NOT NULL DEFAULT 'SedanUnder6', UsageType TEXT NOT NULL DEFAULT 'NonCommercial', MinVehicleAge INTEGER NOT NULL DEFAULT 0, MaxVehicleAge INTEGER NOT NULL DEFAULT 15, FixedNetPremium REAL NOT NULL DEFAULT 0, BaseRatePct REAL NOT NULL DEFAULT 1.4, MinPremium REAL NOT NULL DEFAULT 437000, VatRatePct REAL NOT NULL DEFAULT 10, MotorFundPct REAL NOT NULL DEFAULT 1, EffectiveFrom TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP, IsActive INTEGER NOT NULL DEFAULT 1)",
            $"CREATE TABLE IF NOT EXISTS CoverageRiders (Id INTEGER PRIMARY KEY AUTOINCREMENT, OrgId TEXT NOT NULL DEFAULT '{def}', Code TEXT NOT NULL DEFAULT '', Name TEXT NOT NULL DEFAULT '', InsurerId INTEGER NULL, ApplicableType INTEGER NOT NULL DEFAULT 1, PricingMode TEXT NOT NULL DEFAULT 'PercentOfSumInsured', RateOrAmount REAL NOT NULL DEFAULT 0.1, MinFee REAL NOT NULL DEFAULT 0, DeductibleLevel REAL NOT NULL DEFAULT 500000, CoverageSummary TEXT NULL, IsActive INTEGER NOT NULL DEFAULT 1)",
            $"CREATE TABLE IF NOT EXISTS BrokerAgents (Id INTEGER PRIMARY KEY AUTOINCREMENT, OrgId TEXT NOT NULL DEFAULT '{def}', AgentCode TEXT NOT NULL DEFAULT '', FullName TEXT NOT NULL DEFAULT '', Phone TEXT NOT NULL DEFAULT '', Email TEXT NULL, ChannelType TEXT NOT NULL DEFAULT 'ShowroomStaff', AgentLicenseNo TEXT NOT NULL DEFAULT '', LicenseExpiryDate TEXT NULL, TaxCode TEXT NULL, BankAccountNo TEXT NULL, BankName TEXT NULL, IsActive INTEGER NOT NULL DEFAULT 1, CreatedAt TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP)",
            $"CREATE TABLE IF NOT EXISTS Garages (Id INTEGER PRIMARY KEY AUTOINCREMENT, OrgId TEXT NOT NULL DEFAULT '{def}', GarageCode TEXT NOT NULL DEFAULT '', Name TEXT NOT NULL DEFAULT '', GarageTier TEXT NOT NULL DEFAULT 'AuthorizedOEM', ProvinceCity TEXT NULL, Address TEXT NULL, Hotline TEXT NULL, ServiceAdvisorName TEXT NULL, TaxCode TEXT NULL, BankAccountNo TEXT NULL, BankName TEXT NULL, IsLinkedMiniService INTEGER NOT NULL DEFAULT 1, MiniServiceEndpoint TEXT NULL, HasDirectGuarantee INTEGER NOT NULL DEFAULT 1, StandardLaborRate REAL NOT NULL DEFAULT 350000, PartsDiscountPct REAL NOT NULL DEFAULT 5, AvgRepairTatDays REAL NOT NULL DEFAULT 3.2, IsActive INTEGER NOT NULL DEFAULT 1)",
            $"CREATE TABLE IF NOT EXISTS BankLienholders (Id INTEGER PRIMARY KEY AUTOINCREMENT, OrgId TEXT NOT NULL DEFAULT '{def}', BankCode TEXT NOT NULL DEFAULT '', BankName TEXT NOT NULL DEFAULT '', BranchName TEXT NULL, LienContactName TEXT NULL, LienContactEmail TEXT NULL, Hotline TEXT NULL, StandardLienClause TEXT NOT NULL DEFAULT '', RequireReleaseOverAmount REAL NOT NULL DEFAULT 10000000, IsActive INTEGER NOT NULL DEFAULT 1)",
            $"CREATE TABLE IF NOT EXISTS CommissionSchemes (Id INTEGER PRIMARY KEY AUTOINCREMENT, OrgId TEXT NOT NULL DEFAULT '{def}', InsurerId INTEGER NOT NULL, InsuranceType INTEGER NOT NULL DEFAULT 1, ChannelType TEXT NOT NULL DEFAULT 'ShowroomStaff', InsurerCommissionPct REAL NOT NULL DEFAULT 15, LegalCapPct REAL NOT NULL DEFAULT 20, AgentSharePct REAL NOT NULL DEFAULT 40, ManagerOverridePct REAL NOT NULL DEFAULT 5, ClawbackWindowDays INTEGER NOT NULL DEFAULT 365, EffectiveFrom TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP, IsActive INTEGER NOT NULL DEFAULT 1)",
            $"CREATE TABLE IF NOT EXISTS PolicyEndorsements (Id INTEGER PRIMARY KEY AUTOINCREMENT, OrgId TEXT NOT NULL DEFAULT '{def}', PolicyId INTEGER NOT NULL, Code TEXT NOT NULL DEFAULT '', EndorsementType TEXT NOT NULL DEFAULT 'PlateNumberUpdate', EffectiveDate TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP, BeforeSummary TEXT NOT NULL DEFAULT '', AfterSummary TEXT NOT NULL DEFAULT '', NewPlate TEXT NULL, NewCustomerName TEXT NULL, NewSumInsured REAL NULL, NewLienholderBank TEXT NULL, DeltaPremium REAL NOT NULL DEFAULT 0, Status TEXT NOT NULL DEFAULT 'PendingUW', ApprovedBy TEXT NULL, ApprovedAt TEXT NULL, Note TEXT NULL, CreatedAt TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP)",
            $"CREATE TABLE IF NOT EXISTS RenewalTasks (Id INTEGER PRIMARY KEY AUTOINCREMENT, OrgId TEXT NOT NULL DEFAULT '{def}', PolicyId INTEGER NOT NULL, AgentId INTEGER NULL, DueDate TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP, Stage TEXT NOT NULL DEFAULT 'Scheduled_T45', ProposedNcbLevel INTEGER NOT NULL DEFAULT 0, QuotedRenewalPremium REAL NOT NULL DEFAULT 0, OutcomeReason TEXT NULL, RenewedPolicyId INTEGER NULL, LastContactedAt TEXT NULL, Note TEXT NULL, CreatedAt TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP)",
            $"CREATE TABLE IF NOT EXISTS CommissionLedgers (Id INTEGER PRIMARY KEY AUTOINCREMENT, OrgId TEXT NOT NULL DEFAULT '{def}', PolicyId INTEGER NOT NULL, ReceiptId INTEGER NULL, InsurerId INTEGER NOT NULL, AgentId INTEGER NULL, Code TEXT NOT NULL DEFAULT '', NetPremiumBase REAL NOT NULL DEFAULT 0, GrossCommissionAmount REAL NOT NULL DEFAULT 0, AgentShareAmount REAL NOT NULL DEFAULT 0, ClawbackAmount REAL NOT NULL DEFAULT 0, Status TEXT NOT NULL DEFAULT 'Accrued', BordereauId INTEGER NULL, Note TEXT NULL, CreatedAt TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP)",
            $"CREATE TABLE IF NOT EXISTS InsurerBordereaux (Id INTEGER PRIMARY KEY AUTOINCREMENT, OrgId TEXT NOT NULL DEFAULT '{def}', InsurerId INTEGER NOT NULL, Code TEXT NOT NULL DEFAULT '', PeriodFrom TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP, PeriodTo TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP, PolicyCount INTEGER NOT NULL DEFAULT 0, TotalCollected REAL NOT NULL DEFAULT 0, RetainedCommission REAL NOT NULL DEFAULT 0, NetPayableToInsurer REAL NOT NULL DEFAULT 0, Status TEXT NOT NULL DEFAULT 'Draft', RemittedRefNo TEXT NULL, RemittedAt TEXT NULL, Note TEXT NULL, CreatedAt TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP)",
            $"CREATE TABLE IF NOT EXISTS AuditLogs (Id INTEGER PRIMARY KEY AUTOINCREMENT, OrgId TEXT NOT NULL DEFAULT '{def}', EntityName TEXT NOT NULL DEFAULT '', EntityId TEXT NOT NULL DEFAULT '', Action TEXT NOT NULL DEFAULT '', ActorName TEXT NOT NULL DEFAULT 'System', ActorRole TEXT NOT NULL DEFAULT 'Admin', Summary TEXT NOT NULL DEFAULT '', CreatedAt TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP)",
            $"CREATE TABLE IF NOT EXISTS IntegrationOutboxes (Id INTEGER PRIMARY KEY AUTOINCREMENT, OrgId TEXT NOT NULL DEFAULT '{def}', TargetApp TEXT NOT NULL DEFAULT '', EventType TEXT NOT NULL DEFAULT '', IdempotencyKey TEXT NOT NULL DEFAULT '', PayloadJson TEXT NOT NULL DEFAULT '{{}}', ResponseJson TEXT NULL, Status TEXT NOT NULL DEFAULT 'Processed', RetryCount INTEGER NOT NULL DEFAULT 0, CreatedAt TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP)"
        };

        await ExecuteDbCommandsAsync(db.Database.GetDbConnection(), sqls, ignoreErrors: true);
    }

    private static async Task MigratePostgresAsync(AppDbContext db)
    {
        if (!db.Database.IsNpgsql()) return;
        var def = TenantContext.DefaultOrgId;
        var sql = new List<string>
        {
            "CREATE SCHEMA IF NOT EXISTS miniinsurance",
            "CREATE TABLE IF NOT EXISTS miniinsurance.\"Orgs\" (\"Id\" uuid PRIMARY KEY, \"Name\" text NOT NULL DEFAULT '', \"Code\" text NOT NULL DEFAULT '', \"TaxCode\" text NULL, \"Address\" text NULL, \"ApiKey\" text NOT NULL DEFAULT '', \"ClaimApprovalLimitL1\" numeric(18,2) NOT NULL DEFAULT 30000000, \"AutoUwMaxSumInsured\" numeric(18,2) NOT NULL DEFAULT 1500000000, \"RenewalLeadDays\" integer NOT NULL DEFAULT 45, \"IsActive\" boolean NOT NULL DEFAULT true, \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            "ALTER TABLE miniinsurance.\"Orgs\" ADD COLUMN IF NOT EXISTS \"Code\" text NOT NULL DEFAULT ''",
            "ALTER TABLE miniinsurance.\"Orgs\" ADD COLUMN IF NOT EXISTS \"TaxCode\" text NULL",
            "ALTER TABLE miniinsurance.\"Orgs\" ADD COLUMN IF NOT EXISTS \"Address\" text NULL",
            "ALTER TABLE miniinsurance.\"Orgs\" ADD COLUMN IF NOT EXISTS \"ClaimApprovalLimitL1\" numeric(18,2) NOT NULL DEFAULT 30000000",
            "ALTER TABLE miniinsurance.\"Orgs\" ADD COLUMN IF NOT EXISTS \"AutoUwMaxSumInsured\" numeric(18,2) NOT NULL DEFAULT 1500000000",
            "ALTER TABLE miniinsurance.\"Orgs\" ADD COLUMN IF NOT EXISTS \"RenewalLeadDays\" integer NOT NULL DEFAULT 45",
            "ALTER TABLE miniinsurance.\"Orgs\" ADD COLUMN IF NOT EXISTS \"IsActive\" boolean NOT NULL DEFAULT true",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_Orgs_ApiKey\" ON miniinsurance.\"Orgs\" (\"ApiKey\")",

            $"CREATE TABLE IF NOT EXISTS miniinsurance.\"Insurers\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"Code\" text NOT NULL DEFAULT '', \"Name\" text NOT NULL DEFAULT '', \"Hotline\" text NULL, \"TaxCode\" text NULL, \"ClaimsHotline\" text NULL, \"CommissionRatePct\" numeric(5,2) NOT NULL DEFAULT 15.0, \"SettlementCycleDays\" integer NOT NULL DEFAULT 15, \"BankAccountNo\" text NULL, \"BankName\" text NULL, \"IsDefault\" boolean NOT NULL DEFAULT false, \"IsActive\" boolean NOT NULL DEFAULT true, \"UpdatedAt\" timestamp NULL)",
            $"CREATE TABLE IF NOT EXISTS miniinsurance.\"Policies\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"Code\" text NOT NULL DEFAULT '', \"CustomerId\" integer NULL, \"VehicleId\" integer NULL, \"AgentId\" integer NULL, \"CustomerName\" text NOT NULL DEFAULT '', \"CustomerPhone\" text NULL, \"VehiclePlate\" text NOT NULL DEFAULT '', \"VehicleModel\" text NULL, \"VehicleYear\" integer NOT NULL DEFAULT 2026, \"InsurerId\" integer NOT NULL REFERENCES miniinsurance.\"Insurers\"(\"Id\") ON DELETE RESTRICT, \"Type\" integer NOT NULL DEFAULT 0, \"SumInsured\" numeric(18,2) NOT NULL DEFAULT 0, \"Premium\" numeric(18,2) NOT NULL DEFAULT 0, \"StartDate\" timestamp NOT NULL DEFAULT now(), \"EndDate\" timestamp NOT NULL DEFAULT now(), \"Status\" integer NOT NULL DEFAULT 0, \"UnderwritingStatus\" integer NOT NULL DEFAULT 0, \"UnderwrittenBy\" text NULL, \"UnderwrittenAt\" timestamp NULL, \"UnderwritingNote\" text NULL, \"Note\" text NULL, \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            $"CREATE TABLE IF NOT EXISTS miniinsurance.\"Receipts\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"PolicyId\" integer NOT NULL REFERENCES miniinsurance.\"Policies\"(\"Id\") ON DELETE CASCADE, \"Amount\" numeric(18,2) NOT NULL DEFAULT 0, \"Method\" text NOT NULL DEFAULT '', \"ReceiptType\" text NOT NULL DEFAULT 'Payment', \"ReferenceNo\" text NULL, \"PaidAt\" timestamp NOT NULL DEFAULT now(), \"IsVoided\" boolean NOT NULL DEFAULT false, \"VoidedBy\" text NULL, \"VoidedAt\" timestamp NULL, \"VoidReason\" text NULL, \"EinvoiceNo\" text NULL, \"EinvoiceLookupCode\" text NULL)",
            $"CREATE TABLE IF NOT EXISTS miniinsurance.\"Claims\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"Code\" text NOT NULL DEFAULT '', \"PolicyId\" integer NOT NULL REFERENCES miniinsurance.\"Policies\"(\"Id\") ON DELETE CASCADE, \"IncidentDate\" timestamp NOT NULL DEFAULT now(), \"Description\" text NOT NULL DEFAULT '', \"ClaimAmount\" numeric(18,2) NOT NULL DEFAULT 0, \"AssessedAmount\" numeric(18,2) NULL, \"AssessmentNote\" text NULL, \"AssessedBy\" text NULL, \"AssessedAt\" timestamp NULL, \"PaidAt\" timestamp NULL, \"PayoutRefNo\" text NULL, \"Status\" integer NOT NULL DEFAULT 0, \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            $"CREATE TABLE IF NOT EXISTS miniinsurance.\"ClaimEstimateItems\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"ClaimId\" integer NOT NULL REFERENCES miniinsurance.\"Claims\"(\"Id\") ON DELETE CASCADE, \"ItemType\" text NOT NULL DEFAULT 'Phụ tùng', \"PartName\" text NOT NULL DEFAULT '', \"Quantity\" integer NOT NULL DEFAULT 1, \"ProposedAmount\" numeric(18,2) NOT NULL DEFAULT 0, \"ApprovedAmount\" numeric(18,2) NOT NULL DEFAULT 0, \"DepreciationPct\" numeric(5,2) NOT NULL DEFAULT 0, \"Note\" text NULL)",
            $"CREATE TABLE IF NOT EXISTS miniinsurance.\"CodeSequences\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"Prefix\" text NOT NULL DEFAULT '', \"PeriodKey\" text NOT NULL DEFAULT '', \"NextVal\" integer NOT NULL DEFAULT 1)",

            // Wave 2-3 Tables
            $"CREATE TABLE IF NOT EXISTS miniinsurance.\"Customers\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"CustomerCode\" text NOT NULL DEFAULT '', \"CustomerType\" text NOT NULL DEFAULT 'Individual', \"FullName\" text NOT NULL DEFAULT '', \"IdentityOrTaxNo\" text NOT NULL DEFAULT '', \"Phone\" text NOT NULL DEFAULT '', \"Email\" text NULL, \"Address\" text NULL, \"ProvinceCity\" text NULL, \"KycStatus\" text NOT NULL DEFAULT 'Verified', \"CustomerTier\" text NOT NULL DEFAULT 'Standard', \"ConsentPersonalDataAt\" timestamp NULL, \"IsActive\" boolean NOT NULL DEFAULT true, \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            $"CREATE TABLE IF NOT EXISTS miniinsurance.\"Vehicles\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"CustomerId\" integer NULL, \"PlateNumber\" text NOT NULL DEFAULT '', \"NormalizedPlate\" text NOT NULL DEFAULT '', \"VinNumber\" text NULL, \"EngineNumber\" text NULL, \"Brand\" text NOT NULL DEFAULT 'Hyundai', \"Model\" text NOT NULL DEFAULT '', \"ManufactureYear\" integer NOT NULL DEFAULT 2026, \"VehicleCategory\" text NOT NULL DEFAULT 'SedanUnder6', \"UsageType\" text NOT NULL DEFAULT 'NonCommercial', \"SeatCount\" integer NOT NULL DEFAULT 5, \"EstimatedMarketValue\" numeric(18,2) NOT NULL DEFAULT 0, \"CurrentNcbLevel\" integer NOT NULL DEFAULT 0, \"IsElectricVehicle\" boolean NOT NULL DEFAULT false, \"IsBlacklisted\" boolean NOT NULL DEFAULT false, \"BlacklistReason\" text NULL, \"IsActive\" boolean NOT NULL DEFAULT true, \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            $"CREATE TABLE IF NOT EXISTS miniinsurance.\"ProductTariffs\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"InsurerId\" integer NOT NULL, \"ProductCode\" text NOT NULL DEFAULT '', \"ProductName\" text NOT NULL DEFAULT '', \"InsuranceType\" integer NOT NULL DEFAULT 1, \"VehicleCategory\" text NOT NULL DEFAULT 'SedanUnder6', \"UsageType\" text NOT NULL DEFAULT 'NonCommercial', \"MinVehicleAge\" integer NOT NULL DEFAULT 0, \"MaxVehicleAge\" integer NOT NULL DEFAULT 15, \"FixedNetPremium\" numeric(18,2) NOT NULL DEFAULT 0, \"BaseRatePct\" numeric(6,4) NOT NULL DEFAULT 1.4, \"MinPremium\" numeric(18,2) NOT NULL DEFAULT 437000, \"VatRatePct\" numeric(5,2) NOT NULL DEFAULT 10, \"MotorFundPct\" numeric(5,2) NOT NULL DEFAULT 1, \"EffectiveFrom\" timestamp NOT NULL DEFAULT now(), \"IsActive\" boolean NOT NULL DEFAULT true)",
            $"CREATE TABLE IF NOT EXISTS miniinsurance.\"CoverageRiders\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"Code\" text NOT NULL DEFAULT '', \"Name\" text NOT NULL DEFAULT '', \"InsurerId\" integer NULL, \"ApplicableType\" integer NOT NULL DEFAULT 1, \"PricingMode\" text NOT NULL DEFAULT 'PercentOfSumInsured', \"RateOrAmount\" numeric(18,4) NOT NULL DEFAULT 0.1, \"MinFee\" numeric(18,2) NOT NULL DEFAULT 0, \"DeductibleLevel\" numeric(18,2) NOT NULL DEFAULT 500000, \"CoverageSummary\" text NULL, \"IsActive\" boolean NOT NULL DEFAULT true)",
            $"CREATE TABLE IF NOT EXISTS miniinsurance.\"BrokerAgents\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"AgentCode\" text NOT NULL DEFAULT '', \"FullName\" text NOT NULL DEFAULT '', \"Phone\" text NOT NULL DEFAULT '', \"Email\" text NULL, \"ChannelType\" text NOT NULL DEFAULT 'ShowroomStaff', \"AgentLicenseNo\" text NOT NULL DEFAULT '', \"LicenseExpiryDate\" timestamp NULL, \"TaxCode\" text NULL, \"BankAccountNo\" text NULL, \"BankName\" text NULL, \"IsActive\" boolean NOT NULL DEFAULT true, \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            $"CREATE TABLE IF NOT EXISTS miniinsurance.\"Garages\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"GarageCode\" text NOT NULL DEFAULT '', \"Name\" text NOT NULL DEFAULT '', \"GarageTier\" text NOT NULL DEFAULT 'AuthorizedOEM', \"ProvinceCity\" text NULL, \"Address\" text NULL, \"Hotline\" text NULL, \"ServiceAdvisorName\" text NULL, \"TaxCode\" text NULL, \"BankAccountNo\" text NULL, \"BankName\" text NULL, \"IsLinkedMiniService\" boolean NOT NULL DEFAULT true, \"MiniServiceEndpoint\" text NULL, \"HasDirectGuarantee\" boolean NOT NULL DEFAULT true, \"StandardLaborRate\" numeric(18,2) NOT NULL DEFAULT 350000, \"PartsDiscountPct\" numeric(5,2) NOT NULL DEFAULT 5, \"AvgRepairTatDays\" numeric(5,1) NOT NULL DEFAULT 3.2, \"IsActive\" boolean NOT NULL DEFAULT true)",
            $"CREATE TABLE IF NOT EXISTS miniinsurance.\"BankLienholders\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"BankCode\" text NOT NULL DEFAULT '', \"BankName\" text NOT NULL DEFAULT '', \"BranchName\" text NULL, \"LienContactName\" text NULL, \"LienContactEmail\" text NULL, \"Hotline\" text NULL, \"StandardLienClause\" text NOT NULL DEFAULT '', \"RequireReleaseOverAmount\" numeric(18,2) NOT NULL DEFAULT 10000000, \"IsActive\" boolean NOT NULL DEFAULT true)",
            $"CREATE TABLE IF NOT EXISTS miniinsurance.\"CommissionSchemes\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"InsurerId\" integer NOT NULL, \"InsuranceType\" integer NOT NULL DEFAULT 1, \"ChannelType\" text NOT NULL DEFAULT 'ShowroomStaff', \"InsurerCommissionPct\" numeric(5,2) NOT NULL DEFAULT 15, \"LegalCapPct\" numeric(5,2) NOT NULL DEFAULT 20, \"AgentSharePct\" numeric(5,2) NOT NULL DEFAULT 40, \"ManagerOverridePct\" numeric(5,2) NOT NULL DEFAULT 5, \"ClawbackWindowDays\" integer NOT NULL DEFAULT 365, \"EffectiveFrom\" timestamp NOT NULL DEFAULT now(), \"IsActive\" boolean NOT NULL DEFAULT true)",
            $"CREATE TABLE IF NOT EXISTS miniinsurance.\"PolicyEndorsements\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"PolicyId\" integer NOT NULL, \"Code\" text NOT NULL DEFAULT '', \"EndorsementType\" text NOT NULL DEFAULT 'PlateNumberUpdate', \"EffectiveDate\" timestamp NOT NULL DEFAULT now(), \"BeforeSummary\" text NOT NULL DEFAULT '', \"AfterSummary\" text NOT NULL DEFAULT '', \"NewPlate\" text NULL, \"NewCustomerName\" text NULL, \"NewSumInsured\" numeric(18,2) NULL, \"NewLienholderBank\" text NULL, \"DeltaPremium\" numeric(18,2) NOT NULL DEFAULT 0, \"Status\" text NOT NULL DEFAULT 'PendingUW', \"ApprovedBy\" text NULL, \"ApprovedAt\" timestamp NULL, \"Note\" text NULL, \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            $"CREATE TABLE IF NOT EXISTS miniinsurance.\"RenewalTasks\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"PolicyId\" integer NOT NULL, \"AgentId\" integer NULL, \"DueDate\" timestamp NOT NULL DEFAULT now(), \"Stage\" text NOT NULL DEFAULT 'Scheduled_T45', \"ProposedNcbLevel\" integer NOT NULL DEFAULT 0, \"QuotedRenewalPremium\" numeric(18,2) NOT NULL DEFAULT 0, \"OutcomeReason\" text NULL, \"RenewedPolicyId\" integer NULL, \"LastContactedAt\" timestamp NULL, \"Note\" text NULL, \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            $"CREATE TABLE IF NOT EXISTS miniinsurance.\"CommissionLedgers\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"PolicyId\" integer NOT NULL, \"ReceiptId\" integer NULL, \"InsurerId\" integer NOT NULL, \"AgentId\" integer NULL, \"Code\" text NOT NULL DEFAULT '', \"NetPremiumBase\" numeric(18,2) NOT NULL DEFAULT 0, \"GrossCommissionAmount\" numeric(18,2) NOT NULL DEFAULT 0, \"AgentShareAmount\" numeric(18,2) NOT NULL DEFAULT 0, \"ClawbackAmount\" numeric(18,2) NOT NULL DEFAULT 0, \"Status\" text NOT NULL DEFAULT 'Accrued', \"BordereauId\" integer NULL, \"Note\" text NULL, \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            $"CREATE TABLE IF NOT EXISTS miniinsurance.\"InsurerBordereaux\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"InsurerId\" integer NOT NULL, \"Code\" text NOT NULL DEFAULT '', \"PeriodFrom\" timestamp NOT NULL DEFAULT now(), \"PeriodTo\" timestamp NOT NULL DEFAULT now(), \"PolicyCount\" integer NOT NULL DEFAULT 0, \"TotalCollected\" numeric(18,2) NOT NULL DEFAULT 0, \"RetainedCommission\" numeric(18,2) NOT NULL DEFAULT 0, \"NetPayableToInsurer\" numeric(18,2) NOT NULL DEFAULT 0, \"Status\" text NOT NULL DEFAULT 'Draft', \"RemittedRefNo\" text NULL, \"RemittedAt\" timestamp NULL, \"Note\" text NULL, \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            $"CREATE TABLE IF NOT EXISTS miniinsurance.\"AuditLogs\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"EntityName\" text NOT NULL DEFAULT '', \"EntityId\" text NOT NULL DEFAULT '', \"Action\" text NOT NULL DEFAULT '', \"ActorName\" text NOT NULL DEFAULT 'System', \"ActorRole\" text NOT NULL DEFAULT 'Admin', \"Summary\" text NOT NULL DEFAULT '', \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            $"CREATE TABLE IF NOT EXISTS miniinsurance.\"IntegrationOutboxes\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"TargetApp\" text NOT NULL DEFAULT '', \"EventType\" text NOT NULL DEFAULT '', \"IdempotencyKey\" text NOT NULL DEFAULT '', \"PayloadJson\" text NOT NULL DEFAULT '{{}}', \"ResponseJson\" text NULL, \"Status\" text NOT NULL DEFAULT 'Processed', \"RetryCount\" integer NOT NULL DEFAULT 0, \"CreatedAt\" timestamp NOT NULL DEFAULT now())",

            // Column upgrades on existing tables
            "ALTER TABLE miniinsurance.\"Insurers\" ADD COLUMN IF NOT EXISTS \"TaxCode\" text NULL",
            "ALTER TABLE miniinsurance.\"Insurers\" ADD COLUMN IF NOT EXISTS \"ClaimsHotline\" text NULL",
            "ALTER TABLE miniinsurance.\"Insurers\" ADD COLUMN IF NOT EXISTS \"CommissionRatePct\" numeric(5,2) NOT NULL DEFAULT 15.0",
            "ALTER TABLE miniinsurance.\"Insurers\" ADD COLUMN IF NOT EXISTS \"SettlementCycleDays\" integer NOT NULL DEFAULT 15",
            "ALTER TABLE miniinsurance.\"Insurers\" ADD COLUMN IF NOT EXISTS \"BankAccountNo\" text NULL",
            "ALTER TABLE miniinsurance.\"Insurers\" ADD COLUMN IF NOT EXISTS \"BankName\" text NULL",
            "ALTER TABLE miniinsurance.\"Insurers\" ADD COLUMN IF NOT EXISTS \"IsDefault\" boolean NOT NULL DEFAULT false",
            "ALTER TABLE miniinsurance.\"Insurers\" ADD COLUMN IF NOT EXISTS \"IsActive\" boolean NOT NULL DEFAULT true",
            "ALTER TABLE miniinsurance.\"Insurers\" ADD COLUMN IF NOT EXISTS \"UpdatedAt\" timestamp NULL",

            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"CustomerId\" integer NULL",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"VehicleId\" integer NULL",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"AgentId\" integer NULL",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"VehicleYear\" integer NOT NULL DEFAULT 2026",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"UnderwritingStatus\" integer NOT NULL DEFAULT 0",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"UnderwrittenBy\" text NULL",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"UnderwrittenAt\" timestamp NULL",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"UnderwritingNote\" text NULL",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"ParentPolicyId\" integer NULL",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"LienholderBank\" text NULL",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"IsCommercialUse\" boolean NOT NULL DEFAULT false",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"SeatCount\" integer NOT NULL DEFAULT 5",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"DeductibleAmount\" numeric(18,2) NOT NULL DEFAULT 500000",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"NcbLevel\" integer NOT NULL DEFAULT 0",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"NcbDiscountPct\" numeric(6,2) NOT NULL DEFAULT 0",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"IncludesFloodClause\" boolean NOT NULL DEFAULT false",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"IncludesTheftClause\" boolean NOT NULL DEFAULT false",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"IncludesGenuineGarage\" boolean NOT NULL DEFAULT false",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"NetPremiumBeforeVat\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"VatAmount\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"MotorFundAmount\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"ProductCategory\" text NOT NULL DEFAULT 'Motor'",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"CertificateQrToken\" text NULL",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"RenewalContactCount\" integer NOT NULL DEFAULT 0",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"LastRenewalContactAt\" timestamp NULL",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"LastRenewalContactNote\" text NULL",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"RenewalOutcome\" text NULL",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"CancelledAt\" timestamp NULL",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"CancelReason\" text NULL",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"RefundAmount\" numeric(18,2) NOT NULL DEFAULT 0",

            "ALTER TABLE miniinsurance.\"Receipts\" ADD COLUMN IF NOT EXISTS \"ReceiptType\" text NOT NULL DEFAULT 'Payment'",
            "ALTER TABLE miniinsurance.\"Receipts\" ADD COLUMN IF NOT EXISTS \"ReferenceNo\" text NULL",
            "ALTER TABLE miniinsurance.\"Receipts\" ADD COLUMN IF NOT EXISTS \"IsVoided\" boolean NOT NULL DEFAULT false",
            "ALTER TABLE miniinsurance.\"Receipts\" ADD COLUMN IF NOT EXISTS \"VoidedBy\" text NULL",
            "ALTER TABLE miniinsurance.\"Receipts\" ADD COLUMN IF NOT EXISTS \"VoidedAt\" timestamp NULL",
            "ALTER TABLE miniinsurance.\"Receipts\" ADD COLUMN IF NOT EXISTS \"VoidReason\" text NULL",
            "ALTER TABLE miniinsurance.\"Receipts\" ADD COLUMN IF NOT EXISTS \"EinvoiceNo\" text NULL",
            "ALTER TABLE miniinsurance.\"Receipts\" ADD COLUMN IF NOT EXISTS \"EinvoiceLookupCode\" text NULL",

            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"AssessedAmount\" numeric(18,2) NULL",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"AssessmentNote\" text NULL",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"AssessedBy\" text NULL",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"AssessedAt\" timestamp NULL",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"PaidAt\" timestamp NULL",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"PayoutRefNo\" text NULL",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"SurveyorName\" text NULL",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"SurveyAssignedAt\" timestamp NULL",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"SurveyCompletedAt\" timestamp NULL",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"SurveyNote\" text NULL",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"PhotosChecked\" boolean NOT NULL DEFAULT false",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"GarageName\" text NULL",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"DepreciationPct\" numeric(5,2) NOT NULL DEFAULT 0",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"DepreciationAmount\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"FaultRatioPct\" numeric(5,2) NOT NULL DEFAULT 100",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"DeductibleApplied\" numeric(18,2) NOT NULL DEFAULT 500000",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"PenaltyDeductionAmount\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"EstimatedTotalAmount\" numeric(18,2) NULL",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"NetApprovedAmount\" numeric(18,2) NULL",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"ApprovalLevel\" integer NOT NULL DEFAULT 1",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"ApprovedByL1\" text NULL",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"ApprovedAtL1\" timestamp NULL",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"ApprovedByL2\" text NULL",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"ApprovedAtL2\" timestamp NULL",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"PayeeType\" text NULL",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"PayeeName\" text NULL",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"LienholderReleased\" boolean NOT NULL DEFAULT false",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"LienholderReleaseRef\" text NULL",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"RepairInvoiceNo\" text NULL",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"SubrogationStatus\" text NULL",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"SubrogationExpected\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"SubrogationRecovered\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"SubrogationNote\" text NULL",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"RiskScore\" integer NOT NULL DEFAULT 0",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"SlaDueAt\" timestamp NULL",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"ClosedAt\" timestamp NULL"
        };

        var allTables = new[]
        {
            "Insurers", "Policies", "Receipts", "Claims", "ClaimEstimateItems", "CodeSequences",
            "Customers", "Vehicles", "ProductTariffs", "CoverageRiders", "BrokerAgents", "Garages",
            "BankLienholders", "CommissionSchemes", "PolicyEndorsements", "RenewalTasks",
            "CommissionLedgers", "InsurerBordereaux", "AuditLogs", "IntegrationOutboxes"
        };
        foreach (var t in allTables)
        {
            sql.Add($"ALTER TABLE miniinsurance.\"{t}\" ADD COLUMN IF NOT EXISTS \"OrgId\" uuid NOT NULL DEFAULT '{def}'");
            sql.Add($"SELECT setval(pg_get_serial_sequence('miniinsurance.\"{t}\"', 'Id'), COALESCE((SELECT MAX(\"Id\") FROM miniinsurance.\"{t}\"), 1), true)");
        }

        // Strict ADO.NET DbCommand execution (never ExecuteSqlRawAsync)
        await ExecuteDbCommandsAsync(db.Database.GetDbConnection(), sql, ignoreErrors: true);
    }
}
