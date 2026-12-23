using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiniInsurance.Data;
using Xunit;

namespace MiniInsurance.Tests;

public sealed class InsuranceRoleAuthHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "InsuranceRoleTest";
    public const string HeaderName = "X-Test-Roles";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(HeaderName, out var rawRoles) || string.IsNullOrWhiteSpace(rawRoles))
            return Task.FromResult(AuthenticateResult.NoResult());

        var roles = rawRoles.ToString().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var claims = new List<Claim>
        {
            new("sub", $"ins-{string.Join("-", roles)}"),
            new("name", "Insurance Operator"),
            new("email", "operator@miniinsurance.vn")
        };
        foreach (var r in roles) claims.Add(new Claim("role", r));

        var identity = new ClaimsIdentity(claims, SchemeName, "name", "role");
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }
}

[Collection("MiniInsuranceWeb")]
public sealed class PlatformCopilotAndConsentTests
{
    private readonly MiniInsuranceWebFactory _factory;

    public PlatformCopilotAndConsentTests(MiniInsuranceWebFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Orgs_NonAdmin_CannotSeeKeysNorSwitchEditOrDelete()
    {
        using var staff = CreateRoleClient("Tư vấn BH");
        var orgs = await staff.GetFromJsonAsync<JsonElement>("/api/v1/orgs");
        Assert.All(orgs.EnumerateArray(), o => Assert.Equal(JsonValueKind.Null, o.GetProperty("apiKey").ValueKind));
        var id = orgs[0].GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PostAsJsonAsync("/api/v1/orgs/switch", new { orgId = id })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PutAsJsonAsync($"/api/v1/orgs/{id}", new { name = "Đổi trộm", isActive = false })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.DeleteAsync($"/api/v1/orgs/{id}")).StatusCode);

        using var admin = CreateRoleClient("Admin");
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync("/api/v1/orgs/switch", new { orgId = id })).StatusCode);
    }

    private HttpClient CreateRoleClient(params string[] roles)
    {
        var customFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureTestServices(services =>
            {
                services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = InsuranceRoleAuthHandler.SchemeName;
                    options.DefaultChallengeScheme = InsuranceRoleAuthHandler.SchemeName;
                    options.DefaultScheme = InsuranceRoleAuthHandler.SchemeName;
                }).AddScheme<AuthenticationSchemeOptions, InsuranceRoleAuthHandler>(InsuranceRoleAuthHandler.SchemeName, _ => { });
            });
        });
        var client = customFactory.CreateClient();
        if (roles.Length > 0)
        {
            client.DefaultRequestHeaders.Add(InsuranceRoleAuthHandler.HeaderName, string.Join(",", roles));
        }
        return client;
    }

    [Fact]
    public async Task ConsentEndpoints_EnforceTier1_AndPersist()
    {
        using var client = CreateRoleClient("Tư vấn BH");

        var policyResp = await client.GetAsync("/api/v1/consent/policy");
        Assert.Equal(HttpStatusCode.OK, policyResp.StatusCode);

        var badResp = await client.PostAsJsonAsync("/api/v1/consent/accept", new
        {
            email = "operator@miniinsurance.vn",
            fullName = "Tư vấn Bảo hiểm",
            consentProfileAndLogin = false
        });
        Assert.Equal(HttpStatusCode.BadRequest, badResp.StatusCode);

        var okResp = await client.PostAsJsonAsync("/api/v1/consent/accept", new
        {
            email = "operator@miniinsurance.vn",
            fullName = "Tư vấn Bảo hiểm",
            role = "Tư vấn BH",
            systemCode = "MiniInsurance",
            consentProfileAndLogin = true,
            consentPreferencesAndAiHistory = true
        });
        Assert.Equal(HttpStatusCode.OK, okResp.StatusCode);
        Assert.Contains("2026.1", await okResp.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task InsuranceCopilot_EnforcesRbac_ReadOnlyTools_AndConfirmBeforeWriteFnol()
    {
        using var advisorClient = CreateRoleClient("Tư vấn BH");
        using var surveyorClient = CreateRoleClient("Giám định viên");

        // 1. Meta & Premium calculation + Expiring 30d
        var metaResp = await advisorClient.GetAsync("/api/v1/copilot/meta");
        Assert.Equal(HttpStatusCode.OK, metaResp.StatusCode);
        var meta = await metaResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("InsuranceCopilot", meta.GetProperty("persona").GetProperty("botName").GetString());

        var calcResp = await advisorClient.PostAsJsonAsync("/api/v1/copilot/chat", new { message = "Tính phí bảo hiểm vật chất xe 850 triệu có thủy kích" });
        Assert.Equal(HttpStatusCode.OK, calcResp.StatusCode);
        var calcJson = await calcResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("calculate_insurance_premium", calcJson.GetProperty("toolExecuted").GetString());

        var renewResp = await advisorClient.PostAsJsonAsync("/api/v1/copilot/chat", new { message = "Danh sách hợp đồng sắp hết hạn tái tục 30 ngày" });
        Assert.Equal(HttpStatusCode.OK, renewResp.StatusCode);
        var renewJson = await renewResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("list_expiring_policies_30d", renewJson.GetProperty("toolExecuted").GetString());

        // 2. RBAC blocks Tư vấn BH from opening FNOL claim, while Giám định viên succeeds with Confirm Card
        var deniedFnol = await advisorClient.PostAsJsonAsync("/api/v1/copilot/chat", new { message = "Mở hồ sơ bồi thường FNOL cho xe va chạm" });
        Assert.Equal(HttpStatusCode.Forbidden, deniedFnol.StatusCode);

        int claimsBefore;
        using (var scope = _factory.Services.CreateScope())
        {
            claimsBefore = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Claims.IgnoreQueryFilters().CountAsync();
        }

        var draftFnol = await surveyorClient.PostAsJsonAsync("/api/v1/copilot/chat", new { message = "Mở hồ sơ bồi thường FNOL va chạm 15 triệu" });
        Assert.Equal(HttpStatusCode.OK, draftFnol.StatusCode);
        var draftJson = await draftFnol.Content.ReadFromJsonAsync<JsonElement>();
        var actionId = draftJson.GetProperty("pendingAction").GetProperty("actionId").GetString()!;

        using (var scope = _factory.Services.CreateScope())
        {
            Assert.Equal(claimsBefore, await scope.ServiceProvider.GetRequiredService<AppDbContext>().Claims.IgnoreQueryFilters().CountAsync());
        }

        var confResp = await surveyorClient.PostAsync($"/api/v1/copilot/confirm/{actionId}", null);
        Assert.Equal(HttpStatusCode.OK, confResp.StatusCode);
        var confJson = await confResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("open_fnol_claim_draft", confJson.GetProperty("toolExecuted").GetString());
        Assert.StartsWith("BT", confJson.GetProperty("entityCode").GetString());

        using (var scope = _factory.Services.CreateScope())
        {
            Assert.Equal(claimsBefore + 1, await scope.ServiceProvider.GetRequiredService<AppDbContext>().Claims.IgnoreQueryFilters().CountAsync());
        }
    }

    [Fact]
    public async Task Copilot_KhachChuaDangNhap_KhongDocKhongGhiDuocGi()
    {
        using var guest = CreateRoleClient();
        using var staff = CreateRoleClient("Giám định viên");
        var meta = await guest.GetFromJsonAsync<JsonElement>("/api/v1/copilot/meta");
        Assert.False(meta.GetProperty("authenticated").GetBoolean());
        Assert.Empty(meta.GetProperty("allowedTools").EnumerateArray());
        foreach (var message in new[] { "Danh sách hợp đồng sắp hết hạn tái tục 30 ngày", "Tính phí bảo hiểm vật chất xe 850 triệu có thủy kích", "Mở hồ sơ bồi thường FNOL va chạm 15 triệu" })
        {
            var resp = await guest.PostAsJsonAsync("/api/v1/copilot/chat", new { message, role = "Admin" });
            Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
            var body = await resp.Content.ReadFromJsonAsync<JsonElement>();
            foreach (var field in new[] { "toolExecuted", "table", "pendingAction", "entityCode" })
                Assert.True(!body.TryGetProperty(field, out var value) || value.ValueKind == JsonValueKind.Null, $"{message}: {field}");
        }
        foreach (var path in new[] { "apis", "history", "audit" })
            Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync($"/api/v1/copilot/{path}")).StatusCode);

        // Khách không xác nhận hay hủy hộ được thẻ của người đúng vai; người đó vẫn dùng bình thường.
        var draft = await staff.PostAsJsonAsync("/api/v1/copilot/chat", new { message = "Mở hồ sơ bồi thường FNOL va chạm 15 triệu" });
        Assert.Equal(HttpStatusCode.OK, draft.StatusCode);
        var id = (await draft.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("pendingAction").GetProperty("actionId").GetString();
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.PostAsync($"/api/v1/copilot/confirm/{id}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.PostAsync($"/api/v1/copilot/cancel/{id}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await staff.PostAsync($"/api/v1/copilot/cancel/{id}", null)).StatusCode);
    }
}
