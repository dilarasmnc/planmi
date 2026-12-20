namespace PlanMi.Application.Ai;

/// <summary>
/// Dış AI çağrısı kotası (tedavi önerisinde IP, içerik asistanında `content:{klinik}` anahtarıyla). Uç noktanın kendisini değil yalnızca AI çağrısını sınırlar: kota dolsa da yerel acil
/// belirti kontrolü çalışır ve hasta elle seçime düşer.
/// </summary>
public interface IAiQuota
{
    bool TryAcquire(string? partitionKey);
}
