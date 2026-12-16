namespace PlanMi.Domain.Common;

/// <summary>Tüm entity'lerin temeli. Guid PK, sağlayıcıdan bağımsız ve tahmin edilemez.</summary>
public abstract class Entity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime CreatedAtUtc { get; set; }
}

/// <summary>Bir kliniğe ait veri. EF global query filter ile otomatik tenant izolasyonu sağlanır.</summary>
public interface IClinicScoped
{
    Guid ClinicId { get; set; }
}
