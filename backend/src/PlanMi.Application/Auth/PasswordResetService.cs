using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Common;
using PlanMi.Application.Emails;
using PlanMi.Domain.Entities;

namespace PlanMi.Application.Auth;

/// <summary>Şifre sıfırlama ve davet (ilk şifre belirleme) e-postaları. Hem kullanıcı hem süper admin kullanır.</summary>
public sealed class PasswordResetService(
    IAppDbContext db, IClock clock, INotificationSender sender, IOptions<AppOptions> app, ILogger<PasswordResetService> log,
    Notifications.IEmailUsage emailUsage)
{
    public static readonly TimeSpan ResetLifetime = TimeSpan.FromHours(1);
    public static readonly TimeSpan InvitationLifetime = TimeSpan.FromHours(72);

    /// <summary>Token üretir, kaydeder (SaveChanges dahil) ve e-postayı gönderir. E-posta hatası işlemi bozmaz, loglanır.</summary>
    /// <returns>E-posta başarıyla gönderildiyse true.</returns>
    public async Task<bool> IssueAsync(User user, bool isInvitation, Guid? initiatedBy, CancellationToken ct)
    {
        var raw = Security.NewToken();
        db.PasswordResetTokens.Add(new PasswordResetToken
        {
            UserId = user.Id,
            TokenHash = Security.Hash(raw),
            ExpiresAtUtc = clock.UtcNow.Add(isInvitation ? InvitationLifetime : ResetLifetime),
            InitiatedByUserId = initiatedBy,
        });
        await db.SaveChangesAsync(ct);

        var link = $"{app.Value.PublicWebUrl.TrimEnd('/')}/reset-password?token={Uri.EscapeDataString(raw)}";
        try
        {
            await sender.SendAsync(EmailTemplates.PasswordReset(user.Email, user.FullName, link, user.PreferredLanguage, isInvitation), ct);
            await emailUsage.RecordSentAsync(ct);
            return true;
        }
        catch (Exception ex)
        {
            log.LogError("Password reset/invitation email could not be sent to user {UserId}: {Error}", user.Id, SafeLog.Describe(ex));
            return false;
        }
    }
}
