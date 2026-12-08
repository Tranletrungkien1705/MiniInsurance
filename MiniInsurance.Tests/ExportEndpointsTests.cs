using System.Net;
using System.Text;
using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc.Testing;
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

public sealed class ExportEndpointsTests : IClassFixture<MiniInsuranceWebFactory>
{
    private readonly HttpClient _client;

    public ExportEndpointsTests(MiniInsuranceWebFactory factory)
    {
        _client = factory.CreateClient();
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
}
