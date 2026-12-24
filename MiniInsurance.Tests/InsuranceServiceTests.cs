using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniInsurance.Data;
using MiniInsurance.Models;
using MiniInsurance.Services;
using Xunit;

namespace MiniInsurance.Tests;

/// <summary>Test bảo hiểm xe: Anti-bypass UW, NĐ 67/2023, tái tục NCB, bồi thường 5 bước, hủy hoàn phí ngắn hạn, CRUD.</summary>
public class InsuranceServiceTests
{
    private static (AppDbContext db, IInsuranceService svc, SqliteConnection conn) NewSvc()
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        var db = new AppDbContext(opt, new TenantContext { OrgId = TenantContext.DefaultOrgId });
        db.Database.EnsureCreated();
        return (db, new InsuranceService(db), conn);
    }

    private static async Task<int> NewPolicy(
        IInsuranceService svc,
        decimal premium = 5_000_000,
        int days = 365,
        bool approveUw = true,
        string? lienholderBank = null,
        decimal sumInsured = 500_000_000m)
    {
        var existing = await svc.InsurersAsync();
        var iid = existing.Count > 0 ? existing[0].Id : await svc.CreateInsurerAsync(new Insurer { Code = "PVI", Name = "PVI" });
        var pid = await svc.CreatePolicyAsync(new Policy
        {
            CustomerName = "KH A",
            VehiclePlate = "30A-12345",
            InsurerId = iid,
            Type = InsuranceType.PhysicalDamage,
            SumInsured = sumInsured,
            Premium = premium,
            StartDate = DateTime.Today.AddDays(-10),
            EndDate = DateTime.Today.AddDays(days),
            LienholderBank = lienholderBank
        });
        if (approveUw)
            await svc.UnderwriteAsync(pid, true, "UW Test", "Đạt thẩm định");
        return pid;
    }

    [Fact]
    public async Task Seed_ReplacesDeadMiniServiceAddress_ButKeepsEditedOnes()
    {
        var (db, _, conn) = NewSvc();
        using (conn)
        {
            await Seeder.SeedAsync(db);
            var linked = await db.Garages.Where(g => g.MiniServiceEndpoint != null).OrderBy(g => g.Id).ToListAsync();
            linked[0].MiniServiceEndpoint = "https://miniservice.onrender.com";
            linked[1].MiniServiceEndpoint = "https://xuong-rieng.example.com";
            await db.SaveChangesAsync();
            await Seeder.SeedAsync(db);
            db.ChangeTracker.Clear();
            Assert.Equal("https://miniservice-ev12.onrender.com", (await db.Garages.FindAsync(linked[0].Id))!.MiniServiceEndpoint);
            Assert.Equal("https://xuong-rieng.example.com", (await db.Garages.FindAsync(linked[1].Id))!.MiniServiceEndpoint);
        }
    }

    [Fact]
    public async Task OrgId_FromClient_IsIgnoredOnCreateAndUpdate()
    {
        var (db, _, conn) = NewSvc();
        using (conn)
        {
            var foreign = Guid.Parse("11111111-2222-3333-4444-555555555555");
            var row = new Customer { OrgId = foreign, CustomerCode = "ORG-TEST", FullName = "Khách thử" };
            db.Add(row);
            await db.SaveChangesAsync();
            Assert.Equal(TenantContext.DefaultOrgId, row.OrgId);
            row.OrgId = foreign;
            row.FullName = "Khách sửa";
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            var saved = await db.Set<Customer>().SingleAsync(x => x.CustomerCode == "ORG-TEST");
            Assert.Equal((TenantContext.DefaultOrgId, "Khách sửa"), (saved.OrgId, saved.FullName));
        }
    }

    [Fact]
    public async Task Policy_StartsQuoted_AndPendingUw()
    {
        var (_, svc, conn) = NewSvc();
        using (conn)
        {
            var id = await NewPolicy(svc, approveUw: false);
            var p = await svc.GetPolicyAsync(id);
            Assert.Equal(PolicyStatus.Quoted, p!.Status);
            Assert.Equal(UnderwritingStatus.Pending, p.UnderwritingStatus);
        }
    }

    [Fact]
    public async Task AddReceipt_WhenPendingUW_DoesNotBypassUnderwriting_StaysQuoted()
    {
        var (_, svc, conn) = NewSvc();
        using (conn)
        {
            var id = await NewPolicy(svc, 5_000_000m, approveUw: false);
            var (ok, msg) = await svc.AddReceiptAsync(id, 5_000_000m, "Tiền mặt");
            Assert.True(ok);
            Assert.Contains("On-Hold", msg);

            var p = await svc.GetPolicyAsync(id);
            Assert.Equal(PolicyStatus.Quoted, p!.Status);
            Assert.Equal(UnderwritingStatus.Pending, p.UnderwritingStatus);
            Assert.Equal("DepositOnHold", p.Receipts.Single().ReceiptType);

            // Chỉ kích hoạt khi UW Approved
            var (uwOk, _) = await svc.UnderwriteAsync(id, true, "UW Hải", "Đã kiểm tra ảnh");
            Assert.True(uwOk);
            p = await svc.GetPolicyAsync(id);
            Assert.Equal(PolicyStatus.Active, p!.Status);
            Assert.Equal("Payment", p.Receipts.Single().ReceiptType);
        }
    }

    [Fact]
    public async Task FullPremium_WhenUwApproved_Activates()
    {
        var (_, svc, conn) = NewSvc();
        using (conn)
        {
            var id = await NewPolicy(svc, 5_000_000m, approveUw: true);
            await svc.AddReceiptAsync(id, 5_000_000m, "Tiền mặt");
            Assert.Equal(PolicyStatus.Active, (await svc.GetPolicyAsync(id))!.Status);
        }
    }

    [Fact]
    public async Task PartialPremium_StaysQuoted()
    {
        var (_, svc, conn) = NewSvc();
        using (conn)
        {
            var id = await NewPolicy(svc, 5_000_000m, approveUw: true);
            await svc.AddReceiptAsync(id, 2_000_000m, "Tiền mặt");
            Assert.Equal(PolicyStatus.Quoted, (await svc.GetPolicyAsync(id))!.Status);
        }
    }

    [Fact]
    public async Task Cancel_SetsCancelled_CalculatesShortRateRefund_AndBlocksReceipt()
    {
        var (_, svc, conn) = NewSvc();
        using (conn)
        {
            var id = await NewPolicy(svc, 10_000_000m, days: 355);
            await svc.AddReceiptAsync(id, 10_000_000m, "Chuyển khoản");

            var preview = await svc.CancelPreviewAsync(id);
            Assert.NotNull(preview);
            Assert.True(preview!.CanRefund);
            Assert.True(preview.RefundAmount > 0);

            var (ok, _, refund) = await svc.CancelPolicyAsync(id, "Bán xe");
            Assert.True(ok);
            Assert.Equal(preview.RefundAmount, refund);
            Assert.Equal(PolicyStatus.Cancelled, (await svc.GetPolicyAsync(id))!.Status);

            var (recOk, _) = await svc.AddReceiptAsync(id, 1_000_000m, "Tiền mặt");
            Assert.False(recOk);
        }
    }

    [Fact]
    public async Task Cancel_WithExistingClaim_BlocksRefund()
    {
        var (_, svc, conn) = NewSvc();
        using (conn)
        {
            var id = await NewPolicy(svc, 10_000_000m);
            await svc.AddReceiptAsync(id, 10_000_000m, "Chuyển khoản");
            await svc.FileClaimAsync(id, DateTime.Today, "Va chạm cản trước", 4_000_000m);

            var preview = await svc.CancelPreviewAsync(id);
            Assert.False(preview!.CanRefund);
            Assert.Equal(0m, preview.RefundAmount);

            var (ok, _, refund) = await svc.CancelPolicyAsync(id, "Khách hủy");
            Assert.True(ok);
            Assert.Equal(0m, refund);
        }
    }

    [Fact]
    public async Task Claim_FiveStageStateMachine_EnforcesGuardsAndComputesNetApproved()
    {
        var (db, svc, conn) = NewSvc();
        using (conn)
        {
            var id = await NewPolicy(svc, 15_000_000m);
            await svc.AddReceiptAsync(id, 15_000_000m, "Chuyển khoản");
            var cid = await svc.FileClaimAsync(id, DateTime.Today, "Vỡ đèn pha & móp cản", 12_000_000m);

            // Không được nhảy cóc từ FNOL -> Approved hoặc Paid
            var (skipPay, _) = await svc.SetClaimStatusAsync(cid, ClaimStatus.Paid);
            Assert.False(skipPay);
            var (skipApp, _) = await svc.AssessClaimAsync(cid, true, 10_000_000m, "Skip", "GĐV");
            Assert.False(skipApp);

            // Stage 2: LossSurvey (chưa kiểm tra ảnh -> chặn chuyển sang Estimate)
            var (s1, _) = await svc.SubmitLossSurveyAsync(cid, "GĐV Hải", "MiniService Cầu Giấy", "Chờ ảnh", photosChecked: false);
            Assert.True(s1);
            var (estFail, _, _) = await svc.SubmitGarageEstimateAsync(cid, "MiniService", [new("Phụ tùng", "Đèn pha", 1, 10_000_000m, 10_000_000m, 0m, null)], 0m, 100m, 500_000m, null);
            Assert.False(estFail);

            // Stage 2 đủ ảnh -> Stage 3 GarageEstimate
            var (s2, _) = await svc.SubmitLossSurveyAsync(cid, "GĐV Hải", "MiniService Cầu Giấy", "Đủ 6 ảnh", photosChecked: true);
            Assert.True(s2);

            var (estOk, _, netAmt) = await svc.SubmitGarageEstimateAsync(
                cid,
                "MiniService Cầu Giấy",
                [
                    new("Phụ tùng", "Đèn pha LED", 1, 9_000_000m, 8_500_000m, 10m, null),
                    new("Nhân công", "Tháo lắp sơn", 1, 2_000_000m, 2_000_000m, 0m, null)
                ],
                depreciationPct: 10m,
                faultRatioPct: 100m,
                deductibleApplied: 500_000m,
                note: "Khấu hao 10% đèn + miễn thường 500k");
            Assert.True(estOk);
            // 8,500,000 - 10% (850,000) + 2,000,000 = 9,650,000 - 500,000 = 9,150,000
            Assert.Equal(9_150_000m, netAmt);

            // Stage 4: Approval L1
            var (appOk, _) = await svc.AssessClaimAsync(cid, true, null, "Duyệt L1", "GĐV Hải");
            Assert.True(appOk);

            // Stage 5: Payout
            var (payOk, _) = await svc.PayoutClaimAsync(cid, "UNC-999", "Garage", "MiniService Cầu Giấy");
            Assert.True(payOk);

            var claim = await db.Claims.FirstAsync(x => x.Id == cid);
            Assert.Equal(ClaimStatus.Paid, claim.Status);
            Assert.Equal(9_150_000m, claim.NetApprovedAmount);
            Assert.Equal("UNC-999", claim.PayoutRefNo);
        }
    }

    [Fact]
    public async Task Claim_L2ApprovalAndLienholderLock_AreEnforced()
    {
        var (_, svc, conn) = NewSvc();
        using (conn)
        {
            var id = await NewPolicy(svc, 20_000_000m, lienholderBank: "BIDV", sumInsured: 1_000_000_000m);
            await svc.AddReceiptAsync(id, 20_000_000m, "Chuyển khoản");
            var cid = await svc.FileClaimAsync(id, DateTime.Today, "Thay cụm pin cao áp", 45_000_000m);
            await svc.SubmitLossSurveyAsync(cid, "GĐV Tuấn", "MiniService EV", "Đủ ảnh", true);
            var (estOk, _, netAmt) = await svc.SubmitGarageEstimateAsync(
                cid, "MiniService EV",
                [new("Phụ tùng", "Cụm pin", 1, 45_000_000m, 42_000_000m, 0m, null)],
                0m, 100m, 1_000_000m, null);
            Assert.True(estOk);
            Assert.Equal(41_000_000m, netAmt);

            // > 30 triệu phải bị chặn nếu approveL2 = false
            var (l1Fail, _) = await svc.AssessClaimAsync(cid, true, null, "Thử L1", "GĐV", approveL2: false);
            Assert.False(l1Fail);

            // Có L2 -> duyệt thành công
            var (l2Ok, _) = await svc.AssessClaimAsync(cid, true, null, "Duyệt L2", "Trưởng phòng", approveL2: true);
            Assert.True(l2Ok);

            // Có Lienholder BIDV -> chặn chi trả cho Customer nếu chưa giải chấp
            var (custLock, msgLock) = await svc.PayoutClaimAsync(cid, "UNC-1", "Customer", "Chủ xe", lienholderReleased: false);
            Assert.False(custLock);
            Assert.Contains("BIDV", msgLock);

            // Có văn bản giải chấp -> chi trả thành công
            var (custOk, _) = await svc.PayoutClaimAsync(cid, "UNC-2", "Customer", "Chủ xe", lienholderReleased: true, lienholderReleaseRef: "GC-BIDV-01");
            Assert.True(custOk);
        }
    }

    [Fact]
    public async Task FileClaim_RejectsInvalidIncidentDates_AndOverSumInsured()
    {
        var (_, svc, conn) = NewSvc();
        using (conn)
        {
            var id = await NewPolicy(svc, 5_000_000m, sumInsured: 100_000_000m);
            await svc.AddReceiptAsync(id, 5_000_000m, "Tiền mặt");

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                svc.FileClaimAsync(id, DateTime.Today.AddDays(-60), "Trước hiệu lực", 5_000_000m));
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                svc.FileClaimAsync(id, DateTime.Today.AddDays(2), "Ngày tương lai", 5_000_000m));
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                svc.FileClaimAsync(id, DateTime.Today, "Vượt STBH", 150_000_000m));
        }
    }

    [Fact]
    public async Task ExpiringSoon_FlaggedWithin30Days_AndSweepMovedOutOfGet()
    {
        var (db, svc, conn) = NewSvc();
        using (conn)
        {
            var id = await NewPolicy(svc, 1_000_000m, days: 15);
            await svc.AddReceiptAsync(id, 1_000_000m, "Tiền mặt");
            var p = await svc.GetPolicyAsync(id);
            Assert.True(p!.IsExpiringSoon);

            // Tạo hợp đồng đã hết hạn ngày hôm qua nhưng Status đang Active
            var expiredId = await NewPolicy(svc, 1_000_000m, days: -2);
            await svc.AddReceiptAsync(expiredId, 1_000_000m, "Tiền mặt");

            // GET không được tự động sửa DB
            await svc.PoliciesAsync(null, null);
            Assert.Equal(PolicyStatus.Active, (await db.Policies.FindAsync(expiredId))!.Status);

            // RunExpirySweepAsync tường minh mới chuyển Expired
            var swept = await svc.RunExpirySweepAsync();
            Assert.Equal(1, swept);
            Assert.Equal(PolicyStatus.Expired, (await db.Policies.FindAsync(expiredId))!.Status);
        }
    }

    [Fact]
    public async Task GetByPlate_ReturnsNormalizedActivePolicy()
    {
        var (_, svc, conn) = NewSvc();
        using (conn)
        {
            var id = await NewPolicy(svc, 1_000_000m);
            await svc.AddReceiptAsync(id, 1_000_000m, "Tiền mặt");
            var p = await svc.GetByPlateAsync("30A12345");
            Assert.NotNull(p);
            Assert.Equal(id, p!.Id);
        }
    }

    [Fact]
    public void PremiumCalculation_Nd67_And_PhysicalDamage_WorkAccurately()
    {
        var (_, svc, conn) = NewSvc();
        using (conn)
        {
            // Default PhysicalDamage 1 tỷ xe mới = 1.35% = 13,500,000
            var r = svc.CalculatePremium(InsuranceType.PhysicalDamage, 1_000_000_000m, DateTime.Today.Year, 12);
            Assert.Equal(1.35m, r.RatePercent);
            Assert.Equal(13_500_000m, r.Premium);

            // NĐ 67/2023 TNDS bắt buộc <= 6 chỗ không KDVT = 437,000 net + 10% VAT = 480,700 (không phụ thuộc SumInsured)
            var tpl5 = svc.CalculatePremium(InsuranceType.CompulsoryTPL, 500_000_000m, 2024, 12, seatCount: 5, isCommercial: false);
            Assert.Equal(480_700m, tpl5.Premium);
            Assert.Equal(4_370m, tpl5.MotorFundAmount);

            // NĐ 67/2023 TNDS <= 5 chỗ KDVT = 756,000 net + 10% VAT = 831,600
            var tplCom = svc.CalculatePremium(InsuranceType.CompulsoryTPL, 500_000_000m, 2024, 12, seatCount: 5, isCommercial: true);
            Assert.Equal(831_600m, tplCom.Premium);

            // PhysicalDamage với Thủy kích (+0.10%) + NCB +1 (-10%)
            var physNcb = svc.CalculatePremium(InsuranceType.PhysicalDamage, 1_000_000_000m, DateTime.Today.Year, 12, ncbLevel: 1, flood: true);
            Assert.True(physNcb.Premium < 13_500_000m);
        }
    }

    [Fact]
    public async Task RenewalQueue_And_RenewPolicy_ComputeNcbAndLinkParent()
    {
        var (_, svc, conn) = NewSvc();
        using (conn)
        {
            var id = await NewPolicy(svc, 10_000_000m, days: 20);
            await svc.AddReceiptAsync(id, 10_000_000m, "Chuyển khoản");

            var q30 = await svc.GetRenewalsAsync("30", null);
            Assert.Single(q30);
            Assert.Equal(-10m, q30[0].NcbDiscountPct);
            Assert.Equal(9_000_000m, q30[0].SuggestedRenewalPremium);

            var (logOk, _) = await svc.LogRenewalContactAsync(id, "Đã gọi khách", "Contacted");
            Assert.True(logOk);

            var (renOk, _, newId) = await svc.RenewPolicyAsync(id, null, null, null, null, null, true, "Tái tục năm 2");
            Assert.True(renOk);
            Assert.NotNull(newId);

            var renewed = await svc.GetPolicyAsync(newId!.Value);
            Assert.Equal(id, renewed!.ParentPolicyId);
            Assert.Equal(9_000_000m, renewed.Premium);
            Assert.Equal(UnderwritingStatus.Approved, renewed.UnderwritingStatus);
        }
    }

    [Fact]
    public async Task InsurerAndPolicy_CrudAndDeleteGuards_Work()
    {
        var (_, svc, conn) = NewSvc();
        using (conn)
        {
            var iid = await svc.CreateInsurerAsync(new Insurer { Code = "BV", Name = "Bảo Việt", CommissionRatePct = 15m, IsDefault = true });
            var (updOk, _) = await svc.UpdateInsurerAsync(iid, new Insurer { Code = "BV", Name = "Bảo Việt Pro", CommissionRatePct = 18m, IsDefault = true, IsActive = true });
            Assert.True(updOk);

            // Vượt trần TT67 (> 20%) bị chặn
            var (capFail, _) = await svc.UpdateInsurerAsync(iid, new Insurer { Code = "BV", Name = "Bảo Việt", CommissionRatePct = 25m });
            Assert.False(capFail);

            var pid = await svc.CreatePolicyAsync(new Policy
            {
                CustomerName = "Test", VehiclePlate = "30K-111.11", InsurerId = iid,
                Type = InsuranceType.CompulsoryTPL, SumInsured = 150_000_000m, Premium = 480_700m,
                StartDate = DateTime.Today, EndDate = DateTime.Today.AddYears(1)
            });

            // Không thể xóa Insurer đã có hợp đồng
            var (delInsFail, _) = await svc.DeleteInsurerAsync(iid);
            Assert.False(delInsFail);

            // Sửa & xóa Policy khi chưa thu phí/bồi thường
            var (updPolOk, _) = await svc.UpdatePolicyAsync(pid, new Policy { CustomerName = "Test Edited", VehiclePlate = "30K-111.11", InsurerId = iid, Type = InsuranceType.CompulsoryTPL, SumInsured = 150_000_000m, Premium = 480_700m });
            Assert.True(updPolOk);
            var (delPolOk, _) = await svc.DeletePolicyAsync(pid);
            Assert.True(delPolOk);

            // Sau khi xóa hết policy -> xóa được Insurer
            var (delInsOk, _) = await svc.DeleteInsurerAsync(iid);
            Assert.True(delInsOk);
        }
    }

    [Fact]
    public async Task Underwrite_Reject_BlocksReceipt_And_CancelsPolicy()
    {
        var (_, svc, conn) = NewSvc();
        using (conn)
        {
            var id = await NewPolicy(svc, 5_000_000m, approveUw: false);
            var (ok, _) = await svc.UnderwriteAsync(id, false, "GĐV", "Xe không đủ hồ sơ");
            Assert.True(ok);
            var p = await svc.GetPolicyAsync(id);
            Assert.Equal(UnderwritingStatus.Rejected, p!.UnderwritingStatus);
            Assert.Equal(PolicyStatus.Cancelled, p.Status);
            var (payOk, _) = await svc.AddReceiptAsync(id, 5_000_000m, "Tiền mặt");
            Assert.False(payOk);
        }
    }

    [Fact]
    public async Task MoneyAndState_CannotBeRepeatedOrChangedAfterDecision()
    {
        var (db, svc, conn) = NewSvc();
        using (conn)
        {
            var id = await NewPolicy(svc, 5_000_000m);
            Assert.True((await svc.AddReceiptAsync(id, 3_000_000m, "Tiền mặt")).ok);
            Assert.False((await svc.AddReceiptAsync(id, 3_000_000m, "Tiền mặt")).ok);
            Assert.True((await svc.AddReceiptAsync(id, 2_000_000m, "Tiền mặt")).ok);
            Assert.False((await svc.AddReceiptAsync(id, 1m, "Tiền mặt")).ok);
            Assert.False((await svc.UnderwriteAsync(id, false, "GĐV", "bấm nhầm")).ok);
            Assert.Equal(PolicyStatus.Active, (await svc.GetPolicyAsync(id))!.Status);

            var cid = await svc.FileClaimAsync(id, DateTime.Today, "Va quẹt", 2_000_000m);
            var claim = await db.Claims.FirstAsync(c => c.Id == cid);
            claim.Status = ClaimStatus.Approved;
            await db.SaveChangesAsync();
            Assert.False((await svc.UpdateClaimAsync(cid, null, null, 9_000_000m, null)).ok);
            Assert.False((await svc.DeleteClaimAsync(cid)).ok);

            db.CommissionLedgers.Add(new CommissionLedger { PolicyId = id, InsurerId = claim.Policy.InsurerId, Code = "HH-T1", Status = "Payable" });
            await db.SaveChangesAsync();
            var ledger = await db.CommissionLedgers.OrderByDescending(x => x.Id).FirstAsync(x => x.Code == "HH-T1");
            var ent = new EnterpriseInsuranceService(db, svc);
            Assert.True((await ent.SettleCommissionLedgerAsync(ledger.Id)).ok);
            Assert.False((await ent.SettleCommissionLedgerAsync(ledger.Id)).ok);
        }
    }

    [Fact]
    public async Task Seeder_IsIdempotent_AndBackfillsRichData()
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        using (conn)
        {
            var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
            var db = new AppDbContext(opt, new TenantContext { OrgId = TenantContext.DefaultOrgId });
            await Seeder.SeedAsync(db);
            await Seeder.SeedAsync(db);
            Assert.Equal(5, await db.Insurers.CountAsync());
            Assert.Equal(16, await db.Policies.CountAsync());
            Assert.Equal(12, await db.Claims.CountAsync());
            Assert.Equal(13, await db.Policies.CountAsync(p => p.ProductCategory == "Motor"));
            Assert.Equal(3, await db.Policies.CountAsync(p => p.ProductCategory == "MarineCargo"));
        }
    }
}
