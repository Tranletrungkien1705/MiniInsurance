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
        if (!await db.Insurers.AnyAsync())
        {
            db.Insurers.AddRange(
                new Insurer { Code = "PVI", Name = "Bảo hiểm PVI", Hotline = "1900545458" },
                new Insurer { Code = "BV", Name = "Bảo Việt", Hotline = "1900558899" },
                new Insurer { Code = "PTI", Name = "Bảo hiểm Bưu điện PTI", Hotline = "1900545475" });
            await db.SaveChangesAsync();
        }
        if (!await db.Policies.AnyAsync())
        {
            var ins = await db.Insurers.ToListAsync();
            int IId(string c) => ins.First(i => i.Code == c).Id;
            int n = 0;
            Policy P(string cust, string phone, string plate, string model, int year, string insCode, InsuranceType type, decimal sum, decimal prem, PolicyStatus st, UnderwritingStatus uw, int endOffsetDays)
            {
                n++;
                return new Policy
                {
                    Code = $"HDBH{DateTime.Now:yyMM}-{n:D4}", CustomerName = cust, CustomerPhone = phone, VehiclePlate = plate,
                    VehicleModel = model, VehicleYear = year, InsurerId = IId(insCode), Type = type, SumInsured = sum, Premium = prem, Status = st,
                    UnderwritingStatus = uw,
                    UnderwrittenBy = uw == UnderwritingStatus.Approved ? "Giám định viên Trần Minh" : null,
                    UnderwrittenAt = uw == UnderwritingStatus.Approved ? DateTime.Now.AddDays(-25) : null,
                    StartDate = DateTime.Today.AddDays(endOffsetDays - 365), EndDate = DateTime.Today.AddDays(endOffsetDays),
                    Receipts = st == PolicyStatus.Active ? new List<Receipt> { new() { Amount = prem, Method = "Chuyển khoản", PaidAt = DateTime.Now.AddDays(-30) } } : new()
                };
            }
            var p1 = P("Nguyễn Văn An", "0901111111", "30A-123.45", "Hyundai Accent", 2025, "PVI", InsuranceType.PhysicalDamage, 567_000_000, 7_938_000, PolicyStatus.Active, UnderwritingStatus.Approved, 300);
            var p2 = P("Trần Thị Bình", "0902222222", "51G-678.90", "Hyundai Tucson", 2024, "BV", InsuranceType.CompulsoryTPL, 150_000_000, 480_700, PolicyStatus.Active, UnderwritingStatus.Approved, 20);
            var p3 = P("Lê Hoàng Cường", "0903333333", "29H-111.22", "Hyundai Santa Fe", 2026, "PTI", InsuranceType.PhysicalDamage, 1_365_000_000, 18_427_500, PolicyStatus.Quoted, UnderwritingStatus.Pending, 365);
            var p4 = P("Phạm Thu Trang", "0904445566", "30K-886.12", "Hyundai Creta", 2025, "PVI", InsuranceType.PassengerAccident, 200_000_000, 1_200_000, PolicyStatus.Active, UnderwritingStatus.Approved, 210);
            db.Policies.AddRange(p1, p2, p3, p4);
            await db.SaveChangesAsync();

            db.Claims.AddRange(
                new Claim { PolicyId = p1.Id, Code = $"BT{DateTime.Now:yyMM}-001", IncidentDate = DateTime.Today.AddDays(-5), Description = "Va chạm nhẹ cản trước phải tại ngã tư", ClaimAmount = 8_500_000m, AssessedAmount = 8_000_000m, AssessmentNote = "Duyệt thay sơn cản trước tại xưởng ủy quyền", AssessedBy = "GĐV Nguyễn Hải", AssessedAt = DateTime.Now.AddDays(-3), Status = ClaimStatus.Approved },
                new Claim { PolicyId = p2.Id, Code = $"BT{DateTime.Now:yyMM}-002", IncidentDate = DateTime.Today.AddDays(-1), Description = "Trầy xước gương chiếu hậu và cửa phụ", ClaimAmount = 4_200_000m, Status = ClaimStatus.Filed },
                new Claim { PolicyId = p4.Id, Code = $"BT{DateTime.Now:yyMM}-003", IncidentDate = DateTime.Today.AddDays(-20), Description = "Thay kính chắn gió nứt do đá văng", ClaimAmount = 9_500_000m, AssessedAmount = 9_500_000m, AssessmentNote = "Đủ hồ sơ CSGT và ảnh hiện trường", AssessedBy = "GĐV Nguyễn Hải", AssessedAt = DateTime.Now.AddDays(-16), PaidAt = DateTime.Now.AddDays(-14), PayoutRefNo = "UNC-PVI-260301", Status = ClaimStatus.Paid }
            );
            await db.SaveChangesAsync();
        }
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
            "CREATE TABLE IF NOT EXISTS miniinsurance.\"Orgs\" (\"Id\" uuid PRIMARY KEY, \"Name\" text NOT NULL DEFAULT '', \"ApiKey\" text NOT NULL DEFAULT '', \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_Orgs_ApiKey\" ON miniinsurance.\"Orgs\" (\"ApiKey\")",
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
        foreach (var t in tables) sql.Add($"ALTER TABLE miniinsurance.\"{t}\" ADD COLUMN IF NOT EXISTS \"OrgId\" uuid NOT NULL DEFAULT '{def}'");
        foreach (var s in sql)
        {
            try { await db.Database.ExecuteSqlRawAsync(s); }
            catch (Exception ex) { Log.Warning("Postgres migration ({Sql}): {Msg}", s, ex.Message); }
        }
    }
}
