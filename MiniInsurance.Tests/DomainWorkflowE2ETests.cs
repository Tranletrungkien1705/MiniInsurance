using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiniInsurance.Models;
using Xunit;

namespace MiniInsurance.Tests;

[Collection("MiniInsuranceWeb")]
public sealed class DomainWorkflowE2ETests
{
    private readonly MiniInsuranceWebFactory _factory;

    public DomainWorkflowE2ETests(MiniInsuranceWebFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Quote_To_PolicyIssue_ClaimIntake_PayoutApprove_And_Reject_E2E_With_Exports()
    {
        // Isolated DB so seeded counts asserted by ExportEndpointsTests remain untouched
        await using var isoFactory = new IsolatedMiniInsuranceWebFactory();
        using var client = isoFactory.CreateClient();

        // 1. Quote calculation
        var quoteResp = await client.PostAsJsonAsync("/api/v1/quotes/calculate", new
        {
            type = 1,
            vehicleCategory = "SedanUnder6",
            usageType = "NonCommercial",
            vehicleYear = 2026,
            seatCount = 5,
            sumInsured = 900_000_000m,
            termMonths = 12,
            deductibleAmount = 500_000m,
            ncbLevel = 0,
            flood = true,
            theft = true,
            genuineGarage = true
        });
        quoteResp.EnsureSuccessStatusCode();
        using var quoteDoc = JsonDocument.Parse(await quoteResp.Content.ReadAsStringAsync());
        Assert.True(quoteDoc.RootElement.GetArrayLength() >= 1);
        var chosen = quoteDoc.RootElement[0];
        var insurerId = chosen.GetProperty("insurerId").GetInt32();
        var quotedPremium = chosen.GetProperty("totalPayable").GetDecimal();

        // 2. Convert Quote -> Quoted Policy
        var plate = $"30K-{Random.Shared.Next(100, 999)}.{Random.Shared.Next(10, 99)}";
        var convResp = await client.PostAsJsonAsync("/api/v1/quotes/convert", new
        {
            insurerId,
            type = 1,
            sumInsured = 900_000_000m,
            premium = quotedPremium,
            vehicleYear = 2026,
            seatCount = 5,
            isCommercialUse = false,
            deductibleAmount = 500_000m,
            ncbLevel = 0,
            includesFloodClause = true,
            includesTheftClause = true,
            includesGenuineGarage = true,
            customerName = "Nguyễn Văn E2E",
            customerPhone = "0905123456",
            vehiclePlate = plate,
            vehicleModel = "Hyundai Santa Fe 2026"
        });
        convResp.EnsureSuccessStatusCode();
        using var convDoc = JsonDocument.Parse(await convResp.Content.ReadAsStringAsync());
        Assert.True(convDoc.RootElement.GetProperty("ok").GetBoolean());
        var policyId = convDoc.RootElement.GetProperty("policyId").GetInt32();

        // 3. Policy Issue: Underwrite Approve + Full Premium Receipt -> Active
        var uwResp = await client.PostAsJsonAsync($"/api/v1/policies/{policyId}/underwrite", new
        {
            approve = true,
            by = "UW E2E",
            note = "Đủ hồ sơ ảnh xe và đăng kiểm"
        });
        uwResp.EnsureSuccessStatusCode();

        var rcResp = await client.PostAsJsonAsync($"/api/v1/policies/{policyId}/receipt", new
        {
            amount = quotedPremium,
            method = "Chuyển khoản",
            referenceNo = $"PT-E2E-{policyId}"
        });
        rcResp.EnsureSuccessStatusCode();

        var polDetailResp = await client.GetAsync($"/api/v1/policies/{policyId}");
        polDetailResp.EnsureSuccessStatusCode();
        using var polDoc = JsonDocument.Parse(await polDetailResp.Content.ReadAsStringAsync());
        Assert.Equal((int)PolicyStatus.Active, polDoc.RootElement.GetProperty("status").GetInt32());

        // 4. Claim Intake (FNOL) -> Loss Survey -> Garage Estimate -> Approve -> Payout
        var fnol1Resp = await client.PostAsJsonAsync($"/api/v1/policies/{policyId}/claims", new
        {
            incidentDate = DateTime.Today.ToString("yyyy-MM-dd"),
            description = "Va quẹt cản trước và đèn pha trái tại ngã tư",
            claimAmount = 14_000_000m,
            garageName = "MiniService Giải Phóng"
        });
        fnol1Resp.EnsureSuccessStatusCode();
        using var fnol1Doc = JsonDocument.Parse(await fnol1Resp.Content.ReadAsStringAsync());
        var claimId1 = fnol1Doc.RootElement.GetProperty("id").GetInt32();

        var surveyResp = await client.PostAsJsonAsync($"/api/v1/claims/{claimId1}/survey", new
        {
            surveyorName = "Giám định viên Hùng",
            garageName = "MiniService Giải Phóng",
            surveyNote = "Xác nhận hiện trường hợp lệ",
            photosChecked = true
        });
        surveyResp.EnsureSuccessStatusCode();

        var estResp = await client.PostAsJsonAsync($"/api/v1/claims/{claimId1}/estimate", new
        {
            garageName = "MiniService Giải Phóng",
            depreciationPct = 0m,
            faultRatioPct = 100m,
            deductibleApplied = 500_000m,
            note = "Thay cản trước + đèn pha",
            items = new[]
            {
                new
                {
                    itemType = "Phụ tùng",
                    partName = "Đèn pha LED trái",
                    quantity = 1,
                    proposedAmount = 11_000_000m,
                    approvedAmount = 10_500_000m,
                    depreciationPct = 0m,
                    note = "Chính hãng"
                },
                new
                {
                    itemType = "Nhân công",
                    partName = "Công tháo lắp & sơn cản",
                    quantity = 1,
                    proposedAmount = 3_000_000m,
                    approvedAmount = 3_000_000m,
                    depreciationPct = 0m,
                    note = "Theo bảng giá"
                }
            }
        });
        estResp.EnsureSuccessStatusCode();

        var approveResp = await client.PostAsJsonAsync($"/api/v1/claims/{claimId1}/assess", new
        {
            approve = true,
            assessedAmount = 13_000_000m,
            note = "Phê duyệt chi trả sửa chữa",
            by = "Trưởng phòng Bồi thường",
            approveL2 = true
        });
        approveResp.EnsureSuccessStatusCode();

        var payoutResp = await client.PostAsJsonAsync($"/api/v1/claims/{claimId1}/payout", new
        {
            refNo = $"UNC-E2E-{claimId1}",
            payeeType = "Garage",
            payeeName = "MiniService Giải Phóng",
            lienholderReleased = true
        });
        payoutResp.EnsureSuccessStatusCode();

        var cl1Detail = await client.GetAsync($"/api/v1/claims/{claimId1}");
        cl1Detail.EnsureSuccessStatusCode();
        using var cl1Doc = JsonDocument.Parse(await cl1Detail.Content.ReadAsStringAsync());
        Assert.Equal((int)ClaimStatus.Paid, cl1Doc.RootElement.GetProperty("status").GetInt32());
        Assert.Equal($"UNC-E2E-{claimId1}", cl1Doc.RootElement.GetProperty("payoutRefNo").GetString());

        // 5. Claim Intake -> Reject path (cannot payout rejected claim)
        var fnol2Resp = await client.PostAsJsonAsync($"/api/v1/policies/{policyId}/claims", new
        {
            incidentDate = DateTime.Today.ToString("yyyy-MM-dd"),
            description = "Hư hỏng lốp do hao mòn tự nhiên",
            claimAmount = 4_500_000m,
            garageName = "MiniService Giải Phóng"
        });
        fnol2Resp.EnsureSuccessStatusCode();
        using var fnol2Doc = JsonDocument.Parse(await fnol2Resp.Content.ReadAsStringAsync());
        var claimId2 = fnol2Doc.RootElement.GetProperty("id").GetInt32();

        var rejectResp = await client.PostAsJsonAsync($"/api/v1/claims/{claimId2}/assess", new
        {
            approve = false,
            assessedAmount = 0m,
            note = "Thuộc điểm loại trừ hao mòn tự nhiên",
            by = "Giám định viên Hùng"
        });
        rejectResp.EnsureSuccessStatusCode();

        var cl2Detail = await client.GetAsync($"/api/v1/claims/{claimId2}");
        cl2Detail.EnsureSuccessStatusCode();
        using var cl2Doc = JsonDocument.Parse(await cl2Detail.Content.ReadAsStringAsync());
        Assert.Equal((int)ClaimStatus.Rejected, cl2Doc.RootElement.GetProperty("status").GetInt32());

        var badPayout = await client.PostAsJsonAsync($"/api/v1/claims/{claimId2}/payout", new { refNo = "UNC-SHOULD-FAIL" });
        Assert.Equal(HttpStatusCode.BadRequest, badPayout.StatusCode);

        // 6. Exports (Certificate PDF, Claim Assessment PDF, Insurance XLSX & PDF)
        var certPdf = await client.GetAsync($"/api/v1/export/policies/{policyId}/certificate.pdf");
        Assert.Equal(HttpStatusCode.OK, certPdf.StatusCode);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(await certPdf.Content.ReadAsByteArrayAsync(), 0, 5));

        var assessPdf = await client.GetAsync($"/api/v1/export/claims/{claimId1}/assessment.pdf");
        Assert.Equal(HttpStatusCode.OK, assessPdf.StatusCode);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(await assessPdf.Content.ReadAsByteArrayAsync(), 0, 5));

        var wbResp = await client.GetAsync("/api/v1/export/insurance.xlsx");
        Assert.Equal(HttpStatusCode.OK, wbResp.StatusCode);
        var wbBytes = await wbResp.Content.ReadAsByteArrayAsync();
        Assert.Equal((byte)'P', wbBytes[0]);
        Assert.Equal((byte)'K', wbBytes[1]);

        var sumPdf = await client.GetAsync("/api/v1/export/insurance.pdf");
        Assert.Equal(HttpStatusCode.OK, sumPdf.StatusCode);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(await sumPdf.Content.ReadAsByteArrayAsync(), 0, 5));
    }

    [Fact]
    public async Task Guest_Unauthenticated_Requests_Return_401_While_Public_Endpoints_Work()
    {
        var guestFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureTestServices(services =>
            {
                services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = NoAuthHandler.SchemeName;
                    options.DefaultChallengeScheme = NoAuthHandler.SchemeName;
                    options.DefaultScheme = NoAuthHandler.SchemeName;
                }).AddScheme<AuthenticationSchemeOptions, NoAuthHandler>(NoAuthHandler.SchemeName, _ => { });
            });
        });
        using var guestClient = guestFactory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        Assert.Equal(HttpStatusCode.Unauthorized, (await guestClient.GetAsync("/api/v1/policies")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guestClient.PostAsJsonAsync("/api/v1/quotes/convert", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guestClient.PostAsJsonAsync("/api/v1/policies/1/claims", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guestClient.PostAsJsonAsync("/api/v1/orgs/switch", new { apiKey = "invalid" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guestClient.GetAsync("/api/v1/export/insurance.xlsx")).StatusCode);

        // Public health & QR verification remain accessible
        Assert.Equal(HttpStatusCode.OK, (await guestClient.GetAsync("/healthz")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await guestClient.GetAsync("/api/public/verify-cert?code=HDBH-2603-0001")).StatusCode);
    }

    private sealed class NoAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "GuestNoAuth";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
            => Task.FromResult(AuthenticateResult.NoResult());
    }

    private sealed class IsolatedMiniInsuranceWebFactory : WebApplicationFactory<Program>
    {
        private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"miniins_e2e_{Guid.NewGuid():N}.db");
        private readonly string? _prevConn;

        public IsolatedMiniInsuranceWebFactory()
        {
            _prevConn = Environment.GetEnvironmentVariable("CONNECTION_STRING");
            Environment.SetEnvironmentVariable("CONNECTION_STRING", $"Data Source={_dbPath}");
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureTestServices(services =>
            {
                services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = TestAuthScheme.SchemeName;
                    options.DefaultChallengeScheme = TestAuthScheme.SchemeName;
                    options.DefaultScheme = TestAuthScheme.SchemeName;
                }).AddScheme<AuthenticationSchemeOptions, TestAuthScheme>(TestAuthScheme.SchemeName, _ => { });
            });
        }

        private sealed class TestAuthScheme(
            IOptionsMonitor<AuthenticationSchemeOptions> options,
            ILoggerFactory logger,
            UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
        {
            public const string SchemeName = "InsuranceE2EAuth";

            protected override Task<AuthenticateResult> HandleAuthenticateAsync()
            {
                var claims = new[]
                {
                    new System.Security.Claims.Claim("sub", "insurance-e2e-admin"),
                    new System.Security.Claims.Claim("name", "Insurance E2E Admin"),
                    new System.Security.Claims.Claim("email", "admin@miniinsurance.vn"),
                    new System.Security.Claims.Claim("role", "Admin"),
                    new System.Security.Claims.Claim("role", "Giám định viên")
                };
                var identity = new System.Security.Claims.ClaimsIdentity(claims, SchemeName, "name", "role");
                return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new System.Security.Claims.ClaimsPrincipal(identity), SchemeName)));
            }
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            Environment.SetEnvironmentVariable("CONNECTION_STRING", _prevConn);
            try
            {
                if (File.Exists(_dbPath))
                    File.Delete(_dbPath);
            }
            catch
            {
                // Ignore cleanup lock on Windows
            }
        }
    }
}
