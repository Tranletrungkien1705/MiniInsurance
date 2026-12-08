using Microsoft.EntityFrameworkCore;
using MiniInsurance.Data;
using MiniInsurance.Models;
using Serilog;

namespace MiniInsurance.Services;

/// <summary>Worker nền quét hợp đồng hết hạn hàng ngày (tách khỏi HTTP GET).</summary>
public sealed class PolicyExpiryHostedService(IServiceScopeFactory scopeFactory) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Chờ app khởi động và seed xong trước lần quét đầu
        try { await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken); }
        catch (OperationCanceledException) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var today = DateTime.Today;
                var stale = await db.Policies.IgnoreQueryFilters()
                    .Where(p => p.Status == PolicyStatus.Active && p.EndDate < today)
                    .ToListAsync(stoppingToken);
                if (stale.Count > 0)
                {
                    foreach (var p in stale) p.Status = PolicyStatus.Expired;
                    await db.SaveChangesAsync(stoppingToken);
                    Log.Information("PolicyExpiryHostedService swept {Count} expired policies", stale.Count);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Log.Warning("PolicyExpiryHostedService sweep skipped/failed: {Msg}", ex.Message);
            }

            try { await Task.Delay(TimeSpan.FromHours(24), stoppingToken); }
            catch (OperationCanceledException) { return; }
        }
    }
}
