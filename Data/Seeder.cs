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
            db.Orgs.Add(new Org { Id = TenantContext.DefaultOrgId, Name = "Đại lý Bảo hiểm Trung tâm", ApiKey = TenantContext.DefaultApiKey });
            await db.SaveChangesAsync();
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
            new Insurer { OrgId = orgId, Code = "BV", Name = "Bảo hiểm Bảo Việt", Hotline = "1900558899" },
            new Insurer { OrgId = orgId, Code = "PVI", Name = "Bảo hiểm PVI", Hotline = "1900545458" },
            new Insurer { OrgId = orgId, Code = "PTI", Name = "Bảo hiểm Bưu điện PTI", Hotline = "1900545475" },
            new Insurer { OrgId = orgId, Code = "MIC", Name = "Bảo hiểm Quân đội MIC", Hotline = "1900558891" },
            new Insurer { OrgId = orgId, Code = "BIC", Name = "Bảo hiểm BIDV BIC", Hotline = "19009456" }
        };
        var existingInsurerCodes = (await db.Insurers.IgnoreQueryFilters()
            .Where(x => x.OrgId == orgId).Select(x => x.Code).ToListAsync())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var ins in seedInsurers)
        {
            if (existingInsurerCodes.Add(ins.Code))
                db.Insurers.Add(ins);
        }
        await db.SaveChangesAsync();

        var insurersByCode = await db.Insurers.IgnoreQueryFilters()
            .Where(i => i.OrgId == orgId)
            .ToDictionaryAsync(i => i.Code, StringComparer.OrdinalIgnoreCase);

        // 2. Backfill 16 Hợp đồng bảo hiểm (Vật chất thân vỏ, TNDS bắt buộc, Tai nạn người ngồi & BH Hàng hóa XNK CIF 110%)
        var policySpecs = new (string Code, string Cust, string Phone, string Plate, string Model, int Year, string InsCode, InsuranceType Type, decimal Sum, decimal Prem, PolicyStatus Status, UnderwritingStatus Uw, int EndOffsetDays, string? Note)[]
        {
            ("HDBH-2603-0001", "Nguyễn Văn An", "0901111111", "30A-123.45", "Hyundai Accent 1.5 AT", 2025, "PVI", InsuranceType.PhysicalDamage, 569_000_000m, 7_681_500m, PolicyStatus.Active, UnderwritingStatus.Approved, 300, "Vật chất thân vỏ + miễn khấu trừ 500k"),
            ("HDBH-2603-0002", "Trần Thị Bình", "0902222222", "51G-678.90", "Hyundai Tucson 2.0", 2024, "BV", InsuranceType.CompulsoryTPL, 150_000_000m, 480_700m, PolicyStatus.Active, UnderwritingStatus.Approved, 20, "TNDS bắt buộc sắp đến hạn tái tục"),
            ("HDBH-2603-0003", "Lê Hoàng Cường", "0903333333", "29H-111.22", "Hyundai Santa Fe 2.5", 2026, "PTI", InsuranceType.PhysicalDamage, 1_365_000_000m, 18_427_500m, PolicyStatus.Quoted, UnderwritingStatus.Pending, 365, "Chờ duyệt thẩm định ảnh xe mới"),
            ("HDBH-2603-0004", "Phạm Thu Trang", "0904445566", "30K-886.12", "Hyundai Creta 1.5", 2025, "PVI", InsuranceType.PassengerAccident, 200_000_000m, 1_200_000m, PolicyStatus.Active, UnderwritingStatus.Approved, 210, "Tai nạn người ngồi 5 chỗ mức 40tr/người"),
            ("HDBH-2603-0005", "Công ty CP Vận tải An Phát", "0988123456", "29A-999.66", "Hyundai Palisade 2.2D", 2026, "BV", InsuranceType.PhysicalDamage, 1_469_000_000m, 19_831_500m, PolicyStatus.Active, UnderwritingStatus.Approved, 280, "Gói VIP sửa chữa tại xưởng chính hãng MiniService"),
            ("HDBH-2603-0006", "Nguyễn Hoàng Nam", "0903112233", "30K-688.88", "Hyundai Custin 1.5T", 2026, "MIC", InsuranceType.PhysicalDamage, 850_000_000m, 11_475_000m, PolicyStatus.Active, UnderwritingStatus.Approved, 240, "Bao gồm điều khoản thủy kích & mất cắp bộ phận"),
            ("HDBH-2603-0007", "Công ty TNHH Công nghệ Xanh", "0913889977", "30L-518.90", "Hyundai IONIQ 5 Prestige", 2026, "BIC", InsuranceType.PhysicalDamage, 1_450_000_000m, 19_575_000m, PolicyStatus.Active, UnderwritingStatus.Approved, 320, "Bảo hiểm vật chất xe điện bao gồm cụm pin cao áp"),
            ("HDBH-2603-0008", "Vũ Mạnh Cường", "0904882211", "30K-519.72", "Hyundai Santa Fe Hybrid", 2025, "PTI", InsuranceType.CompulsoryTPL, 150_000_000m, 530_700m, PolicyStatus.Active, UnderwritingStatus.Approved, 14, "TNDS xe 7 chỗ không kinh doanh - sắp hết hạn"),
            ("HDBH-2603-0009", "Công ty XNK Linh kiện Đông Á", "0243778811", "BL-HPH-260301", "Lô phụ tùng CKD & Bo mạch USB-C", 2026, "BV", InsuranceType.PhysicalDamage, 2_860_000_000m, 14_300_000m, PolicyStatus.Active, UnderwritingStatus.Approved, 180, "Bảo hiểm hàng hóa xuất nhập khẩu CIF 110% (ICC A) tuyến Busan - Hải Phòng"),
            ("HDBH-2603-0010", "Công ty Logistics Biển Đông", "0283990022", "CONT-MSCU8821", "Lô Pin Lithium & Củ sạc GaN XNK", 2026, "PVI", InsuranceType.PhysicalDamage, 4_180_000_000m, 20_900_000m, PolicyStatus.Active, UnderwritingStatus.Approved, 90, "Bảo hiểm hàng hóa xuất nhập khẩu CIF 110% (All Risks) cảng Cát Lái"),
            ("HDBH-2603-0011", "Công ty CP Thương mại Nam Việt", "0243885500", "AWB-VN-260309", "Cụm cảm biến & Bộ lọc HEPA nhập khẩu", 2026, "MIC", InsuranceType.PhysicalDamage, 1_650_000_000m, 8_250_000m, PolicyStatus.Quoted, UnderwritingStatus.Pending, 120, "Bảo hiểm hàng hóa xuất nhập khẩu CIF 110% đường hàng không Nội Bài"),
            ("HDBH-2603-0012", "Trần Thị Minh Châu", "0903889911", "51K-772.19", "Hyundai Tucson 1.6 Turbo", 2026, "BIC", InsuranceType.PhysicalDamage, 1_019_000_000m, 13_756_500m, PolicyStatus.Active, UnderwritingStatus.Approved, 350, "Bảo hiểm vật chất thân vỏ liên kết ngân hàng BIDV"),
            ("HDBH-2603-0013", "Phạm Quốc Bảo", "0936778899", "30L-115.42", "Hyundai Accent 1.5 Cao cấp", 2025, "MIC", InsuranceType.CompulsoryTPL, 150_000_000m, 480_700m, PolicyStatus.Active, UnderwritingStatus.Approved, 25, "TNDS bắt buộc kèm người ngồi trên xe"),
            ("HDBH-2603-0014", "Đặng Tiến Dũng", "0988445511", "29D-332.09", "Hyundai Stargazer X", 2023, "PTI", InsuranceType.PhysicalDamage, 520_000_000m, 7_800_000m, PolicyStatus.Expired, UnderwritingStatus.Approved, -10, "Hợp đồng đã hết hạn, chờ liên hệ tái tục"),
            ("HDBH-2603-0015", "Lê Văn Sơn", "0978445511", "30F-441.80", "Hyundai Elantra 2.0", 2022, "BIC", InsuranceType.PhysicalDamage, 610_000_000m, 9_150_000m, PolicyStatus.Cancelled, UnderwritingStatus.Rejected, 300, "Từ chối thẩm định do xe có vết va chạm chưa sửa chữa"),
            ("HDBH-2603-0016", "Hoàng Đức Thịnh", "0902778899", "30K-661.09", "Hyundai Santa Fe Exclusive", 2026, "BV", InsuranceType.PassengerAccident, 350_000_000m, 2_100_000m, PolicyStatus.Active, UnderwritingStatus.Approved, 330, "Tai nạn người ngồi 7 chỗ mức 50tr/người")
        };
        var existingPolicyCodes = (await db.Policies.IgnoreQueryFilters()
            .Where(p => p.OrgId == orgId).Select(p => p.Code).ToListAsync())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var ps in policySpecs)
        {
            if (!existingPolicyCodes.Add(ps.Code)) continue;
            if (!insurersByCode.TryGetValue(ps.InsCode, out var ins)) continue;

            var policy = new Policy
            {
                OrgId = orgId, Code = ps.Code, CustomerName = ps.Cust, CustomerPhone = ps.Phone,
                VehiclePlate = ps.Plate, VehicleModel = ps.Model, VehicleYear = ps.Year,
                InsurerId = ins.Id, Type = ps.Type, SumInsured = ps.Sum, Premium = ps.Prem,
                Status = ps.Status, UnderwritingStatus = ps.Uw,
                UnderwrittenBy = ps.Uw != UnderwritingStatus.Pending ? "Giám định viên Trần Minh" : null,
                UnderwrittenAt = ps.Uw != UnderwritingStatus.Pending ? now.AddDays(-25) : null,
                UnderwritingNote = ps.Uw == UnderwritingStatus.Rejected ? "Hồ sơ ảnh giám định không đạt điều kiện cấp đơn" : null,
                StartDate = today.AddDays(ps.EndOffsetDays - 365), EndDate = today.AddDays(ps.EndOffsetDays),
                Note = ps.Note, CreatedAt = now.AddDays(-28),
                Receipts = ps.Status is PolicyStatus.Active or PolicyStatus.Expired
                    ? new List<Receipt> { new Receipt { OrgId = orgId, Amount = ps.Prem, Method = "Chuyển khoản", PaidAt = now.AddDays(-26) } }
                    : new List<Receipt>()
            };
            db.Policies.Add(policy);
        }
        await db.SaveChangesAsync();

        var policiesByCode = await db.Policies.IgnoreQueryFilters()
            .Where(p => p.OrgId == orgId)
            .ToDictionaryAsync(p => p.Code, StringComparer.OrdinalIgnoreCase);

        // 3. Backfill 12 Hồ sơ bồi thường (Đang giám định, Đã duyệt xưởng MiniService, Đã chi trả, Từ chối) idempotent theo Code
        var claimSpecs = new (string Code, string PolicyCode, int IncidentDaysAgo, string Desc, decimal ClaimAmt, decimal? AssessedAmt, ClaimStatus Status, string? By, string? Note, string? PayoutRef)[]
        {
            ("BT-2603-001", "HDBH-2603-0001", 6, "Va chạm nhẹ cản trước phải tại ngã tư", 8_500_000m, 8_000_000m, ClaimStatus.Approved, "GĐV Nguyễn Hải", "Đã duyệt bồi thường sửa chữa tại xưởng MiniService Cầu Giấy", null),
            ("BT-2603-002", "HDBH-2603-0002", 1, "Trầy xước gương chiếu hậu và cửa phụ", 4_200_000m, null, ClaimStatus.Filed, null, "Đang giám định ảnh hiện trường và báo giá xưởng", null),
            ("BT-2603-003", "HDBH-2603-0004", 20, "Thay kính chắn gió nứt do đá văng trên cao tốc", 9_500_000m, 9_500_000m, ClaimStatus.Paid, "GĐV Nguyễn Hải", "Đủ hồ sơ và hóa đơn xưởng chính hãng", "UNC-PVI-260301"),
            ("BT-2603-004", "HDBH-2603-0005", 10, "Móp cửa sau và vỡ đèn hậu trái khi lùi bãi xe", 18_400_000m, 17_500_000m, ClaimStatus.Paid, "GĐV Trần Tuấn", "Đã duyệt thay thế phụ tùng chính hãng tại xưởng MiniService", "UNC-BV-260312"),
            ("BT-2603-005", "HDBH-2603-0006", 4, "Sơn gò lại vè bánh sau bên lái do va quẹt", 5_600_000m, 5_200_000m, ClaimStatus.Approved, "GĐV Lê Minh", "Đã duyệt bồi thường xưởng MiniService (khấu trừ 500k)", null),
            ("BT-2603-006", "HDBH-2603-0007", 2, "Vỡ cản trước dưới & hỏng cảm biến radar ADAS", 24_500_000m, null, ClaimStatus.Filed, null, "Đang giám định hiện trường cùng kỹ thuật viên EV", null),
            ("BT-2603-007", "HDBH-2603-0009", 15, "Ẩm ướt 2 thùng bo mạch điện tử do rò nước container", 32_000_000m, 29_800_000m, ClaimStatus.Paid, "GĐV Bảo Việt Cargo", "Bồi thường tổn thất hàng hóa CIF 110% theo biên bản giám định SGS", "UNC-BV-CIF-09"),
            ("BT-2603-008", "HDBH-2603-0010", 5, "Móp vỏ 1 kiện pin Lithium do xếp dỡ tại cảng", 14_200_000m, 13_500_000m, ClaimStatus.Approved, "GĐV PVI Cargo", "Đã duyệt chi trả theo điều khoản bảo hiểm hàng hóa ICC A", null),
            ("BT-2603-009", "HDBH-2603-0012", 3, "Vỡ đèn pha LED phải và xước tai xe trước", 15_800_000m, 15_000_000m, ClaimStatus.Approved, "GĐV Nguyễn Hải", "Đã duyệt bồi thường xưởng MiniService Quận 7", null),
            ("BT-2603-010", "HDBH-2603-0013", 12, "Yêu cầu bồi thường tự ý thay lốp không rõ nguyên nhân", 6_200_000m, 0m, ClaimStatus.Rejected, "GĐV MIC", "Từ chối: hao mòn lốp thông thường không thuộc phạm vi bảo hiểm", null),
            ("BT-2603-011", "HDBH-2603-0001", 18, "Gãy tay nắm cửa lái do kẹt cơ học", 3_100_000m, 0m, ClaimStatus.Rejected, "GĐV PVI", "Từ chối: hư hỏng kỹ thuật nội tại thuộc bảo hành hãng", null),
            ("BT-2603-012", "HDBH-2603-0016", 1, "Hỗ trợ y tế hành khách va chạm nhẹ giao thông", 7_500_000m, null, ClaimStatus.Filed, null, "Đang giám định hồ sơ bệnh án & biên bản hiện trường", null)
        };
        var existingClaimCodes = (await db.Claims.IgnoreQueryFilters()
            .Where(c => c.OrgId == orgId).Select(c => c.Code).ToListAsync())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var cs in claimSpecs)
        {
            if (!existingClaimCodes.Add(cs.Code)) continue;
            if (!policiesByCode.TryGetValue(cs.PolicyCode, out var pol)) continue;

            db.Claims.Add(new Claim
            {
                OrgId = orgId, PolicyId = pol.Id, Code = cs.Code,
                IncidentDate = today.AddDays(-cs.IncidentDaysAgo),
                Description = cs.Desc, ClaimAmount = cs.ClaimAmt, AssessedAmount = cs.AssessedAmt,
                AssessmentNote = cs.Note, AssessedBy = cs.By,
                AssessedAt = cs.Status != ClaimStatus.Filed ? now.AddDays(-Math.Max(0, cs.IncidentDaysAgo - 2)) : null,
                PaidAt = cs.Status == ClaimStatus.Paid ? now.AddDays(-Math.Max(0, cs.IncidentDaysAgo - 4)) : null,
                PayoutRefNo = cs.PayoutRef, Status = cs.Status,
                CreatedAt = now.AddDays(-cs.IncidentDaysAgo)
            });
        }
        await db.SaveChangesAsync();
    }

    private static async Task MigrateSqliteAutoAsync(AppDbContext db)
    {
        if (!db.Database.IsSqlite()) return;
        var sqls = new[]
        {
            "ALTER TABLE Policies ADD COLUMN VehicleYear INTEGER NOT NULL DEFAULT 2026",
            "ALTER TABLE Policies ADD COLUMN UnderwritingStatus INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE Policies ADD COLUMN UnderwrittenBy TEXT NULL",
            "ALTER TABLE Policies ADD COLUMN UnderwrittenAt TEXT NULL",
            "ALTER TABLE Policies ADD COLUMN UnderwritingNote TEXT NULL",
            "ALTER TABLE Claims ADD COLUMN AssessedAmount REAL NULL",
            "ALTER TABLE Claims ADD COLUMN AssessmentNote TEXT NULL",
            "ALTER TABLE Claims ADD COLUMN AssessedBy TEXT NULL",
            "ALTER TABLE Claims ADD COLUMN AssessedAt TEXT NULL",
            "ALTER TABLE Claims ADD COLUMN PaidAt TEXT NULL",
            "ALTER TABLE Claims ADD COLUMN PayoutRefNo TEXT NULL"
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
        var tables = new[] { "Insurers", "Policies", "Receipts", "Claims" };
        var sql = new List<string>
        {
            "CREATE SCHEMA IF NOT EXISTS miniinsurance",
            "CREATE TABLE IF NOT EXISTS miniinsurance.\"Orgs\" (\"Id\" uuid PRIMARY KEY, \"Name\" text NOT NULL DEFAULT '', \"ApiKey\" text NOT NULL DEFAULT '', \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_Orgs_ApiKey\" ON miniinsurance.\"Orgs\" (\"ApiKey\")",
            $"CREATE TABLE IF NOT EXISTS miniinsurance.\"Insurers\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"Code\" text NOT NULL DEFAULT '', \"Name\" text NOT NULL DEFAULT '', \"Hotline\" text NULL)",
            $"CREATE TABLE IF NOT EXISTS miniinsurance.\"Policies\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"Code\" text NOT NULL DEFAULT '', \"CustomerName\" text NOT NULL DEFAULT '', \"CustomerPhone\" text NULL, \"VehiclePlate\" text NOT NULL DEFAULT '', \"VehicleModel\" text NULL, \"VehicleYear\" integer NOT NULL DEFAULT 2026, \"InsurerId\" integer NOT NULL REFERENCES miniinsurance.\"Insurers\"(\"Id\") ON DELETE RESTRICT, \"Type\" integer NOT NULL DEFAULT 0, \"SumInsured\" numeric(18,2) NOT NULL DEFAULT 0, \"Premium\" numeric(18,2) NOT NULL DEFAULT 0, \"StartDate\" timestamp NOT NULL DEFAULT now(), \"EndDate\" timestamp NOT NULL DEFAULT now(), \"Status\" integer NOT NULL DEFAULT 0, \"UnderwritingStatus\" integer NOT NULL DEFAULT 0, \"UnderwrittenBy\" text NULL, \"UnderwrittenAt\" timestamp NULL, \"UnderwritingNote\" text NULL, \"Note\" text NULL, \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            $"CREATE TABLE IF NOT EXISTS miniinsurance.\"Receipts\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"PolicyId\" integer NOT NULL REFERENCES miniinsurance.\"Policies\"(\"Id\") ON DELETE CASCADE, \"Amount\" numeric(18,2) NOT NULL DEFAULT 0, \"Method\" text NOT NULL DEFAULT '', \"PaidAt\" timestamp NOT NULL DEFAULT now())",
            $"CREATE TABLE IF NOT EXISTS miniinsurance.\"Claims\" (\"Id\" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"Code\" text NOT NULL DEFAULT '', \"PolicyId\" integer NOT NULL REFERENCES miniinsurance.\"Policies\"(\"Id\") ON DELETE CASCADE, \"IncidentDate\" timestamp NOT NULL DEFAULT now(), \"Description\" text NOT NULL DEFAULT '', \"ClaimAmount\" numeric(18,2) NOT NULL DEFAULT 0, \"AssessedAmount\" numeric NULL, \"AssessmentNote\" text NULL, \"AssessedBy\" text NULL, \"AssessedAt\" timestamp NULL, \"PaidAt\" timestamp NULL, \"PayoutRefNo\" text NULL, \"Status\" integer NOT NULL DEFAULT 0, \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"VehicleYear\" integer NOT NULL DEFAULT 2026",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"UnderwritingStatus\" integer NOT NULL DEFAULT 0",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"UnderwrittenBy\" text NULL",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"UnderwrittenAt\" timestamp NULL",
            "ALTER TABLE miniinsurance.\"Policies\" ADD COLUMN IF NOT EXISTS \"UnderwritingNote\" text NULL",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"AssessedAmount\" numeric NULL",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"AssessmentNote\" text NULL",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"AssessedBy\" text NULL",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"AssessedAt\" timestamp NULL",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"PaidAt\" timestamp NULL",
            "ALTER TABLE miniinsurance.\"Claims\" ADD COLUMN IF NOT EXISTS \"PayoutRefNo\" text NULL"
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
