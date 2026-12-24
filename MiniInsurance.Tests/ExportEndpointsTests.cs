using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace MiniInsurance.Tests;

public sealed class MiniInsuranceWebFactory : WebApplicationFactory<Program>
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"miniins_test_{Guid.NewGuid():N}.db");
    private readonly string? _prevConn;

    public MiniInsuranceWebFactory()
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
                options.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
                options.DefaultChallengeScheme = TestAuthHandler.SchemeName;
                options.DefaultScheme = TestAuthHandler.SchemeName;
            }).AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { });
        });
    }

    private sealed class TestAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "InsuranceTestAuth";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var claims = new[]
            {
                new Claim("sub", "insurance-test-admin"),
                new Claim("name", "Insurance Test Admin"),
                new Claim("email", "admin@miniinsurance.vn"),
                new Claim("role", "Admin"),
                new Claim("role", "Giám định viên")
            };
            var identity = new ClaimsIdentity(claims, SchemeName, "name", "role");
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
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

[CollectionDefinition("MiniInsuranceWeb")]
public sealed class MiniInsuranceWebCollection : ICollectionFixture<MiniInsuranceWebFactory> { }

[Collection("MiniInsuranceWeb")]
public sealed class ExportEndpointsTests
{
    private readonly HttpClient _client;

    public ExportEndpointsTests(MiniInsuranceWebFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Theory]
    [InlineData("https://miniinsurance-n1vy.onrender.com", true)]
    [InlineData("https://ke-la.onrender.com", false)]
    [InlineData("http://miniinsurance-n1vy.onrender.com", false)]
    public async Task Cors_ChiNhanHostCuaApp(string origin, bool allowed)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, "/healthz");
        req.Headers.Add("Origin", origin);
        using var res = await _client.SendAsync(req);
        Assert.Equal(allowed, res.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task ExportInsuranceWorkbook_ReturnsValidXlsx_WithExpectedSheetsAndHeaders()
    {
        var resp = await _client.GetAsync("/api/v1/export/insurance.xlsx");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", resp.Content.Headers.ContentType?.MediaType);

        var bytes = await resp.Content.ReadAsByteArrayAsync();
        Assert.True(bytes.Length > 1000);
        Assert.Equal((byte)'P', bytes[0]);
        Assert.Equal((byte)'K', bytes[1]);
        Assert.Equal((byte)0x03, bytes[2]);
        Assert.Equal((byte)0x04, bytes[3]);

        using var ms = new MemoryStream(bytes);
        using var wb = new XLWorkbook(ms);

        Assert.True(wb.TryGetWorksheet("HopDongBaoHiem_Policies", out var wsPolicies));
        Assert.True(wb.TryGetWorksheet("HoSoBoiThuong_Claims", out var wsClaims));
        Assert.True(wb.TryGetWorksheet("HangBaoHiem_Insurers", out var wsInsurers));

        Assert.Equal(1, wsPolicies.SheetView.SplitRow);
        Assert.Equal(1, wsClaims.SheetView.SplitRow);
        Assert.Equal(1, wsInsurers.SheetView.SplitRow);

        Assert.Equal(XLColor.FromHtml("#0F766E").Color, wsPolicies.Cell(1, 1).Style.Fill.BackgroundColor.Color);
        Assert.True(wsPolicies.Column(1).Width >= 10);
        Assert.True(wsPolicies.RowsUsed().Count() >= 2);
        Assert.True(wsClaims.RowsUsed().Count() >= 2);
        Assert.True(wsInsurers.RowsUsed().Count() >= 2);
    }

    [Fact]
    public async Task ExportPolicyCertificate_ReturnsValidPdf_ForSeededPolicy()
    {
        var listResp = await _client.GetAsync("/api/v1/policies");
        listResp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await listResp.Content.ReadAsStringAsync());
        var firstId = doc.RootElement[0].GetProperty("id").GetInt32();

        var resp = await _client.GetAsync($"/api/v1/export/policies/{firstId}/certificate.pdf");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Equal("application/pdf", resp.Content.Headers.ContentType?.MediaType);

        var bytes = await resp.Content.ReadAsByteArrayAsync();
        Assert.True(bytes.Length > 1000);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(bytes, 0, 5));
    }

    [Fact]
    public async Task ExportPolicyCertificate_Returns404_WhenInvalidId()
    {
        var resp = await _client.GetAsync("/api/v1/export/policies/999999/certificate.pdf");
        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
    }

    [Fact]
    public async Task ExportClaimAssessment_ReturnsValidPdf_ForSeededClaim()
    {
        var listResp = await _client.GetAsync("/api/v1/claims");
        listResp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await listResp.Content.ReadAsStringAsync());
        var firstId = doc.RootElement[0].GetProperty("id").GetInt32();

        var resp = await _client.GetAsync($"/api/v1/export/claims/{firstId}/assessment.pdf");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Equal("application/pdf", resp.Content.Headers.ContentType?.MediaType);

        var bytes = await resp.Content.ReadAsByteArrayAsync();
        Assert.True(bytes.Length > 1000);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(bytes, 0, 5));
    }

    [Fact]
    public async Task ExportClaimAssessment_Returns404_WhenInvalidId()
    {
        var resp = await _client.GetAsync("/api/v1/export/claims/999999/assessment.pdf");
        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
    }

    [Fact]
    public async Task ExportInsuranceSummaryPdf_ReturnsValidPdf()
    {
        var resp = await _client.GetAsync("/api/v1/export/insurance.pdf");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Equal("application/pdf", resp.Content.Headers.ContentType?.MediaType);

        var bytes = await resp.Content.ReadAsByteArrayAsync();
        Assert.True(bytes.Length > 1000);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(bytes, 0, 5));
    }

    [Fact]
    public async Task Pagination_WorksOnPoliciesClaimsInsurersAndRenewals()
    {
        var pResp = await _client.GetAsync("/api/v1/policies?page=1&pageSize=15");
        pResp.EnsureSuccessStatusCode();
        using var pDoc = JsonDocument.Parse(await pResp.Content.ReadAsStringAsync());
        Assert.Equal(15, pDoc.RootElement.GetProperty("items").GetArrayLength());
        Assert.Equal(16, pDoc.RootElement.GetProperty("total").GetInt32());
        Assert.Equal(2, pDoc.RootElement.GetProperty("totalPages").GetInt32());

        var cResp = await _client.GetAsync("/api/v1/claims?page=1&pageSize=15");
        cResp.EnsureSuccessStatusCode();
        using var cDoc = JsonDocument.Parse(await cResp.Content.ReadAsStringAsync());
        Assert.Equal(12, cDoc.RootElement.GetProperty("items").GetArrayLength());

        var iResp = await _client.GetAsync("/api/v1/insurers?page=1&pageSize=15");
        iResp.EnsureSuccessStatusCode();
        using var iDoc = JsonDocument.Parse(await iResp.Content.ReadAsStringAsync());
        Assert.Equal(5, iDoc.RootElement.GetProperty("items").GetArrayLength());

        var rResp = await _client.GetAsync("/api/v1/renewals?window=all&page=1&pageSize=15");
        rResp.EnsureSuccessStatusCode();
        using var rDoc = JsonDocument.Parse(await rResp.Content.ReadAsStringAsync());
        Assert.True(rDoc.RootElement.GetProperty("total").GetInt32() >= 4);
    }

    [Fact]
    public async Task CommissionLossRatioReport_AndExports_ReturnValidJsonXlsxAndPdf()
    {
        var jsonResp = await _client.GetAsync("/api/v1/reports/commission-loss-ratio");
        jsonResp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await jsonResp.Content.ReadAsStringAsync());
        Assert.True(doc.RootElement.GetProperty("gwp").GetDecimal() > 0);
        Assert.True(doc.RootElement.GetProperty("byInsurer").GetArrayLength() >= 5);

        var xlsxResp = await _client.GetAsync("/api/v1/export/commission-loss-ratio.xlsx");
        Assert.Equal(HttpStatusCode.OK, xlsxResp.StatusCode);
        var xBytes = await xlsxResp.Content.ReadAsByteArrayAsync();
        Assert.Equal((byte)'P', xBytes[0]);
        Assert.Equal((byte)'K', xBytes[1]);
        using var ms = new MemoryStream(xBytes);
        using var wb = new XLWorkbook(ms);
        Assert.True(wb.TryGetWorksheet("TongQuan_BI_Summary", out _));
        Assert.True(wb.TryGetWorksheet("HoaHong_LossRatio_HangBH", out _));

        var pdfResp = await _client.GetAsync("/api/v1/export/commission-loss-ratio.pdf");
        Assert.Equal(HttpStatusCode.OK, pdfResp.StatusCode);
        var pBytes = await pdfResp.Content.ReadAsByteArrayAsync();
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(pBytes, 0, 5));
    }

    [Fact]
    public async Task OrgSwitcher_And_Favicon_And_PureReactShell_Work()
    {
        var favResp = await _client.GetAsync("/favicon.ico");
        Assert.Equal(HttpStatusCode.OK, favResp.StatusCode);

        var rootHtml = await _client.GetStringAsync("/");
        Assert.Contains("id=\"root\"", rootHtml);
        Assert.DoesNotContain("<iframe", rootHtml, StringComparison.OrdinalIgnoreCase);

        var regResp = await _client.PostAsJsonAsync("/api/orgs/register", new { name = "Chi nhánh Test QA", code = "QA-01" });
        regResp.EnsureSuccessStatusCode();
        using var regDoc = JsonDocument.Parse(await regResp.Content.ReadAsStringAsync());
        var apiKey = regDoc.RootElement.GetProperty("apiKey").GetString()!;

        var req = new HttpRequestMessage(HttpMethod.Get, "/api/v1/policies");
        req.Headers.Add("X-Api-Key", apiKey);
        var polResp = await _client.SendAsync(req);
        polResp.EnsureSuccessStatusCode();
        using var polDoc = JsonDocument.Parse(await polResp.Content.ReadAsStringAsync());
        Assert.Equal(0, polDoc.RootElement.GetArrayLength());

        var swResp = await _client.PostAsJsonAsync("/api/v1/orgs/switch", new { apiKey });
        Assert.Equal(HttpStatusCode.OK, swResp.StatusCode);
    }

    [Fact]
    public async Task InsurersCrud_CreateUpdateDelete_ViaHttp_Works()
    {
        var createResp = await _client.PostAsJsonAsync("/api/v1/insurers", new
        {
            code = "VNI",
            name = "Bảo hiểm Hàng không VNI",
            taxCode = "0102725214",
            hotline = "1900969690",
            claimsHotline = "1900969690",
            commissionRatePct = 14.5m,
            isDefault = false,
            isActive = true
        });
        createResp.EnsureSuccessStatusCode();
        using var cDoc = JsonDocument.Parse(await createResp.Content.ReadAsStringAsync());
        var id = cDoc.RootElement.GetProperty("id").GetInt32();

        var putResp = await _client.PutAsJsonAsync($"/api/v1/insurers/{id}", new
        {
            code = "VNI",
            name = "Bảo hiểm VNI Pro",
            taxCode = "0102725214",
            hotline = "1900969690",
            claimsHotline = "1800969690",
            commissionRatePct = 16.0m,
            isDefault = false,
            isActive = true
        });
        Assert.Equal(HttpStatusCode.OK, putResp.StatusCode);

        var delResp = await _client.DeleteAsync($"/api/v1/insurers/{id}");
        Assert.Equal(HttpStatusCode.OK, delResp.StatusCode);
    }
}
