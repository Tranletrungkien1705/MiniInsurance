using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiniInsurance.Services;
using Xunit;

namespace MiniInsurance.Tests;

/// <summary>Tài khoản chưa gán tổ chức, vai máy, vai lạ bị chặn; vai đang dùng và trang công khai giữ nguyên.</summary>
[Collection("MiniInsuranceWeb")] // các factory cùng đặt CONNECTION_STRING nên phải chạy lần lượt
public class AccountGateTests
{
    private sealed class HeaderAuth(IOptionsMonitor<AuthenticationSchemeOptions> o, ILoggerFactory l, UrlEncoder e) : AuthenticationHandler<AuthenticationSchemeOptions>(o, l, e)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue("X-Gate", out var raw)) return Task.FromResult(AuthenticateResult.NoResult());
            var part = raw.ToString().Split('|');
            var claims = new List<Claim> { new("sub", "gate"), new("name", "gate"), new("email", "gate@example.invalid") };
            if (part[0] != "") claims.Add(new("role", Uri.UnescapeDataString(part[0])));
            if (part[1] != "") claims.Add(new("tenant", part[1]));
            return Task.FromResult(AuthenticateResult.Success(new(new(new ClaimsIdentity(claims, "Gate", "name", "role")), "Gate")));
        }
    }

    [Fact]
    public async Task OnlyKnownRolesWithAnOrg_ReachInternalApi_AndPublicPagesStayOpen()
    {
        using var root = new MiniInsuranceWebFactory(); // phải hủy cả factory gốc để trả lại CONNECTION_STRING
        using var app = root.WithWebHostBuilder(b =>
        {
            b.ConfigureTestServices(s => s.AddAuthentication(o => o.DefaultScheme = o.DefaultAuthenticateScheme = o.DefaultChallengeScheme = "Gate")
                .AddScheme<AuthenticationSchemeOptions, HeaderAuth>("Gate", _ => { }));
        });
        using var http = app.CreateClient();
        async Task<HttpResponseMessage> Call(string? who, string path, string? body = null)
        {
            using var req = new HttpRequestMessage(body is null ? HttpMethod.Get : HttpMethod.Post, path);
            if (who is not null) req.Headers.Add("X-Gate", who);
            if (body is not null) req.Content = new StringContent(body, Encoding.UTF8, "application/json");
            return await http.SendAsync(req);
        }
        const string read = "/api/v1/dashboard", write = "/api/v1/masters/customers", open = "/api/public/verify-cert?no=ZZTEST", body = "{\"code\":\"ZZTEST-C1\",\"fullName\":\"Khách thử\",\"phone\":\"0900000001\"}";

        var guestOpen = (await Call(null, open)).StatusCode;
        Assert.Equal(HttpStatusCode.Unauthorized, (await Call(null, read)).StatusCode);
        foreach (var who in new[] { "User|CHUA-GAN", "Admin|chua-gan", "service|", "VaiLa|ACME", "|ACME" })
        {
            foreach (var res in new[] { await Call(who, read), await Call(who, write, body) })
            {
                Assert.True(res.StatusCode == HttpStatusCode.Forbidden, $"{who}: {res.StatusCode}");
                Assert.Contains("nhờ quản trị cấp quyền", System.Text.RegularExpressions.Regex.Unescape(await res.Content.ReadAsStringAsync()));
            }
            Assert.Equal(guestOpen, (await Call(who, open)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await Call(who, "/healthz")).StatusCode);
        }
        foreach (var who in new[] { "User|VinaCore", "Sales|VinaCore", "Dealer|VinaCore", "User|", "Sales,VaiLa|", "t%C6%B0%20v%E1%BA%A5n%20bh|" })
            Assert.True((await Call(who, read)) is { StatusCode: HttpStatusCode.OK }, who);
        var saved = await Call("User|VinaCore", write, body);
        Assert.True(saved.IsSuccessStatusCode, $"{saved.StatusCode} {await saved.Content.ReadAsStringAsync()}");
    }

    [Fact]
    public void Guest_IsNotTheGatesBusiness() => Assert.False(AccountGate.IsBlocked(new ClaimsPrincipal(new ClaimsIdentity())));
}
