using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using MiniInsurance.Data;
using MiniInsurance.Models;
using MiniInsurance.Services;
using Serilog;
using VinaCore.Core;
using VinaCore.Core.Auth;
using VinaCore.Core.Copilot;

JwtSecurityTokenHandler.DefaultMapInboundClaims = false;
AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
FleetObs.ConfigureLogger("miniinsurance");
InsurancePdfWriter.EnsureFontResolver();

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseSerilog();
builder.WebHost.UseUrls($"http://0.0.0.0:{Environment.GetEnvironmentVariable("PORT") ?? "8080"}");

var conn = Environment.GetEnvironmentVariable("CONNECTION_STRING")
    ?? builder.Configuration.GetConnectionString("DefaultConnection") ?? "Data Source=miniinsurance.db";
builder.Services.AddDbContext<AppDbContext>(o =>
{
    if (DbUtil.IsPostgres(conn)) o.UseNpgsql(DbUtil.ToNpgsql(conn));
    else o.UseSqlite(conn);
});
builder.Services.AddScoped<ITenantContext, TenantContext>();
builder.Services.AddScoped<IInsuranceService, InsuranceService>();
builder.Services.AddScoped<IEnterpriseInsuranceService, EnterpriseInsuranceService>();
builder.Services.AddSingleton<IInsuranceExportService, InsuranceExportService>();
builder.Services.AddHostedService<PolicyExpiryHostedService>();
builder.Services.AddHttpClient();

var ssoAuthority = Environment.GetEnvironmentVariable("SSO_AUTHORITY") ?? "https://minisso-pw2f.onrender.com";
var ssoClientSecret = Environment.GetEnvironmentVariable("SSO_CLIENT_SECRET");
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.Authority = ssoAuthority;
    o.RequireHttpsMetadata = ssoAuthority.StartsWith("https");
    o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidIssuer = ssoAuthority,
        ValidateAudience = false,
        ValidateLifetime = true,
        NameClaimType = "name",
        RoleClaimType = "role"
    };
    o.Events = new JwtBearerEvents
    {
        OnMessageReceived = ctx =>
        {
            if (string.IsNullOrEmpty(ctx.Token) && ctx.Request.Cookies.TryGetValue("vc_access_token", out var cookieToken))
                ctx.Token = cookieToken;
            return Task.CompletedTask;
        }
    };
});
const string ApiKeyItem = "MiniInsurance.ApiKeyOrgId";
static bool IsAnonymousPath(PathString p) =>
    !p.StartsWithSegments("/api")
    || p.StartsWithSegments("/api/auth")
    || p.StartsWithSegments("/api/v1/auth")
    || p.StartsWithSegments("/api/v1/consent")
    || p.StartsWithSegments("/api/v1/copilot");
static bool IsHealthPath(PathString p) => p.StartsWithSegments("/health") || p.StartsWithSegments("/healthz");
bool IsAllowedOrigin(string origin)
{
    if (!Uri.TryCreate(origin, UriKind.Absolute, out var u)) return false;
    // Không app nào gọi chéo sang đây kèm cookie: chỉ nhận đúng host của app; localhost cho máy phát triển.
    if (u.Host is "localhost" or "127.0.0.1") return !builder.Environment.IsProduction();
    return u.Scheme == "https" && u.Host == "miniinsurance-n1vy.onrender.com";
}
var apiAccessPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
    .RequireAssertion(c =>
    {
        if (c.User.Identity?.IsAuthenticated == true) return true;
        var http = c.Resource switch
        {
            HttpContext h => h,
            Microsoft.AspNetCore.Mvc.Filters.AuthorizationFilterContext f => f.HttpContext,
            _ => null
        };
        if (http is null) return false;
        if (IsHealthPath(http.Request.Path) || IsAnonymousPath(http.Request.Path)) return true;
        return http.Items.ContainsKey(ApiKeyItem);
    })
    .Build();
builder.Services.AddAuthorization(o =>
{
    o.AddPolicy("ApiAccess", apiAccessPolicy);
    o.FallbackPolicy = apiAccessPolicy;
});
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .SetIsOriginAllowed(IsAllowedOrigin)
    .AllowAnyHeader()
    .AllowAnyMethod()
    .AllowCredentials()));
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<IVinaCopilotTool, CalculateInsurancePremiumTool>();
builder.Services.AddSingleton<IVinaCopilotTool, ListExpiringPolicies30dTool>();
builder.Services.AddSingleton<IVinaCopilotTool, CreatePolicyQuoteDraftTool>();
builder.Services.AddSingleton<IVinaCopilotTool, OpenFnolClaimDraftTool>();
builder.Services.AddVinaCorePlatform(opts =>
{
    opts.ConnectionString = conn;
    opts.SystemCode = "MiniInsurance";
    // Các POST này chỉ tính và xuất tệp, không ghi dữ liệu.
    opts.ReadOnlyPostPaths = ["/api/v1/export/table.xlsx", "/api/v1/export/table.pdf"];
    opts.Persona = new VinaCopilotPersona(
        BotName: "InsuranceCopilot",
        SystemCode: "MiniInsurance",
        RoleTitle: "Trợ lý Bảo hiểm · Tư vấn BH & Giám định viên",
        WelcomeMessage: "Xin chào! Tôi là InsuranceCopilot của MiniInsurance. Tôi có thể tính phí Vật chất & TNDS NĐ 67/2023, liệt kê đơn sắp tái tục 30 ngày, lập báo giá hoặc mở hồ sơ bồi thường FNOL.",
        SuggestedPrompts:
        [
            "Tính phí bảo hiểm vật chất xe 850 triệu có thủy kích",
            "Danh sách hợp đồng sắp hết hạn tái tục 30 ngày",
            "Tạo báo giá bảo hiểm cho anh Minh 0905111222 biển số 30K-668.88",
            "Mở hồ sơ bồi thường FNOL cho xe 30K-888.66"
        ],
        SystemInstruction: "Ưu tiên tính phí NĐ 67/2023, liệt kê tái tục 30 ngày, tạo báo giá hoặc mở hồ sơ FNOL (chỉ Giám định viên/Admin).");
    opts.ResolveActor = http =>
    {
        if (http.User.Identity?.IsAuthenticated == true)
        {
            return VinaCopilotEndpoints.DefaultResolveActor(http, null);
        }
        // Đường copilot mở cho khách, nên chưa đăng nhập thì không được nhận vai nghiệp vụ nào.
        return new CopilotActorContext(
            UserId: "guest",
            Email: null,
            FullName: "Khách truy cập",
            Roles: ["Guest"],
            IpAddress: http.Connection.RemoteIpAddress?.ToString());
    };
});
builder.Services.AddFleetObs();
builder.Services.AddControllers(o => o.Filters.Add(new Microsoft.AspNetCore.Mvc.Authorization.AuthorizeFilter(apiAccessPolicy)));

var app = builder.Build();
var fwdOpts = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost
};
fwdOpts.KnownNetworks.Clear();
fwdOpts.KnownProxies.Clear();
app.UseForwardedHeaders(fwdOpts);

var isPostgres = DbUtil.IsPostgres(conn);
var seedState = "pending";
string? seedError = null;
if (isPostgres)
{
    app.Lifetime.ApplicationStarted.Register(() =>
    {
        _ = Task.Run(async () =>
        {
            seedState = "running";
            for (var attempt = 1; attempt <= 4; attempt++)
            {
                try
                {
                    await using var startupLock = await VinaCore.Core.Data.VinaSafeMigrator.LockStartupAsync(conn, "miniinsurance");
                    using var scope = app.Services.CreateScope();
                    await Seeder.SeedAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>());
                    seedState = "ok";
                    seedError = null;
                    Log.Information("MiniInsurance Postgres seed completed on attempt {Attempt}", attempt);
                    break;
                }
                catch (Exception ex)
                {
                    var inner = ex.InnerException ?? ex;
                    seedState = $"error_attempt_{attempt}";
                    seedError = inner is Npgsql.PostgresException pg
                        ? $"PG {pg.SqlState} table={pg.TableName} col={pg.ColumnName} constraint={pg.ConstraintName}: {pg.MessageText}"
                        : $"{inner.GetType().Name}: {(inner.Message.Length > 180 ? inner.Message[..180] : inner.Message)}";
                    Log.Error(ex, "MiniInsurance Postgres seed failed (attempt {Attempt}/4)", attempt);
                    if (attempt < 4) await Task.Delay(TimeSpan.FromSeconds(attempt * 3));
                }
            }
        });
    });
}
else
{
    using var scope = app.Services.CreateScope();
    await Seeder.SeedAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    seedState = "ok";
}

app.UseFleetObs();
FleetObs.ReportLicense(Environment.GetEnvironmentVariable("SSO_AUTHORITY") ?? "https://minisso-pw2f.onrender.com", "miniinsurance");

app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.StartsWithSegments("/healthz") || ctx.Request.Path.StartsWithSegments("/favicon.ico"))
    {
        await next();
        return;
    }
    var headerKey = ctx.Request.Headers["X-Api-Key"].FirstOrDefault();
    var key = headerKey;
    if (string.IsNullOrWhiteSpace(key)) ctx.Request.Cookies.TryGetValue(TenantContext.CookieName, out key);
    if (!string.IsNullOrWhiteSpace(key))
    {
        using var lookup = app.Services.CreateScope();
        var ldb = lookup.ServiceProvider.GetRequiredService<AppDbContext>();
        var org = await ldb.Orgs.FirstOrDefaultAsync(o => o.ApiKey == key && o.IsActive);
        if (org != null)
        {
            ctx.RequestServices.GetRequiredService<ITenantContext>().OrgId = org.Id;
            // Chỉ header X-Api-Key hợp lệ mới được coi là xác thực (cookie chỉ chọn tenant).
            // Khóa mặc định nằm trong mã nguồn nên không được coi là xác thực ở Production.
            if (!string.IsNullOrWhiteSpace(headerKey) && !(app.Environment.IsProduction() && key == TenantContext.DefaultApiKey))
                ctx.Items[ApiKeyItem] = org.Id;
        }
    }
    await next();
});

app.UseDefaultFiles();
app.UseStaticFiles();
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.Use(AccountGate.InvokeAsync);
app.Use(MiniInsurance.Services.SessionTenant.InvokeAsync);
app.MapGet("/healthz", () => "ok");
app.MapGet("/health", () => "ok");
app.MapGet("/favicon.ico", () =>
{
    const string svg = "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 32 32'><rect width='32' height='32' rx='8' fill='#0f766e'/><text x='16' y='21' text-anchor='middle' fill='white' font-family='sans-serif' font-size='13' font-weight='800'>MI</text></svg>";
    return Results.Content(svg, "image/svg+xml");
});
app.MapGet("/api/seed-status", () => Results.Ok(new { app = "miniinsurance", provider = isPostgres ? "postgres" : "sqlite", seedState, seedError }));

// API tra cứu bảo hiểm theo biển số (MiniShowroom/MiniService kiểm tra xe còn hạn BH)
app.MapGet("/api/policy", async (string plate, IInsuranceService svc) =>
{
    var list = await svc.GetPoliciesByPlateAsync(plate);
    var p = list.FirstOrDefault();
    if (p == null) return Results.NotFound(new { plate, insured = false });
    return Results.Ok(new
    {
        plate = p.VehiclePlate, p.Code, insurer = p.Insurer.Name, type = Ui.Type(p.Type),
        status = Ui.Status(p.Status).text, sumInsured = p.SumInsured, endDate = p.EndDate.ToString("yyyy-MM-dd"),
        insured = p.Status == PolicyStatus.Active, daysToExpiry = p.DaysToExpiry,
        lienholderBank = p.LienholderBank,
        allPolicies = list.Select(x => new { x.Id, x.Code, type = Ui.Type(x.Type), status = Ui.Status(x.Status).text, x.EndDate, x.SumInsured })
    });
});

// API tích hợp: MiniShowroom giao xe → tự lập bảo hiểm TNDS bắt buộc theo chuẩn NĐ 67/2023 cho xe mới (chọn hãng IsDefault).
app.MapPost("/api/ext/auto-policy", async (AutoPolicyDto dto, IInsuranceService svc) =>
{
    var insurers = await svc.InsurersAsync(isActive: true);
    if (insurers.Count == 0) insurers = await svc.InsurersAsync();
    if (insurers.Count == 0) return Results.BadRequest(new { error = "Chưa có công ty bảo hiểm." });
    if (string.IsNullOrWhiteSpace(dto.Plate)) return Results.BadRequest(new { error = "Cần biển số." });

    var chosenInsurer = insurers.FirstOrDefault(i => i.IsDefault) ?? insurers[0];
    var seats = dto.SeatCount > 0 ? dto.SeatCount : 5;
    var calc = svc.CalculatePremium(InsuranceType.CompulsoryTPL, dto.SumInsured, DateTime.Today.Year, 12, seats, dto.IsCommercial);
    var sum = calc.SumInsured;

    var id = await svc.CreatePolicyAsync(new Policy
    {
        CustomerName = dto.CustomerName ?? "Khách mua xe",
        CustomerPhone = dto.CustomerPhone,
        VehiclePlate = dto.Plate.Trim(),
        VehicleModel = dto.VehicleModel,
        InsurerId = chosenInsurer.Id,
        Type = InsuranceType.CompulsoryTPL,
        SeatCount = seats,
        IsCommercialUse = dto.IsCommercial,
        SumInsured = sum,
        Premium = calc.Premium,
        StartDate = DateTime.Today,
        EndDate = DateTime.Today.AddYears(1),
        ProductCategory = "Motor"
    });
    // TNDS bắt buộc đạt Auto-UW tường minh theo NĐ 67/2023 và đóng đủ phí khi giao xe mới.
    await svc.UnderwriteAsync(id, true, "Auto-UW TNDS (NĐ 67/2023)", "TNDS bắt buộc xe mới từ Showroom");
    await svc.AddReceiptAsync(id, calc.Premium, "Tiền mặt");
    var p = await svc.GetPolicyAsync(id);
    return Results.Ok(new { policyId = id, code = p!.Code, insurer = chosenInsurer.Name, premium = p.Premium, status = Ui.Status(p.Status).text });
});

// API tích hợp: MiniService lập yêu cầu bồi thường cho xe còn bảo hiểm (sửa sau tai nạn).
app.MapPost("/api/ext/claim", async (ExtClaimDto dto, IInsuranceService svc) =>
{
    if (string.IsNullOrWhiteSpace(dto.Plate)) return Results.BadRequest(new { error = "Cần biển số." });
    var policies = await svc.GetPoliciesByPlateAsync(dto.Plate);
    var p = policies.FirstOrDefault(x => x.Status == PolicyStatus.Active) ?? policies.FirstOrDefault();
    if (p == null) return Results.NotFound(new { error = "Xe chưa có hợp đồng bảo hiểm." });
    if (p.Status != PolicyStatus.Active) return Results.BadRequest(new { error = "Hợp đồng chưa/không còn hiệu lực.", status = Ui.Status(p.Status).text });
    if (dto.Amount <= 0) return Results.BadRequest(new { error = "Số tiền yêu cầu phải > 0." });
    var incident = DateTime.TryParse(dto.IncidentDate, out var d) ? d : DateTime.Today;
    try
    {
        var id = await svc.FileClaimAsync(p.Id, incident, dto.Description ?? "Sửa chữa sau va chạm", dto.Amount, "MiniService");
        var c = (await svc.GetPolicyAsync(p.Id))!.Claims.First(x => x.Id == id);
        return Results.Ok(new { claimId = id, code = c.Code, policyCode = p.Code, status = Ui.Claim(c.Status).text, amount = c.ClaimAmount });
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

// Import công ty bảo hiểm thật (Dedupe theo Code).
app.MapPost("/api/import/insurers", async (List<ImportInsurerDto> rows, AppDbContext db) =>
{
    if (rows is null || rows.Count == 0) return Results.BadRequest(new { error = "Không có dữ liệu import." });
    int added = 0, skipped = 0;
    foreach (var r in rows)
    {
        if (string.IsNullOrWhiteSpace(r.InsCompanyCode) || string.IsNullOrWhiteSpace(r.InsCompanyName)) { skipped++; continue; }
        var code = r.InsCompanyCode.Trim().ToUpperInvariant();
        if (await db.Insurers.AnyAsync(i => i.Code == code)) { skipped++; continue; }
        db.Insurers.Add(new Insurer { Code = code, Name = r.InsCompanyName.Trim(), IsActive = true });
        added++;
    }
    await db.SaveChangesAsync();
    return Results.Ok(new { added, skipped, total = rows.Count });
});

app.MapPost("/api/orgs/register", async (RegisterOrgDto dto, AppDbContext db) =>
{
    if (string.IsNullOrWhiteSpace(dto.Name)) return Results.BadRequest(new { error = "Cần Name." });
    var org = new Org
    {
        Name = dto.Name.Trim(),
        Code = string.IsNullOrWhiteSpace(dto.Code) ? $"ORG-{DateTime.Now:yyMMddHHmm}" : dto.Code.Trim().ToUpperInvariant(),
        TaxCode = dto.TaxCode?.Trim(),
        Address = dto.Address?.Trim(),
        ApiKey = "ins_" + Guid.NewGuid().ToString("N"),
        IsActive = true
    };
    if (dto.ClaimApprovalLimitL1 is > 0) org.ClaimApprovalLimitL1 = dto.ClaimApprovalLimitL1.Value;
    if (dto.AutoUwMaxSumInsured is > 0) org.AutoUwMaxSumInsured = dto.AutoUwMaxSumInsured.Value;
    if (dto.RenewalLeadDays is > 0) org.RenewalLeadDays = dto.RenewalLeadDays.Value;
    db.Orgs.Add(org);
    await db.SaveChangesAsync();
    return Results.Ok(new { orgId = org.Id, apiKey = org.ApiKey, name = org.Name, code = org.Code });
});

app.MapVinaSsoAuthEndpoints(o =>
{
    o.Authority = ssoAuthority;
    if (!string.IsNullOrWhiteSpace(ssoClientSecret)) o.LegacyPasswordClientSecret = ssoClientSecret;
});
app.MapControllers();
app.UseVinaCorePlatform();
app.MapFallbackToFile("index.html");
app.Run();

record RegisterOrgDto(string Name, string? Code = null, string? TaxCode = null, string? Address = null, decimal? ClaimApprovalLimitL1 = null, decimal? AutoUwMaxSumInsured = null, int? RenewalLeadDays = null);
record ImportInsurerDto(string? InsCompanyCode, string? InsCompanyName);
record AutoPolicyDto(string Plate, string? VehicleModel, string? CustomerName, string? CustomerPhone, decimal SumInsured, int SeatCount = 5, bool IsCommercial = false);
record ExtClaimDto(string Plate, decimal Amount, string? Description, string? IncidentDate);

public partial class Program { }
