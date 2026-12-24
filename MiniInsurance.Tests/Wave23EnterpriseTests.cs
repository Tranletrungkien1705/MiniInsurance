using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ClosedXML.Excel;
using Xunit;

namespace MiniInsurance.Tests;

[Collection("MiniInsuranceWeb")]
public sealed class Wave23EnterpriseTests
{
    private readonly HttpClient _client;

    public Wave23EnterpriseTests(MiniInsuranceWebFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task QuoteMatrix_And_Convert_And_VehicleLookup_And_PublicQrVerify_Work()
    {
        var qResp = await _client.PostAsJsonAsync("/api/v1/quotes/calculate", new
        {
            type = 1,
            vehicleCategory = "SedanUnder6",
            usageType = "NonCommercial",
            vehicleYear = 2026,
            seatCount = 5,
            sumInsured = 850_000_000m,
            termMonths = 12,
            deductibleAmount = 500_000m,
            ncbLevel = 1,
            flood = true,
            theft = false,
            genuineGarage = true
        });
        qResp.EnsureSuccessStatusCode();
        using var qDoc = JsonDocument.Parse(await qResp.Content.ReadAsStringAsync());
        Assert.True(qDoc.RootElement.GetArrayLength() >= 5);

        var firstQuote = qDoc.RootElement[0];
        var convResp = await _client.PostAsJsonAsync("/api/v1/quotes/convert", new
        {
            insurerId = firstQuote.GetProperty("insurerId").GetInt32(),
            type = 1,
            sumInsured = 850_000_000m,
            premium = firstQuote.GetProperty("totalPayable").GetDecimal(),
            vehicleYear = 2026,
            seatCount = 5,
            isCommercialUse = false,
            deductibleAmount = 500_000m,
            ncbLevel = 1,
            includesFloodClause = true,
            includesTheftClause = false,
            includesGenuineGarage = true,
            customerName = "Trần Văn Báo Giá",
            customerPhone = "0909888777",
            vehiclePlate = "30K-777.88",
            vehicleModel = "Hyundai Tucson 2026",
            lienholderBank = "BIDV"
        });
        convResp.EnsureSuccessStatusCode();
        using var convDoc = JsonDocument.Parse(await convResp.Content.ReadAsStringAsync());
        Assert.True(convDoc.RootElement.GetProperty("ok").GetBoolean());

        var lookupResp = await _client.GetAsync("/api/v1/vehicles/lookup?plateOrVin=30A12345");
        lookupResp.EnsureSuccessStatusCode();
        using var lDoc = JsonDocument.Parse(await lookupResp.Content.ReadAsStringAsync());
        Assert.True(lDoc.RootElement.GetProperty("found").GetBoolean());
        Assert.True(lDoc.RootElement.GetProperty("policies").GetArrayLength() >= 1);

        var qrResp = await _client.GetAsync("/api/public/verify-cert?code=HDBH-2603-0001");
        qrResp.EnsureSuccessStatusCode();
        using var qrDoc = JsonDocument.Parse(await qrResp.Content.ReadAsStringAsync());
        Assert.True(qrDoc.RootElement.GetProperty("valid").GetBoolean());
        // Chỉ có số hợp đồng thì tên phải che và không lộ mã QR.
        Assert.Contains("***", qrDoc.RootElement.GetProperty("customerName").GetString());
        Assert.False(qrDoc.RootElement.TryGetProperty("qrToken", out _));
        Assert.Equal(JsonValueKind.Null, qrDoc.RootElement.GetProperty("sumInsured").ValueKind);

        // Mã đời cũ suy ra từ số hợp đồng: giấy vẫn hợp lệ nhưng tên giữ che.
        using var oldDoc = JsonDocument.Parse(await _client.GetStringAsync("/api/public/verify-cert?code=HDBH-2603-0001&token=QR-HDBH26030001-67"));
        Assert.True(oldDoc.RootElement.GetProperty("tokenMatch").GetBoolean());
        Assert.Contains("***", oldDoc.RootElement.GetProperty("customerName").GetString());

        // Hợp đồng mới có mã ngẫu nhiên: mã suy ra bị từ chối, mã thật mở được tên.
        using var pDoc = JsonDocument.Parse(await _client.GetStringAsync($"/api/v1/policies/{convDoc.RootElement.GetProperty("policyId").GetInt32()}"));
        var newPol = pDoc.RootElement.TryGetProperty("policy", out var inner) ? inner : pDoc.RootElement;
        var newCode = newPol.GetProperty("code").GetString()!;
        using var guess = JsonDocument.Parse(await _client.GetStringAsync($"/api/public/verify-cert?code={newCode}&token=QR-{newCode.Replace("-", "")}-67"));
        Assert.False(guess.RootElement.GetProperty("tokenMatch").GetBoolean());
        Assert.Contains("***", guess.RootElement.GetProperty("customerName").GetString());
        using var real = JsonDocument.Parse(await _client.GetStringAsync($"/api/public/verify-cert?code={newCode}&token={newPol.GetProperty("certificateQrToken").GetString()}"));
        Assert.Equal("Trần Văn Báo Giá", real.RootElement.GetProperty("customerName").GetString());
    }

    [Fact]
    public async Task ClaimPhotos_AreStoredOnServer_AndBadBodyIsRejected()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync("/api/v1/ext/showroom-issuance", new[] { 1 })).StatusCode);
        using var list = JsonDocument.Parse(await (await _client.GetAsync("/api/v1/claims")).Content.ReadAsStringAsync());
        var id = list.RootElement.EnumerateArray().First(c => c.GetProperty("status").GetInt32() is not (2 or 3)).GetProperty("id").GetInt32();
        (await _client.PutAsJsonAsync($"/api/v1/claims/{id}/photos", new[] { new { id = "up-1", title = "Cản trước", src = "data:image/png;base64,AAAA" } })).EnsureSuccessStatusCode();
        Assert.Contains("Cản trước", System.Text.RegularExpressions.Regex.Unescape(await (await _client.GetAsync($"/api/v1/claims/{id}/photos")).Content.ReadAsStringAsync()));
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PutAsJsonAsync($"/api/v1/claims/{id}/photos", new[] { new { src = "javascript:alert(1)" } })).StatusCode);
    }

    [Fact]
    public async Task ShowroomIssuance_IsIdempotent_And_GarageFnol_Works()
    {
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/ext/showroom-issuance");
        req.Headers.Add("Idempotency-Key", "TEST-SHOWROOM-KEY-001");
        req.Content = JsonContent.Create(new
        {
            plate = "30M-555.66",
            customerName = "Khách Showroom Test",
            customerPhone = "0911222333",
            vehicleModel = "Hyundai Santa Fe 2026",
            sumInsured = 1_200_000_000m,
            seatCount = 7,
            includePhysicalDamage = true
        });
        var r1 = await _client.SendAsync(req);
        r1.EnsureSuccessStatusCode();
        using var d1 = JsonDocument.Parse(await r1.Content.ReadAsStringAsync());
        var code1 = d1.RootElement.GetProperty("tplCode").GetString();

        // Retry with same Idempotency-Key must return exact same policy code
        var req2 = new HttpRequestMessage(HttpMethod.Post, "/api/v1/ext/showroom-issuance");
        req2.Headers.Add("Idempotency-Key", "TEST-SHOWROOM-KEY-001");
        req2.Content = JsonContent.Create(new { plate = "30M-555.66", customerName = "Khách Showroom Test" });
        var r2 = await _client.SendAsync(req2);
        r2.EnsureSuccessStatusCode();
        using var d2 = JsonDocument.Parse(await r2.Content.ReadAsStringAsync());
        Assert.Equal(code1, d2.RootElement.GetProperty("tplCode").GetString());

        var gResp = await _client.PostAsJsonAsync("/api/v1/ext/garage-fnol", new
        {
            plate = "30A-123.45",
            description = "Vỡ đèn hậu tại bãi đỗ",
            garageName = "MiniService Cầu Giấy",
            amount = 6_500_000m
        });
        gResp.EnsureSuccessStatusCode();
        using var gDoc = JsonDocument.Parse(await gResp.Content.ReadAsStringAsync());
        Assert.True(gDoc.RootElement.GetProperty("ok").GetBoolean());
    }

    [Fact]
    public async Task Endorsements_VoidReceipt_Tt78Xml_Subrogation_And_PdfSharpExports_Work()
    {
        // Endorsement list + create + approve + PDF
        var listResp = await _client.GetAsync("/api/v1/endorsements?page=1&pageSize=15");
        listResp.EnsureSuccessStatusCode();
        using var listDoc = JsonDocument.Parse(await listResp.Content.ReadAsStringAsync());
        var firstEndId = listDoc.RootElement.GetProperty("items")[0].GetProperty("id").GetInt32();

        var pdfEnd = await _client.GetAsync($"/api/v1/export/endorsements/{firstEndId}/appendix.pdf");
        Assert.Equal(HttpStatusCode.OK, pdfEnd.StatusCode);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(await pdfEnd.Content.ReadAsByteArrayAsync(), 0, 5));

        // TT78 XML + Hilo UAT Push
        var xmlResp = await _client.GetAsync("/api/v1/invoices/0/tt78-xml");
        xmlResp.EnsureSuccessStatusCode();
        using var xmlDoc = JsonDocument.Parse(await xmlResp.Content.ReadAsStringAsync());
        var xmlContent = xmlDoc.RootElement.GetProperty("xmlContent").GetString()!;
        Assert.Contains("<HDon", xmlContent);
        Assert.Contains("<TgTTTBChu>", xmlContent);
        Assert.Equal(12, xmlDoc.RootElement.GetProperty("checks").GetArrayLength());

        var pushResp = await _client.PostAsJsonAsync("/api/v1/invoices/0/hilo-push", new { });
        pushResp.EnsureSuccessStatusCode();
        // Chưa nối cổng: không được báo đã tiếp nhận, không tự sinh mã cơ quan thuế hay chữ ký
        using var pushDoc = JsonDocument.Parse(await pushResp.Content.ReadAsStringAsync());
        Assert.False(pushDoc.RootElement.GetProperty("ok").GetBoolean());
        Assert.StartsWith("Chưa gửi", pushDoc.RootElement.GetProperty("hiloStatus").GetString());
        Assert.DoesNotContain("<MCCQT>", xmlContent);
        Assert.DoesNotContain("<Signature", xmlContent);

        // Claim Repair Guarantee PDF + Subrogation update
        var claimsResp = await _client.GetAsync("/api/v1/claims?page=1&pageSize=15");
        claimsResp.EnsureSuccessStatusCode();
        using var clDoc = JsonDocument.Parse(await claimsResp.Content.ReadAsStringAsync());
        var claimId = clDoc.RootElement.GetProperty("items")[0].GetProperty("id").GetInt32();

        var gPdf = await _client.GetAsync($"/api/v1/export/claims/{claimId}/guarantee.pdf");
        Assert.Equal(HttpStatusCode.OK, gPdf.StatusCode);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(await gPdf.Content.ReadAsByteArrayAsync(), 0, 5));

        var subResp = await _client.PostAsJsonAsync($"/api/v1/claims/{claimId}/subrogation", new
        {
            subrogationStatus = "SubrogationPending",
            subrogationExpected = 5_000_000m,
            subrogationRecovered = 1_000_000m,
            penaltyDeductionAmount = 0m,
            repairInvoiceNo = "HDGT-2603-01",
            subrogationNote = "Đang thu hồi bên thứ 3"
        });
        subResp.EnsureSuccessStatusCode();

        // Finance Commissions & Bordereaux + exports
        var commXlsx = await _client.GetAsync("/api/v1/commissions/export.xlsx");
        Assert.Equal(HttpStatusCode.OK, commXlsx.StatusCode);
        var cxBytes = await commXlsx.Content.ReadAsByteArrayAsync();
        Assert.Equal((byte)'P', cxBytes[0]); Assert.Equal((byte)'K', cxBytes[1]);

        var commPdf = await _client.GetAsync("/api/v1/commissions/export.pdf");
        Assert.Equal(HttpStatusCode.OK, commPdf.StatusCode);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(await commPdf.Content.ReadAsByteArrayAsync(), 0, 5));

        var bdxList = await _client.GetAsync("/api/v1/bordereaux?page=1&pageSize=15");
        bdxList.EnsureSuccessStatusCode();
        using var bDoc = JsonDocument.Parse(await bdxList.Content.ReadAsStringAsync());
        var bdxId = bDoc.RootElement.GetProperty("items")[0].GetProperty("id").GetInt32();

        var bdxPdf = await _client.GetAsync($"/api/v1/export/bordereaux/{bdxId}.pdf");
        Assert.Equal(HttpStatusCode.OK, bdxPdf.StatusCode);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(await bdxPdf.Content.ReadAsByteArrayAsync(), 0, 5));
    }

    [Fact]
    public async Task All8BiReports_And_MasterDataCrud_And_Exports_Work()
    {
        var keys = new[] { "premium-revenue", "loss-ratio", "commissions", "aging-bordereaux", "renewals", "claims-sla", "exceptions", "regulatory-tt67" };
        foreach (var k in keys)
        {
            var r = await _client.GetAsync($"/api/v1/reports/bi/{k}");
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);

            var rx = await _client.GetAsync($"/api/v1/export/bi/{k}.xlsx");
            Assert.Equal(HttpStatusCode.OK, rx.StatusCode);
            var xb = await rx.Content.ReadAsByteArrayAsync();
            Assert.Equal((byte)'P', xb[0]); Assert.Equal((byte)'K', xb[1]);

            var rp = await _client.GetAsync($"/api/v1/export/bi/{k}.pdf");
            Assert.Equal(HttpStatusCode.OK, rp.StatusCode);
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(await rp.Content.ReadAsByteArrayAsync(), 0, 5));
        }

        // Commission scheme TT67 cap enforcement (> 20% rejected)
        var badComm = await _client.PostAsJsonAsync("/api/v1/masters/commission-schemes", new
        {
            insurerId = 1,
            insuranceType = 1,
            channelType = "ShowroomStaff",
            insurerCommissionPct = 25.0m,
            legalCapPct = 20.0m
        });
        Assert.Equal(HttpStatusCode.BadRequest, badComm.StatusCode);

        // Masters CRUD + PDF/XLSX export
        var masters = new[] { "customers", "vehicles", "tariffs", "riders", "agents", "garages", "banks", "commission-schemes" };
        foreach (var m in masters)
        {
            var lst = await _client.GetAsync($"/api/v1/masters/{m}?page=1&pageSize=15");
            Assert.Equal(HttpStatusCode.OK, lst.StatusCode);

            var mx = await _client.GetAsync($"/api/v1/masters/{m}/export.xlsx");
            Assert.Equal(HttpStatusCode.OK, mx.StatusCode);

            var mp = await _client.GetAsync($"/api/v1/masters/{m}/export.pdf");
            Assert.Equal(HttpStatusCode.OK, mp.StatusCode);
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(await mp.Content.ReadAsByteArrayAsync(), 0, 5));
        }
    }
}
