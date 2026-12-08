using Microsoft.EntityFrameworkCore;
using MiniInsurance.Models;
using Serilog;

namespace MiniInsurance.Data;

public static class Seeder
{
    public static async Task SeedAsync(AppDbContext db)
    {
        await db.Database.EnsureCreatedAsync();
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
                await db.SaveChangesAsync();
            }
        }

        await SeedRichEnterpriseDataAsync(db);
    }

    public static async Task SeedRichEnterpriseDataAsync(AppDbContext db)
    {
        var orgId = TenantContext.DefaultOrgId;
        var now = DateTime.Now;
        var today = DateTime.Today;

        // 1. Backfill 5 Nhà bảo hiểm lớn (Bảo Việt, PVI, PTI, MIC, BIC) idempotent theo Code
        var seedInsurers = new[]
        {
            new Insurer { OrgId = orgId, Code = "BV", Name = "Bảo hiểm Bảo Việt", Hotline = "1900558899", TaxCode = "0100111761", ClaimsHotline = "1800558899", CommissionRatePct = 15.0m, IsDefault = true, IsActive = true, UpdatedAt = now },
            new Insurer { OrgId = orgId, Code = "PVI", Name = "Bảo hiểm PVI", Hotline = "1900545458", TaxCode = "0105392826", ClaimsHotline = "1900545458", CommissionRatePct = 16.5m, IsDefault = false, IsActive = true, UpdatedAt = now },
            new Insurer { OrgId = orgId, Code = "PTI", Name = "Bảo hiểm Bưu điện PTI", Hotline = "1900545475", TaxCode = "0100774680", ClaimsHotline = "1900545475", CommissionRatePct = 15.5m, IsDefault = false, IsActive = true, UpdatedAt = now },
            new Insurer { OrgId = orgId, Code = "MIC", Name = "Bảo hiểm Quân đội MIC", Hotline = "1900558891", TaxCode = "0102385623", ClaimsHotline = "1900558891", CommissionRatePct = 17.0m, IsDefault = false, IsActive = true, UpdatedAt = now },
            new Insurer { OrgId = orgId, Code = "BIC", Name = "Bảo hiểm BIDV BIC", Hotline = "19009456", TaxCode = "0101916518", ClaimsHotline = "19009456", CommissionRatePct = 14.5m, IsDefault = false, IsActive = true, UpdatedAt = now }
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
                if (!hasAnyDefault && ins.IsDefault) { cur.IsDefault = true; hasAnyDefault = true; }
            }
        }
        await db.SaveChangesAsync();

        var insurersByCode = await db.Insurers.IgnoreQueryFilters()
            .Where(i => i.OrgId == orgId)
            .ToDictionaryAsync(i => i.Code, StringComparer.OrdinalIgnoreCase);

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

        var existingPolicies = await db.Policies.IgnoreQueryFilters()
            .Where(p => p.OrgId == orgId)
            .ToListAsync();
        var existingPolicyMap = existingPolicies.ToDictionary(p => p.Code, StringComparer.OrdinalIgnoreCase);

        foreach (var ps in policySpecs)
        {
            var netBeforeVat = Math.Round(ps.Prem / 1.1m, 0);
            var vat = ps.Prem - netBeforeVat;
            var fund = ps.Type == InsuranceType.CompulsoryTPL ? Math.Round(netBeforeVat * 0.01m, 0) : 0m;

            if (!existingPolicyMap.TryGetValue(ps.Code, out var cur))
            {
                if (!insurersByCode.TryGetValue(ps.InsCode, out var ins)) continue;
                var paidOffsetDays = ps.EndOffsetDays > 300 ? -2 : -26;
                var policy = new Policy
                {
                    OrgId = orgId,
                    Code = ps.Code,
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
                        ? new List<Receipt> { new Receipt { OrgId = orgId, Amount = ps.Prem, Method = "Chuyển khoản", ReceiptType = "Payment", PaidAt = now.AddDays(paidOffsetDays) } }
                        : new List<Receipt>()
                };
                db.Policies.Add(policy);
            }
            else
            {
                // Idempotent enrichment on existing DB rows
                cur.ProductCategory = ps.Category;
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
            .Where(p => p.OrgId == orgId)
            .ToDictionaryAsync(p => p.Code, StringComparer.OrdinalIgnoreCase);

        // 3. Backfill 12 Hồ sơ bồi thường (minh họa đầy đủ 5 bước FNOL -> LossSurvey -> GarageEstimate -> Approved -> Paid + Rejected)
        var claimSpecs = new (string Code, string PolicyCode, int IncidentDaysAgo, string Desc, decimal ClaimAmt, decimal? AssessedAmt, ClaimStatus Status, string? By, string? Note, string? PayoutRef, string? Surveyor, string? Garage, bool PhotosChecked)[]
        {
            ("BT-2603-001", "HDBH-2603-0001", 6, "Va chạm nhẹ cản trước phải tại ngã tư", 8_500_000m, 8_000_000m, ClaimStatus.Approved, "GĐV Nguyễn Hải", "Đã duyệt bồi thường sửa chữa tại xưởng MiniService Cầu Giấy", null, "GĐV Nguyễn Hải", "MiniService Cầu Giấy", true),
            ("BT-2603-002", "HDBH-2603-0002", 1, "Trầy xước gương chiếu hậu và cửa phụ", 4_200_000m, null, ClaimStatus.FNOL_Filed, null, "Mới tiếp nhận FNOL qua hotline", null, null, null, false),
            ("BT-2603-003", "HDBH-2603-0004", 20, "Thay kính chắn gió nứt do đá văng trên cao tốc", 9_500_000m, 9_500_000m, ClaimStatus.Paid, "GĐV Nguyễn Hải", "Đủ hồ sơ và hóa đơn xưởng chính hãng", "UNC-PVI-260301", "GĐV Nguyễn Hải", "MiniService Long Biên", true),
            ("BT-2603-004", "HDBH-2603-0005", 10, "Móp cửa sau và vỡ đèn hậu trái khi lùi bãi xe", 18_400_000m, 17_500_000m, ClaimStatus.Paid, "GĐV Trần Tuấn", "Đã duyệt thay thế phụ tùng chính hãng tại xưởng MiniService", "UNC-BV-260312", "GĐV Trần Tuấn", "MiniService Giải Phóng", true),
            ("BT-2603-005", "HDBH-2603-0006", 4, "Sơn gò lại vè bánh sau bên lái do va quẹt", 5_600_000m, 5_100_000m, ClaimStatus.Approved, "GĐV Lê Minh", "Đã duyệt bồi thường xưởng MiniService (khấu trừ 500k)", null, "GĐV Lê Minh", "MiniService Mỹ Đình", true),
            ("BT-2603-006", "HDBH-2603-0007", 2, "Vỡ cản trước dưới & hỏng cảm biến radar ADAS", 24_500_000m, 22_300_000m, ClaimStatus.GarageEstimate, null, "Xưởng đã gửi bảng kê báo giá chi tiết chờ duyệt L1", null, "GĐV Trần Tuấn", "MiniService EV Hà Nội", true),
            ("BT-2603-007", "HDBH-2603-0009", 15, "Ẩm ướt 2 thùng bo mạch điện tử do rò nước container", 32_000_000m, 29_800_000m, ClaimStatus.Paid, "GĐV Bảo Việt Cargo", "Bồi thường tổn thất hàng hóa CIF 110% theo biên bản giám định SGS", "UNC-BV-CIF-09", "GĐV Bảo Việt Cargo", "Kho Cảng Hải Phòng", true),
            ("BT-2603-008", "HDBH-2603-0010", 5, "Móp vỏ 1 kiện pin Lithium do xếp dỡ tại cảng", 14_200_000m, 13_500_000m, ClaimStatus.Approved, "GĐV PVI Cargo", "Đã duyệt chi trả theo điều khoản bảo hiểm hàng hóa ICC A", null, "GĐV PVI Cargo", "Cảng Cát Lái", true),
            ("BT-2603-009", "HDBH-2603-0012", 3, "Vỡ đèn pha LED phải và xước tai xe trước", 15_800_000m, 15_000_000m, ClaimStatus.Approved, "GĐV Nguyễn Hải", "Đã duyệt bồi thường xưởng MiniService Quận 7 (Thụ hưởng BIDV)", null, "GĐV Nguyễn Hải", "MiniService Quận 7", true),
            ("BT-2603-010", "HDBH-2603-0013", 12, "Yêu cầu bồi thường tự ý thay lốp không rõ nguyên nhân", 6_200_000m, 0m, ClaimStatus.Rejected, "GĐV MIC", "Từ chối: hao mòn lốp thông thường không thuộc phạm vi bảo hiểm", null, "GĐV MIC", null, true),
            ("BT-2603-011", "HDBH-2603-0001", 18, "Gãy tay nắm cửa lái do kẹt cơ học", 3_100_000m, 0m, ClaimStatus.Rejected, "GĐV PVI", "Từ chối: hư hỏng kỹ thuật nội tại thuộc bảo hành hãng", null, "GĐV PVI", null, true),
            ("BT-2603-012", "HDBH-2603-0016", 1, "Hỗ trợ y tế hành khách va chạm nhẹ giao thông", 7_500_000m, null, ClaimStatus.LossSurvey, null, "Đang giám định hiện trường & thu thập hóa đơn bệnh viện", null, "GĐV Lê Minh", "Bệnh viện 108 / Gara đối tác", true)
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
                // Enrich missing metadata on existing rows without overwriting user edits
                if (string.IsNullOrWhiteSpace(cur.SurveyorName) && cs.Surveyor != null) cur.SurveyorName = cs.Surveyor;
                if (string.IsNullOrWhiteSpace(cur.GarageName) && cs.Garage != null) cur.GarageName = cs.Garage;
                if (!cur.PhotosChecked && cs.PhotosChecked) cur.PhotosChecked = true;
                if (!cur.NetApprovedAmount.HasValue && cur.AssessedAmount.HasValue) cur.NetApprovedAmount = cur.AssessedAmount;
            }
        }
        await db.SaveChangesAsync();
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
            "ALTER TABLE Orgs ADD COLUMN IsActive INTEGER NOT NULL DEFAULT 1",

            // Insurers new columns
            "ALTER TABLE Insurers ADD COLUMN TaxCode TEXT NULL",
            "ALTER TABLE Insurers ADD COLUMN ClaimsHotline TEXT NULL",
            "ALTER TABLE Insurers ADD COLUMN CommissionRatePct REAL NOT NULL DEFAULT 15.0",
            "ALTER TABLE Insurers ADD COLUMN IsDefault INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE Insurers ADD COLUMN IsActive INTEGER NOT NULL DEFAULT 1",
            "ALTER TABLE Insurers ADD COLUMN UpdatedAt TEXT NULL",

            // Policies existing + new columns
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
            "ALTER TABLE Policies ADD COLUMN RenewalContactCount INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE Policies ADD COLUMN LastRenewalContactAt TEXT NULL",
            "ALTER TABLE Policies ADD COLUMN LastRenewalContactNote TEXT NULL",
            "ALTER TABLE Policies ADD COLUMN RenewalOutcome TEXT NULL",
            "ALTER TABLE Policies ADD COLUMN CancelledAt TEXT NULL",
            "ALTER TABLE Policies ADD COLUMN CancelReason TEXT NULL",
            "ALTER TABLE Policies ADD COLUMN RefundAmount REAL NOT NULL DEFAULT 0",

            // Receipts new columns
            "ALTER TABLE Receipts ADD COLUMN ReceiptType TEXT NOT NULL DEFAULT 'Payment'",
            "ALTER TABLE Receipts ADD COLUMN ReferenceNo TEXT NULL",

            // Claims existing + new columns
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

            // New tables
            $"CREATE TABLE IF NOT EXISTS ClaimEstimateItems (Id INTEGER PRIMARY KEY AUTOINCREMENT, OrgId TEXT NOT NULL DEFAULT '{def}', ClaimId INTEGER NOT NULL REFERENCES Claims(Id) ON DELETE CASCADE, ItemType TEXT NOT NULL DEFAULT 'Phụ tùng', PartName TEXT NOT NULL DEFAULT '', Quantity INTEGER NOT NULL DEFAULT 1, ProposedAmount REAL NOT NULL DEFAULT 0, ApprovedAmount REAL NOT NULL DEFAULT 0, DepreciationPct REAL NOT NULL DEFAULT 0, Note TEXT NULL)",
            $"CREATE TABLE IF NOT EXISTS CodeSequences (Id INTEGER PRIMARY KEY AUTOINCREMENT, OrgId TEXT NOT NULL DEFAULT '{def}', Prefix TEXT NOT NULL DEFAULT '', PeriodKey TEXT NOT NULL DEFAULT '', NextVal INTEGER NOT NULL DEFAULT 1)",
            "CREATE UNIQUE INDEX IF NOT EXISTS IX_CodeSequences_OrgId_Prefix_PeriodKey ON CodeSequences (OrgId, Prefix, PeriodKey)",
            "CREATE UNIQUE INDEX IF NOT EXISTS IX_Claims_OrgId_Code ON Claims (OrgId, Code)"
        };
        foreach (var s in sqls)
        {
            try { await db.Database.ExecuteSqlRawAsync(s); }
            catch (Exception ex) { Log.Debug("SQLite schema check ({Sql}): {Msg}", s, ex.Message); }
        }
    }

    private static async Task MigratePostgresAsync(AppDbContext db)
    {
        if (!db.Database.IsNpgsql()) return;
        var def = TenantContext.DefaultOrgId;
        var tables = new[] { "Insurers", "Policies", "Receipts", "Claims", "ClaimEstimateItems", "CodeSequences" };
        var sql = new List<string>
        {
            "CREATE SCHEMA IF NOT EXISTS miniinsurance",
            "CREATE TABLE IF NOT EXISTS miniinsurance.\"Orgs\" (\"Id\" uuid PRIMARY KEY, \"Name\" text NOT NULL DEFAULT '', \"Code\" text NOT NULL DEFAULT '', \"TaxCode\" text NULL, \"Address\" text NULL, \"ApiKey\" text NOT NULL DEFAULT '', \"ClaimApprovalLimitL1\" numeric(18,2) NOT NULL DEFAULT 30000000, \"IsActive\" boolean NOT NULL DEFAULT true, \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            "ALTER TABLE miniinsurance.\"Orgs\" ADD COLUMN IF NOT EXISTS \"Code\" text NOT NULL DEFAULT ''",
            "ALTER TABLE miniinsurance.\"Orgs\" ADD COLUMN IF NOT EXISTS \"TaxCode\" text NULL",
            "ALTER TABLE miniinsurance.\"Orgs\" ADD COLUMN IF NOT EXISTS \"Address\" text NULL",
            "ALTER TABLE miniinsurance.\"Orgs\" ADD COLUMN IF NOT EXISTS \"ClaimApprovalLimitL1\" numeric(18,2) NOT NULL DEFAULT 30000000",
            "ALTER TABLE miniinsurance.\"Orgs\" ADD COLUMN IF NOT EXISTS \"IsActive\" boolean NOT NULL DEFAULT true",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_Orgs_ApiKey\" ON miniinsurance.\"Orgs\" (\"ApiKey\")",

            $"CREATE TABLE IF NOT EXISTS miniinsurance.\"Insurers\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"Code\" text NOT NULL DEFAULT '', \"Name\" text NOT NULL DEFAULT '', \"Hotline\" text NULL, \"TaxCode\" text NULL, \"ClaimsHotline\" text NULL, \"CommissionRatePct\" numeric(5,2) NOT NULL DEFAULT 15.0, \"IsDefault\" boolean NOT NULL DEFAULT false, \"IsActive\" boolean NOT NULL DEFAULT true, \"UpdatedAt\" timestamp NULL)",
            $"CREATE TABLE IF NOT EXISTS miniinsurance.\"Policies\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"Code\" text NOT NULL DEFAULT '', \"CustomerName\" text NOT NULL DEFAULT '', \"CustomerPhone\" text NULL, \"VehiclePlate\" text NOT NULL DEFAULT '', \"VehicleModel\" text NULL, \"VehicleYear\" integer NOT NULL DEFAULT 2026, \"InsurerId\" integer NOT NULL REFERENCES miniinsurance.\"Insurers\"(\"Id\") ON DELETE RESTRICT, \"Type\" integer NOT NULL DEFAULT 0, \"SumInsured\" numeric(18,2) NOT NULL DEFAULT 0, \"Premium\" numeric(18,2) NOT NULL DEFAULT 0, \"StartDate\" timestamp NOT NULL DEFAULT now(), \"EndDate\" timestamp NOT NULL DEFAULT now(), \"Status\" integer NOT NULL DEFAULT 0, \"UnderwritingStatus\" integer NOT NULL DEFAULT 0, \"UnderwrittenBy\" text NULL, \"UnderwrittenAt\" timestamp NULL, \"UnderwritingNote\" text NULL, \"Note\" text NULL, \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            $"CREATE TABLE IF NOT EXISTS miniinsurance.\"Receipts\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"PolicyId\" integer NOT NULL REFERENCES miniinsurance.\"Policies\"(\"Id\") ON DELETE CASCADE, \"Amount\" numeric(18,2) NOT NULL DEFAULT 0, \"Method\" text NOT NULL DEFAULT '', \"ReceiptType\" text NOT NULL DEFAULT 'Payment', \"ReferenceNo\" text NULL, \"PaidAt\" timestamp NOT NULL DEFAULT now())",
            $"CREATE TABLE IF NOT EXISTS miniinsurance.\"Claims\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"Code\" text NOT NULL DEFAULT '', \"PolicyId\" integer NOT NULL REFERENCES miniinsurance.\"Policies\"(\"Id\") ON DELETE CASCADE, \"IncidentDate\" timestamp NOT NULL DEFAULT now(), \"Description\" text NOT NULL DEFAULT '', \"ClaimAmount\" numeric(18,2) NOT NULL DEFAULT 0, \"AssessedAmount\" numeric(18,2) NULL, \"AssessmentNote\" text NULL, \"AssessedBy\" text NULL, \"AssessedAt\" timestamp NULL, \"PaidAt\" timestamp NULL, \"PayoutRefNo\" text NULL, \"Status\" integer NOT NULL DEFAULT 0, \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            $"CREATE TABLE IF NOT EXISTS miniinsurance.\"ClaimEstimateItems\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"ClaimId\" integer NOT NULL REFERENCES miniinsurance.\"Claims\"(\"Id\") ON DELETE CASCADE, \"ItemType\" text NOT NULL DEFAULT 'Phụ tùng', \"PartName\" text NOT NULL DEFAULT '', \"Quantity\" integer NOT NULL DEFAULT 1, \"ProposedAmount\" numeric(18,2) NOT NULL DEFAULT 0, \"ApprovedAmount\" numeric(18,2) NOT NULL DEFAULT 0, \"DepreciationPct\" numeric(5,2) NOT NULL DEFAULT 0, \"Note\" text NULL)",
            $"CREATE TABLE IF NOT EXISTS miniinsurance.\"CodeSequences\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"Prefix\" text NOT NULL DEFAULT '', \"PeriodKey\" text NOT NULL DEFAULT '', \"NextVal\" integer NOT NULL DEFAULT 1)",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_CodeSequences_OrgId_Prefix_PeriodKey\" ON miniinsurance.\"CodeSequences\" (\"OrgId\", \"Prefix\", \"PeriodKey\")",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_Claims_OrgId_Code\" ON miniinsurance.\"Claims\" (\"OrgId\", \"Code\")",

            // Insurers columns
            "ALTER TABLE miniinsurance.\"Insurers\" ADD COLUMN IF NOT EXISTS \"TaxCode\" text NULL",
            "ALTER TABLE miniinsurance.\"Insurers\" ADD COLUMN IF NOT EXISTS \"ClaimsHotline\" text NULL",
            "ALTER TABLE miniinsurance.\"Insurers\" ADD COLUMN IF NOT EXISTS \"CommissionRatePct\" numeric(5,2) NOT NULL DEFAULT 15.0",
            "ALTER TABLE miniinsurance.\"Insurers\" ADD COLUMN IF NOT EXISTS \"IsDefault\" boolean NOT NULL DEFAULT false",
            "ALTER TABLE miniinsurance.\"Insurers\" ADD COLUMN IF NOT EXISTS \"IsActive\" boolean NOT NULL DEFAULT true",
            "ALTER TABLE miniinsurance.\"Insurers\" ADD COLUMN IF NOT EXISTS \"UpdatedAt\" timestamp NULL",

            // Policies columns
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
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"RenewalContactCount\" integer NOT NULL DEFAULT 0",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"LastRenewalContactAt\" timestamp NULL",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"LastRenewalContactNote\" text NULL",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"RenewalOutcome\" text NULL",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"CancelledAt\" timestamp NULL",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"CancelReason\" text NULL",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"RefundAmount\" numeric(18,2) NOT NULL DEFAULT 0",

            // Receipts columns
            "ALTER TABLE miniinsurance.\"Receipts\" ADD COLUMN IF NOT EXISTS \"ReceiptType\" text NOT NULL DEFAULT 'Payment'",
            "ALTER TABLE miniinsurance.\"Receipts\" ADD COLUMN IF NOT EXISTS \"ReferenceNo\" text NULL",

            // Claims columns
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
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"LienholderReleaseRef\" text NULL"
        };
        foreach (var t in tables)
        {
            sql.Add($"ALTER TABLE miniinsurance.\"{t}\" ADD COLUMN IF NOT EXISTS \"OrgId\" uuid NOT NULL DEFAULT '{def}'");
            sql.Add($"SELECT setval(pg_get_serial_sequence('miniinsurance.\"{t}\"', 'Id'), COALESCE((SELECT MAX(\"Id\") FROM miniinsurance.\"{t}\"), 1), true)");
        }
        try
        {
            await db.Database.ExecuteSqlRawAsync(string.Join(";\n", sql));
        }
        catch
        {
            foreach (var s in sql)
            {
                try { await db.Database.ExecuteSqlRawAsync(s); }
                catch (Exception ex) { Log.Warning("Postgres migration ({Sql}): {Msg}", s, ex.Message); }
            }
        }
    }
}
