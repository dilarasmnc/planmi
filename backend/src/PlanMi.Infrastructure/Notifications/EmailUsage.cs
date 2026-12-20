using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Notifications;
using PlanMi.Domain.Entities;
using PlanMi.Infrastructure.Persistence;

namespace PlanMi.Infrastructure.Notifications;

/// <summary>
/// Günlük gönderim sayacı. Kendi kapsamında ayrı DbContext kullanır: isteğin bekleyen değişikliklerini yanlışlıkla kaydetmez.
/// Sayaç yalnızca sınır kontrolü içindir (yaklaşık olması yeterli); yarış durumunda satır yeniden okunup artırılır.
/// </summary>
public sealed class EmailUsage(IServiceScopeFactory scopes, IClock clock) : IEmailUsage
{
    public async Task RecordSentAsync(CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(clock.UtcNow);
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (await db.EmailDailyUsages.Where(x => x.DateUtc == today).ExecuteUpdateAsync(u => u.SetProperty(x => x.Count, x => x.Count + 1), ct) > 0)
                return;
            try
            {
                db.EmailDailyUsages.Add(new EmailDailyUsage { DateUtc = today, Count = 1 });
                await db.SaveChangesAsync(ct);
                return;
            }
            catch (DbUpdateException) { db.ChangeTracker.Clear(); } // aynı anda başka gönderim satırı ekledi: güncellemeyi tekrar dene
        }
    }

    public async Task<int> SentTodayAsync(DateTime nowUtc, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(nowUtc);
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.EmailDailyUsages.AsNoTracking().Where(x => x.DateUtc == today).Select(x => x.Count).FirstOrDefaultAsync(ct);
    }
}
