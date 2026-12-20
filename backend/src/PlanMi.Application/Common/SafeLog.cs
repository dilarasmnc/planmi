namespace PlanMi.Application.Common;

/// <summary>
/// Kişisel veri içerebilecek hataları loglamak için. E-posta kütüphanelerinin mesajları alıcı adresini, SMTP yanıtını
/// veya sunucu ayrıntısını içerebilir; log'a yalnızca hata türü (ve varsa iç hatanın türü) yazılır, mesaj yazılmaz.
/// </summary>
public static class SafeLog
{
    public static string Describe(Exception ex) =>
        ex.InnerException is null ? ex.GetType().Name : $"{ex.GetType().Name} ← {ex.InnerException.GetType().Name}";
}
