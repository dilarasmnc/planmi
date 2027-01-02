using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace PlanMi.IntegrationTests;

/// <summary>Randevu: çakışma, mesai dışı onayı, eşzamanlılık, durumlar, yetki ve tenant izolasyonu.</summary>
[Collection(ApiCollection.Name)]
public class AppointmentTests(PlanMiFactory f)
{
    private readonly TestApi _api = new(f);

    /// <summary>En az 14 gün sonraki pazartesi (klinik saati İstanbul, +03:00).</summary>
    private static readonly DateOnly Monday = NextMonday();
    private static DateOnly NextMonday()
    {
        var d = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(14);
        while (d.DayOfWeek != DayOfWeek.Monday) d = d.AddDays(1);
        return d;
    }
    private static string At(string hhmm, int addDays = 0) => $"{Monday.AddDays(addDays):yyyy-MM-dd}T{hhmm}:00+03:00";

    private sealed record Clinic(HttpClient Admin, Guid DentistA, Guid DentistB, Guid Unit, Guid Exam, string AdminEmail, string Password);

    /// <summary>İki hekim (hafta içi 09–18, 12:30–13:30 mola), tek ünite, 30 dk "Muayene".</summary>
    private async Task<Clinic> Setup()
    {
        var (_, email, pw) = await _api.CreateClinicWithAdmin();
        var admin = await _api.As(email, pw);
        var a = await CreateDentist(admin, "Dt. A");
        var b = await CreateDentist(admin, "Dt. B");
        var unit = (await (await admin.GetAsync("/api/v1/clinic/units")).ReadAs<JsonElement>())[0].GetProperty("id").GetGuid();
        var exam = (await (await admin.GetAsync("/api/v1/clinic/treatment-types")).ReadAs<JsonElement>()).EnumerateArray()
            .First(t => t.GetProperty("name").GetProperty("tr").GetString() == "Muayene").GetProperty("id").GetGuid();
        return new Clinic(admin, a, b, unit, exam, email, pw);
    }

    private static async Task<Guid> CreateDentist(HttpClient admin, string name, Guid? userId = null)
    {
        var res = await admin.PostJson("/api/v1/clinic/dentists", new
        {
            userId, fullName = name, isBookableOnline = true, isVisibleOnPage = true, displayOrder = 0, isActive = true,
        });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var id = (await res.ReadAs<JsonElement>()).GetProperty("id").GetGuid();
        var week = Enumerable.Range(1, 5).Select(d => new
        {
            dayOfWeek = ((DayOfWeek)d).ToString(),
            working = new[] { new { start = "09:00:00", end = "18:00:00" } },
            breaks = new[] { new { start = "12:30:00", end = "13:30:00" } },
        }).ToArray();
        Assert.Equal(HttpStatusCode.OK, (await admin.PutJson($"/api/v1/clinic/dentists/{id}/schedule", week)).StatusCode);
        return id;
    }

    private static object Booking(Clinic c, Guid dentistId, string start, bool allowOutside = false, Guid? unitId = null,
        bool emergency = false, string patient = "Ayşe Yılmaz") => new
    {
        patient = new { fullName = patient, phone = "0532 000 00 00", email = "hasta@example.com", language = "Tr" },
        treatmentTypeId = c.Exam, dentistId, unitId, start, isEmergency = emergency, allowOutsideWorkingHours = allowOutside,
        source = "Phone", complaintText = "Sol alt dişte hassasiyet", informationNoticeConfirmed = true, explicitConsent = true,
    };

    private static async Task<JsonElement> Created(HttpResponseMessage res)
    {
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return await res.ReadAs<JsonElement>();
    }

    private static Guid IdOf(JsonElement detail) => detail.GetProperty("appointment").GetProperty("id").GetGuid();
    private static Guid VersionOf(JsonElement detail) => detail.GetProperty("appointment").GetProperty("version").GetGuid();

    [Fact]
    public async Task Double_booking_of_dentist_or_unit_is_never_allowed()
    {
        var c = await Setup();
        var first = await Created(await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistA, At("10:00"))));
        Assert.False(first.GetProperty("appointment").GetProperty("isOutsideWorkingHours").GetBoolean());
        Assert.Equal("Confirmed", first.GetProperty("appointment").GetProperty("status").GetString());

        // Aynı hekim, örtüşen saat — mesai dışı onayı da çift randevuyu açmaz.
        var res = await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistA, At("10:15"), allowOutside: true));
        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        Assert.Equal("appointment.dentistBusy", await res.ErrorCode());

        // Başka hekim, aynı saat, tek ünite dolu.
        res = await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistB, At("10:00"), allowOutside: true));
        Assert.Equal("appointment.noUnitAvailable", await res.ErrorCode());
        res = await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistB, At("10:00"), unitId: c.Unit));
        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        Assert.Equal("appointment.unitBusy", await res.ErrorCode());

        // Bitişik randevu (yarı açık aralık) kabul edilir.
        await Created(await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistB, At("10:30"))));

        // İkinci ünite eklenince B hekimi 10:00'a alınabilir.
        Assert.Equal(HttpStatusCode.OK, (await c.Admin.PostJson("/api/v1/clinic/units", new { name = "Ünite 2", isActive = true, displayOrder = 1 })).StatusCode);
        var second = await Created(await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistB, At("10:00"))));
        Assert.NotEqual(c.Unit, second.GetProperty("appointment").GetProperty("unitId").GetGuid());
    }

    [Fact]
    public async Task Concurrent_requests_for_the_same_slot_produce_exactly_one_appointment()
    {
        var c = await Setup();
        var clients = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => _api.As(c.AdminEmail, c.Password)));
        var results = await Task.WhenAll(clients.Select((cl, i) =>
            cl.PostJson("/api/v1/clinic/appointments", Booking(c, i % 2 == 0 ? c.DentistA : c.DentistB, At("11:00"), patient: $"Hasta {i}"))));
        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.All(results.Where(r => r.StatusCode != HttpStatusCode.Created), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));

        var list = await (await c.Admin.GetAsync($"/api/v1/clinic/appointments?from={Uri.EscapeDataString(At("00:00"))}&to={Uri.EscapeDataString(At("00:00", 1))}"))
            .ReadAs<JsonElement>();
        Assert.Equal(1, list.GetArrayLength());
    }

    [Fact]
    public async Task Outside_working_hours_requires_explicit_confirmation_and_is_recorded()
    {
        var c = await Setup();
        foreach (var t in new[] { "19:00", "12:45", "08:30" })
        {
            var res = await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistA, At(t)));
            Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
            Assert.Equal("appointment.outsideWorkingHours", await res.ErrorCode());
        }
        // Mesai bitişine taşan randevu da mesai dışıdır.
        Assert.Equal("appointment.outsideWorkingHours",
            await (await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistA, At("17:45")))).ErrorCode());

        var a = await Created(await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistA, At("19:00"), allowOutside: true)));
        Assert.True(a.GetProperty("appointment").GetProperty("isOutsideWorkingHours").GetBoolean());
        var h = a.GetProperty("history")[0];
        Assert.Equal("Created", h.GetProperty("change").GetString());
        Assert.True(h.GetProperty("outsideWorkingHoursConfirmed").GetBoolean());
        Assert.Equal("Klinik Yönetici", h.GetProperty("changedByName").GetString());

        // Mesai dışında da çift randevu yok.
        var dup = await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistA, At("19:15"), allowOutside: true));
        Assert.Equal("appointment.dentistBusy", await dup.ErrorCode());

        // Onay bayrağı mesai içindeki randevuyu işaretlemez.
        var inside = await Created(await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistA, At("09:00"), allowOutside: true)));
        Assert.False(inside.GetProperty("appointment").GetProperty("isOutsideWorkingHours").GetBoolean());

        // Audit kaydı: kim, ne zaman.
        var sa = await _api.AsSuperAdmin();
        var logs = await (await sa.GetAsync($"/api/v1/admin/audit-logs?action=appointment.outsideWorkingHoursOverride&pageSize=100")).ReadAs<JsonElement>();
        Assert.Contains(logs.GetProperty("items").EnumerateArray(), l => l.GetProperty("entityId").GetString() == IdOf(a).ToString());
    }

    [Fact]
    public async Task Time_off_and_emergency_blocks_cannot_be_overridden_by_normal_booking()
    {
        var c = await Setup();
        Assert.Equal(HttpStatusCode.OK, (await c.Admin.PostJson("/api/v1/clinic/time-offs", new
        {
            dentistId = c.DentistA, start = At("14:00"), end = At("16:00"), type = "Leave",
        })).StatusCode);
        var res = await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistA, At("14:30"), allowOutside: true));
        Assert.Equal("appointment.dentistTimeOff", await res.ErrorCode());

        Assert.Equal(HttpStatusCode.OK, (await c.Admin.PostJson("/api/v1/clinic/reserved-blocks", new
        {
            dentistId = c.DentistB, start = At("09:00"), end = At("10:00"),
        })).StatusCode);
        res = await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistB, At("09:00")));
        Assert.Equal("appointment.reservedForEmergency", await res.ErrorCode());
        var emergency = await Created(await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistB, At("09:00"), emergency: true)));
        Assert.True(emergency.GetProperty("appointment").GetProperty("isEmergency").GetBoolean());

        // Mevcut randevunun üzerine acil blok tanımlanamaz.
        await Created(await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistA, At("11:00"))));
        var block = await c.Admin.PostJson("/api/v1/clinic/reserved-blocks", new { dentistId = c.DentistA, start = At("11:00"), end = At("12:00") });
        Assert.Equal(HttpStatusCode.Conflict, block.StatusCode);
        Assert.Equal("reservedBlock.appointmentConflict", await block.ErrorCode());
        // Ünite bağlı blok: üniteyi kullanan başka hekimin randevusuyla da çakışamaz.
        block = await c.Admin.PostJson("/api/v1/clinic/reserved-blocks", new { dentistId = c.DentistB, unitId = c.Unit, start = At("11:00"), end = At("11:30") });
        Assert.Equal("reservedBlock.appointmentConflict", await block.ErrorCode());

        // İzin, mevcut randevuyu iptal etmez; yanıtta etkilenen aktif randevu sayısı döner (arayüz uyarısı için).
        var leave = await (await c.Admin.PostJson("/api/v1/clinic/time-offs", new
        {
            dentistId = c.DentistA, start = At("10:30"), end = At("12:00"), type = "Leave",
        })).ReadAs<JsonElement>();
        Assert.Equal(1, leave.GetProperty("affectedAppointmentCount").GetInt32());
        var holiday = await (await c.Admin.PostJson("/api/v1/clinic/time-offs", new
        {
            start = At("08:00"), end = At("09:30"), type = "Holiday",
        })).ReadAs<JsonElement>();
        Assert.Equal(1, holiday.GetProperty("affectedAppointmentCount").GetInt32()); // hekim B'nin acil randevusu
    }

    [Fact]
    public async Task Availability_shows_only_free_slots_inside_working_hours()
    {
        var c = await Setup();
        await Created(await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistA, At("10:00"))));
        await Created(await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistA, At("19:00"), allowOutside: true)));

        var slots = await (await c.Admin.GetAsync($"/api/v1/clinic/availability?treatmentTypeId={c.Exam}&from={Monday:yyyy-MM-dd}&dentistId={c.DentistA}"))
            .ReadAs<JsonElement>();
        var starts = slots.EnumerateArray().Select(s => s.GetProperty("startUtc").GetDateTime().ToUniversalTime()).ToList();
        DateTime Utc(string hhmm) => DateTimeOffset.Parse(At(hhmm)).UtcDateTime;

        Assert.Contains(Utc("09:00"), starts);
        Assert.Contains(Utc("10:30"), starts);
        Assert.DoesNotContain(Utc("10:00"), starts);
        Assert.DoesNotContain(Utc("09:45"), starts);   // 10:00 randevusuyla örtüşür
        Assert.DoesNotContain(Utc("12:30"), starts);   // mola
        Assert.DoesNotContain(Utc("12:15"), starts);   // molaya taşar
        Assert.Contains(Utc("17:30"), starts);
        Assert.DoesNotContain(Utc("17:45"), starts);   // mesai bitişine taşar
        Assert.True(starts.All(s => s < Utc("18:00")));
    }

    [Fact]
    public async Task Move_uses_version_and_rechecks_conflicts()
    {
        var c = await Setup();
        var a = await Created(await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistA, At("09:00"))));
        await Created(await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistA, At("11:00"))));
        var id = IdOf(a);

        var res = await c.Admin.PostJson($"/api/v1/clinic/appointments/{id}/move", new { version = Guid.NewGuid(), start = At("14:00") });
        Assert.Equal("appointment.stale", await res.ErrorCode());

        res = await c.Admin.PostJson($"/api/v1/clinic/appointments/{id}/move", new { version = VersionOf(a), start = At("11:15") });
        Assert.Equal("appointment.dentistBusy", await res.ErrorCode());

        // Kendi eski saatiyle örtüşen taşıma serbest (kendisi meşgul sayılmaz).
        res = await c.Admin.PostJson($"/api/v1/clinic/appointments/{id}/move", new { version = VersionOf(a), start = At("09:15") });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var moved = await res.ReadAs<JsonElement>();
        Assert.NotEqual(VersionOf(a), VersionOf(moved));
        var last = moved.GetProperty("history").EnumerateArray().Last();
        Assert.Equal("Rescheduled", last.GetProperty("change").GetString());
        Assert.Equal(DateTimeOffset.Parse(At("09:00")).UtcDateTime, last.GetProperty("oldStartUtc").GetDateTime().ToUniversalTime());

        // Başka hekime ve mesai dışına sürükleme: onay gerekir.
        res = await c.Admin.PostJson($"/api/v1/clinic/appointments/{id}/move", new { version = VersionOf(moved), start = At("18:30"), dentistId = c.DentistB });
        Assert.Equal("appointment.outsideWorkingHours", await res.ErrorCode());
        res = await c.Admin.PostJson($"/api/v1/clinic/appointments/{id}/move", new
        {
            version = VersionOf(moved), start = At("18:30"), dentistId = c.DentistB, allowOutsideWorkingHours = true,
        });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var final = (await res.ReadAs<JsonElement>()).GetProperty("appointment");
        Assert.Equal(c.DentistB, final.GetProperty("dentistId").GetGuid());
        Assert.True(final.GetProperty("isOutsideWorkingHours").GetBoolean());
    }

    [Fact]
    public async Task Status_transitions_follow_rules_and_cancel_frees_the_slot()
    {
        var c = await Setup();
        var a = await Created(await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistA, At("10:00"))));
        var id = IdOf(a);

        var res = await c.Admin.PostJson($"/api/v1/clinic/appointments/{id}/status", new { version = VersionOf(a), status = "Completed" });
        Assert.Equal("appointment.notStartedYet", await res.ErrorCode());

        res = await c.Admin.PostJson($"/api/v1/clinic/appointments/{id}/status", new { version = VersionOf(a), status = "Cancelled", reason = "Hasta aradı" });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var cancelled = await res.ReadAs<JsonElement>();
        Assert.Equal("Cancelled", cancelled.GetProperty("appointment").GetProperty("status").GetString());
        Assert.Equal("Hasta aradı", cancelled.GetProperty("cancelReason").GetString());

        res = await c.Admin.PostJson($"/api/v1/clinic/appointments/{id}/status", new { version = VersionOf(cancelled), status = "Confirmed" });
        Assert.Equal("appointment.invalidTransition", await res.ErrorCode());
        res = await c.Admin.PostJson($"/api/v1/clinic/appointments/{id}/move", new { version = VersionOf(cancelled), start = At("11:00") });
        Assert.Equal("appointment.notEditable", await res.ErrorCode());

        // İptal edilen randevunun saati yeniden kullanılabilir.
        await Created(await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistA, At("10:00"))));
    }

    [Fact]
    public async Task Dentist_sees_and_books_only_own_appointments_receptionist_all()
    {
        var c = await Setup();
        var dentistUser = await _api.CreateStaff(c.Admin, "Dentist");
        var own = await CreateDentist(c.Admin, "Dt. Kendisi", dentistUser.Id);
        var receptionistUser = await _api.CreateStaff(c.Admin, "Receptionist");
        var dentist = await _api.As(dentistUser.Email, dentistUser.Password);
        var receptionist = await _api.As(receptionistUser.Email, receptionistUser.Password);

        var other = await Created(await receptionist.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistA, At("09:00"))));
        Assert.Equal(HttpStatusCode.OK, (await c.Admin.PostJson("/api/v1/clinic/units", new { name = "Ünite 2", isActive = true, displayOrder = 1 })).StatusCode);
        var mine = await Created(await dentist.PostJson("/api/v1/clinic/appointments", Booking(c, own, At("09:00"))));

        var res = await dentist.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistB, At("14:00")));
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
        Assert.Equal("appointment.notOwn", await res.ErrorCode());

        var range = $"from={Uri.EscapeDataString(At("00:00"))}&to={Uri.EscapeDataString(At("00:00", 1))}";
        var list = await (await dentist.GetAsync($"/api/v1/clinic/appointments?{range}")).ReadAs<JsonElement>();
        Assert.Equal([IdOf(mine)], list.EnumerateArray().Select(x => x.GetProperty("id").GetGuid()));
        Assert.Equal(HttpStatusCode.NotFound, (await dentist.GetAsync($"/api/v1/clinic/appointments/{IdOf(other)}")).StatusCode);
        Assert.Equal(2, (await (await receptionist.GetAsync($"/api/v1/clinic/appointments?{range}")).ReadAs<JsonElement>()).GetArrayLength());

        // Hekim kendi randevusuna not ekler; iptal edemez (yalnızca geldi/gelmedi işaretler).
        res = await dentist.PostJson($"/api/v1/clinic/appointments/{IdOf(mine)}/notes", new { body = "Kontrol 6 ay sonra." });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await dentist.PostJson($"/api/v1/clinic/appointments/{IdOf(other)}/notes", new { body = "x" })).StatusCode);
        res = await dentist.PostJson($"/api/v1/clinic/appointments/{IdOf(mine)}/status", new { version = VersionOf(mine), status = "Cancelled" });
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);

        var detail = await (await receptionist.GetAsync($"/api/v1/clinic/appointments/{IdOf(mine)}")).ReadAs<JsonElement>();
        Assert.Equal("Kontrol 6 ay sonra.", detail.GetProperty("notes")[0].GetProperty("body").GetString());
        Assert.Equal("Sol alt dişte hassasiyet", detail.GetProperty("complaintText").GetString());
    }

    [Fact]
    public async Task Clinics_cannot_see_or_book_into_each_other()
    {
        var a = await Setup();
        var b = await Setup();
        var appt = await Created(await a.Admin.PostJson("/api/v1/clinic/appointments", Booking(a, a.DentistA, At("09:00"))));
        var patientId = appt.GetProperty("appointment").GetProperty("patientId").GetGuid();

        Assert.Equal(HttpStatusCode.NotFound, (await b.Admin.GetAsync($"/api/v1/clinic/appointments/{IdOf(appt)}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.Admin.PostJson($"/api/v1/clinic/appointments/{IdOf(appt)}/status",
            new { version = VersionOf(appt), status = "Cancelled" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.Admin.PostJson("/api/v1/clinic/appointments", Booking(b, a.DentistA, At("10:00")))).StatusCode);

        // A'nın hastası B'de kullanılamaz ve aramada görünmez.
        var res = await b.Admin.PostJson("/api/v1/clinic/appointments", new
        {
            patientId, treatmentTypeId = b.Exam, dentistId = b.DentistA, start = At("10:00"), informationNoticeConfirmed = true,
        });
        Assert.Equal("patient.notFound", await res.ErrorCode());
        Assert.Equal(0, (await (await b.Admin.GetAsync("/api/v1/clinic/patients?q=Ayşe")).ReadAs<JsonElement>()).GetArrayLength());
        Assert.Equal(1, (await (await a.Admin.GetAsync("/api/v1/clinic/patients?q=Ayşe")).ReadAs<JsonElement>()).GetArrayLength());
    }

    [Fact]
    public async Task Patient_input_is_validated()
    {
        var c = await Setup();
        var res = await c.Admin.PostJson("/api/v1/clinic/appointments", new
        {
            patient = new { fullName = "Ali" }, treatmentTypeId = c.Exam, dentistId = c.DentistA, start = At("09:00"), informationNoticeConfirmed = true,
        });
        Assert.Equal("patient.contactRequired", await res.ErrorCode());
        res = await c.Admin.PostJson("/api/v1/clinic/appointments", new
        {
            patient = new { fullName = "Ali", phone = "abc" }, treatmentTypeId = c.Exam, dentistId = c.DentistA, start = At("09:00"), informationNoticeConfirmed = true,
        });
        Assert.Equal("validation.phone", await res.ErrorCode());
        res = await c.Admin.PostJson("/api/v1/clinic/appointments", new
        {
            patient = new { fullName = "Ali", phone = "05320000000" }, treatmentTypeId = c.Exam, dentistId = c.DentistA,
            start = "2020-01-06T09:00:00+03:00", allowOutsideWorkingHours = true, informationNoticeConfirmed = true,
        });
        Assert.Equal("appointment.inPast", await res.ErrorCode());
    }

    [Fact]
    public async Task Staff_booking_requires_kvkk_confirmation_and_records_it()
    {
        var c = await Setup();
        var res = await c.Admin.PostJson("/api/v1/clinic/appointments", new
        {
            patient = new { fullName = "Ali Veli", phone = "05320000000" }, treatmentTypeId = c.Exam, dentistId = c.DentistA, start = At("09:00"),
        });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Equal("appointment.consentRequired", await res.ErrorCode());

        // E-postasız hasta: kayıt olur, "hatırlatma gönderilemez" uyarısı döner.
        var a = await Created(await c.Admin.PostJson("/api/v1/clinic/appointments", new
        {
            patient = new { fullName = "Ali Veli", phone = "05320000000" }, treatmentTypeId = c.Exam, dentistId = c.DentistA,
            start = At("09:00"), informationNoticeConfirmed = true,
        }));
        Assert.Equal(["patient.noEmail"], a.GetProperty("warnings").EnumerateArray().Select(w => w.GetString()));
        var withEmail = await Created(await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistA, At("10:00"))));
        Assert.Equal(0, withEmail.GetProperty("warnings").GetArrayLength());

        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlanMi.Infrastructure.Persistence.AppDbContext>();
        var id = IdOf(a);
        // Personel formu online akışla aynı kurallarla: üç ayrı satır; açık rıza işaretlenmediyse verilmedi, AI personelde sorulmaz.
        var records = await db.ConsentRecords.IgnoreQueryFilters().Where(x => x.AppointmentId == id).OrderBy(x => x.Kind).ToListAsync();
        Assert.Equal([(PlanMi.Domain.Enums.ConsentKind.InformationNoticeAcknowledged, true), (PlanMi.Domain.Enums.ConsentKind.ExplicitConsent, false),
            (PlanMi.Domain.Enums.ConsentKind.AiTransfer, false)], records.Select(r => (r.Kind, r.Granted)));
        var adminId = (await _api.Login(c.AdminEmail, c.Password)).User.GetProperty("id").GetGuid();
        Assert.All(records, r =>
        {
            Assert.Equal(PlanMi.Domain.Enums.ConsentChannel.Staff, r.Channel);
            Assert.Equal(adminId, r.RecordedByUserId);
            Assert.Equal(a.GetProperty("appointment").GetProperty("patientId").GetGuid(), r.PatientId);
            Assert.True(r.CreatedAtUtc > DateTime.UtcNow.AddMinutes(-5));
        });
        // Açık rıza işaretliyse verildi olarak yazılır (Booking() şikâyet + açık rızayla gönderir).
        var withConsentId = IdOf(withEmail);
        Assert.True((await db.ConsentRecords.IgnoreQueryFilters()
            .SingleAsync(x => x.AppointmentId == withConsentId && x.Kind == PlanMi.Domain.Enums.ConsentKind.ExplicitConsent)).Granted);

        // Şikâyet yalnızca açık rızayla: oluştururken ve sonradan düzenlerken.
        var noConsent = await c.Admin.PostJson("/api/v1/clinic/appointments", new
        {
            patient = new { fullName = "Ali Veli", phone = "05320000000" }, treatmentTypeId = c.Exam, dentistId = c.DentistA,
            start = At("11:00"), informationNoticeConfirmed = true, complaintText = "Diş ağrısı",
        });
        Assert.Equal(HttpStatusCode.BadRequest, noConsent.StatusCode);
        Assert.Equal("consent.complaintRequiresConsent", await noConsent.ErrorCode());
        var appt = a.GetProperty("appointment");
        var edit = await c.Admin.PutJson($"/api/v1/clinic/appointments/{id}", new
        {
            version = appt.GetProperty("version").GetGuid(), treatmentTypeId = c.Exam, dentistId = c.DentistA, start = At("09:00"),
            complaintText = "Sonradan eklenen şikâyet",
        });
        Assert.Equal("consent.complaintRequiresConsent", await edit.ErrorCode());

        // Her satır, kliniğin o an yürürlükteki KVKK metni sürümüne bağlanır.
        var texts = (await (await c.Admin.GetAsync("/api/v1/clinic/consent-texts")).ReadAs<JsonElement>()).GetProperty("current");
        Guid CurrentId(string kind) => texts.EnumerateArray().Single(t => t.GetProperty("kind").GetString() == kind).GetProperty("id").GetGuid();
        Assert.Equal(CurrentId("InformationNotice"), records[0].ConsentTextId);
        Assert.Equal(CurrentId("ExplicitConsent"), records[1].ConsentTextId);
    }

    [Fact]
    public async Task Same_day_backdating_is_allowed_and_audited_earlier_days_are_not()
    {
        var c = await Setup();
        var tz = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz));
        var res = await c.Admin.PostJson("/api/v1/clinic/appointments",
            Booking(c, c.DentistA, $"{today.AddDays(-1):yyyy-MM-dd}T23:00:00+03:00", allowOutside: true));
        Assert.Equal("appointment.inPast", await res.ErrorCode());

        // Bugün 00:00 her zaman geçmişte ve aynı gündedir (mesai dışı olabileceği için onaylı).
        var a = await Created(await c.Admin.PostJson("/api/v1/clinic/appointments",
            Booking(c, c.DentistA, $"{today:yyyy-MM-dd}T00:00:00+03:00", allowOutside: true)));
        var sa = await _api.AsSuperAdmin();
        var logs = await (await sa.GetAsync("/api/v1/admin/audit-logs?action=appointment.backdated&pageSize=100")).ReadAs<JsonElement>();
        Assert.Contains(logs.GetProperty("items").EnumerateArray(), l => l.GetProperty("entityId").GetString() == IdOf(a).ToString());
    }

    [Fact]
    public async Task Dashboard_shows_today_and_week_counts_and_dentist_sees_only_own()
    {
        var c = await Setup();
        var dentistUser = await _api.CreateStaff(c.Admin, "Dentist");
        var own = await CreateDentist(c.Admin, "Dt. Kendisi", dentistUser.Id);
        Assert.Equal(HttpStatusCode.OK, (await c.Admin.PostJson("/api/v1/clinic/units", new { name = "Ünite 2", isActive = true, displayOrder = 1 })).StatusCode);
        var dentist = await _api.As(dentistUser.Email, dentistUser.Password);
        var tz = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz));
        string T(string hhmm) => $"{today:yyyy-MM-dd}T{hhmm}:00+03:00";

        // Bugün 00:00–01:00 her zaman bugündür ve geçmiştedir (aynı gün geriye dönük kayıt + mesai dışı onayı).
        var a = await Created(await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistA, T("00:00"), allowOutside: true)));
        var mine = await Created(await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, own, T("00:00"), allowOutside: true)));
        var x = await Created(await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistA, T("00:30"), allowOutside: true)));
        Assert.Equal(HttpStatusCode.OK, (await c.Admin.PostJson($"/api/v1/clinic/appointments/{IdOf(x)}/status",
            new { version = VersionOf(x), status = "Cancelled", reason = "Hasta aradı" })).StatusCode);

        var d = await (await c.Admin.GetAsync("/api/v1/clinic/dashboard")).ReadAs<JsonElement>();
        Assert.Equal(today.ToString("yyyy-MM-dd"), d.GetProperty("today").GetString());
        Assert.Equal(2, d.GetProperty("todayCount").GetInt32());
        Assert.Equal(1, d.GetProperty("weekCancelledCount").GetInt32());
        Assert.Equal(0, d.GetProperty("pendingCount").GetInt32());
        Assert.Equal(new[] { IdOf(a), IdOf(mine) }.Order(), d.GetProperty("todayAppointments").EnumerateArray().Select(e => e.GetProperty("id").GetGuid()).Order());

        var dd = await (await dentist.GetAsync("/api/v1/clinic/dashboard")).ReadAs<JsonElement>();
        Assert.Equal(1, dd.GetProperty("todayCount").GetInt32());
        Assert.Equal(0, dd.GetProperty("weekCancelledCount").GetInt32());
        Assert.Equal([IdOf(mine)], dd.GetProperty("todayAppointments").EnumerateArray().Select(e => e.GetProperty("id").GetGuid()));
    }

    [Fact]
    public async Task Dashboard_warns_admin_about_appointments_pending_for_more_than_a_day()
    {
        var c = await Setup();
        var old = await Created(await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistA, At("09:00"))));
        var older = await Created(await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistA, At("10:00"))));
        var fresh = await Created(await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistA, At("11:00"))));
        var confirmed = await Created(await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistA, At("12:00"))));
        using (var scope = f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlanMi.Infrastructure.Persistence.AppDbContext>();
            async Task Set(JsonElement a, PlanMi.Domain.Enums.AppointmentStatus status, TimeSpan age)
            {
                var id = IdOf(a);
                await db.Appointments.IgnoreQueryFilters().Where(x => x.Id == id).ExecuteUpdateAsync(u => u
                    .SetProperty(x => x.Status, status).SetProperty(x => x.CreatedAtUtc, DateTime.UtcNow - age));
            }
            await Set(old, PlanMi.Domain.Enums.AppointmentStatus.Pending, TimeSpan.FromHours(30));
            await Set(older, PlanMi.Domain.Enums.AppointmentStatus.Pending, TimeSpan.FromDays(3));
            await Set(fresh, PlanMi.Domain.Enums.AppointmentStatus.Pending, TimeSpan.FromHours(20));
            await Set(confirmed, PlanMi.Domain.Enums.AppointmentStatus.Confirmed, TimeSpan.FromDays(5));
        }

        var d = await (await c.Admin.GetAsync("/api/v1/clinic/dashboard")).ReadAs<JsonElement>();
        Assert.Equal(3, d.GetProperty("pendingCount").GetInt32());
        Assert.Equal(2, d.GetProperty("stalePendingCount").GetInt32());
        // En uzun bekleyen önce; bekleme başlangıcı panelde "x gündür" olarak gösterilir.
        var stale = d.GetProperty("stalePending").EnumerateArray().ToList();
        Assert.Equal([IdOf(older), IdOf(old)], stale.Select(e => e.GetProperty("appointment").GetProperty("id").GetGuid()));
        Assert.True(stale[0].GetProperty("pendingSinceUtc").GetDateTime() < DateTime.UtcNow.AddDays(-2));
        Assert.Equal([3, 1], stale.Select(e => e.GetProperty("pendingDays").GetInt32()));

        // Uyarı yalnızca yöneticiye.
        var receptionistUser = await _api.CreateStaff(c.Admin, "Receptionist");
        var receptionist = await _api.As(receptionistUser.Email, receptionistUser.Password);
        var rd = await (await receptionist.GetAsync("/api/v1/clinic/dashboard")).ReadAs<JsonElement>();
        Assert.Equal(0, rd.GetProperty("stalePendingCount").GetInt32());
        Assert.Equal(0, rd.GetProperty("stalePending").GetArrayLength());
    }

    [Fact]
    public async Task Pending_lists_all_future_pending_appointments_by_role_and_clinic()
    {
        var c = await Setup();
        var drUser = await _api.CreateStaff(c.Admin, "Dentist");
        var own = await CreateDentist(c.Admin, "Dt. Kendi", drUser.Id);
        async Task<Guid> Book(Guid dentist, string start) =>
            IdOf(await Created(await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, dentist, start))));
        var far = await Book(own, At("09:00", 70)); // takvim listesinin 42 gün sınırının ötesinde
        var near = await Book(c.DentistA, At("10:00"));
        var past = await Book(c.DentistA, At("11:00"));
        var confirmed = await Book(own, At("14:00"));
        using (var scope = f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlanMi.Infrastructure.Persistence.AppDbContext>();
            var ids = new[] { far, near, past };
            await db.Appointments.IgnoreQueryFilters().Where(x => ids.Contains(x.Id))
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.Status, PlanMi.Domain.Enums.AppointmentStatus.Pending));
            await db.Appointments.IgnoreQueryFilters().Where(x => x.Id == past).ExecuteUpdateAsync(u => u
                .SetProperty(x => x.StartUtc, DateTime.UtcNow.AddHours(-2)).SetProperty(x => x.EndUtc, DateTime.UtcNow.AddHours(-1)));
        }
        async Task<(int Total, Guid[] Ids)> Pending(HttpClient client)
        {
            var d = await (await client.GetAsync("/api/v1/clinic/appointments/pending")).ReadAs<JsonElement>();
            return (d.GetProperty("total").GetInt32(), d.GetProperty("items").EnumerateArray().Select(e => e.GetProperty("id").GetGuid()).ToArray());
        }

        var receptionist = await _api.CreateStaff(c.Admin, "Receptionist");
        foreach (var client in new[] { c.Admin, await _api.As(receptionist.Email, receptionist.Password) })
        {
            var all = await Pending(client);
            Assert.Equal(2, all.Total);
            Assert.Equal([near, far], all.Ids);
        }
        Assert.Equal([far], (await Pending(await _api.As(drUser.Email, drUser.Password))).Ids); // hekim yalnızca kendininkiler
        Assert.Equal(0, (await Pending((await Setup()).Admin)).Total); // başka klinik
        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.Anon().GetAsync("/api/v1/clinic/appointments/pending")).StatusCode);
        Assert.DoesNotContain(confirmed, (await Pending(c.Admin)).Ids);
    }

    [Fact]
    public async Task Reports_count_rates_and_occupancy_and_respect_roles()
    {
        var c = await Setup();
        Assert.Equal(HttpStatusCode.OK, (await c.Admin.PostJson("/api/v1/clinic/units", new { name = "Ünite 2", isActive = true, displayOrder = 1 })).StatusCode);
        var dentistUser = await _api.CreateStaff(c.Admin, "Dentist");
        var own = await CreateDentist(c.Admin, "Dt. Kendisi", dentistUser.Id);
        await Created(await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistA, At("09:00"))));
        var a2 = await Created(await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistA, At("10:00"))));
        await Created(await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistA, At("19:00"), allowOutside: true)));
        await Created(await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistB, At("09:00"))));
        await Created(await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, own, At("11:00"))));
        Assert.Equal(HttpStatusCode.OK, (await c.Admin.PostJson($"/api/v1/clinic/appointments/{IdOf(a2)}/status",
            new { version = VersionOf(a2), status = "Cancelled", reason = "Hasta aradı" })).StatusCode);
        // B'ye pazartesi 14:00–18:00 izin → müsait 480 − 240 = 240 dk
        Assert.Equal(HttpStatusCode.OK, (await c.Admin.PostJson("/api/v1/clinic/time-offs",
            new { dentistId = c.DentistB, start = At("14:00"), end = At("18:00"), type = "Leave" })).StatusCode);

        var day = Monday.ToString("yyyy-MM-dd");
        var r = await (await c.Admin.GetAsync($"/api/v1/clinic/reports?from={day}&to={day}")).ReadAs<JsonElement>();
        var totals = r.GetProperty("totals");
        Assert.Equal(5, totals.GetProperty("total").GetInt32());
        Assert.Equal(1, totals.GetProperty("cancelled").GetInt32());
        Assert.Equal(0.2, totals.GetProperty("cancellationRate").GetDouble());
        Assert.Equal(JsonValueKind.Null, totals.GetProperty("noShowRate").ValueKind); // henüz sonucu belli randevu yok
        Assert.Equal(4, r.GetProperty("daily")[0].GetProperty("active").GetInt32());
        JsonElement Dentist(JsonElement rep, Guid id) => rep.GetProperty("dentists").EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == id);
        var da = Dentist(r, c.DentistA);
        Assert.Equal(2, da.GetProperty("appointments").GetInt32());
        Assert.Equal(1, da.GetProperty("cancelled").GetInt32());
        Assert.Equal(480, da.GetProperty("availableMinutes").GetInt32());   // 09–18, 12:30–13:30 mola
        Assert.Equal(30, da.GetProperty("bookedMinutes").GetInt32());       // mesai dışı 19:00 ve iptal sayılmaz
        Assert.Equal(0.0625, da.GetProperty("occupancy").GetDouble());
        Assert.Equal(240, Dentist(r, c.DentistB).GetProperty("availableMinutes").GetInt32());
        var units = r.GetProperty("units").EnumerateArray().ToList();
        Assert.Equal(2, units.Count);
        Assert.Equal(90, units.Sum(u => u.GetProperty("bookedMinutes").GetInt32())); // 3 × 30 dk açılış saatleri içinde
        Assert.Equal(4, r.GetProperty("treatments")[0].GetProperty("count").GetInt32());
        var survey = r.GetProperty("survey");
        Assert.True(survey.GetProperty("enabled").GetBoolean());
        Assert.Equal(0, survey.GetProperty("sent").GetInt32());              // henüz "Geldi" yok → anket gönderilmedi
        Assert.Equal(0, survey.GetProperty("responses").GetInt32());
        Assert.Equal(JsonValueKind.Null, survey.GetProperty("averageScore").ValueKind);

        // Gelmedi oranı: biri geldi, biri gelmedi → 0.5
        var tz = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz));
        // İkisi de 00:00'da (farklı hekimler): test gece yarısından hemen sonra çalışsa da başlangıçları geçmiştir.
        foreach (var (dentistId, status) in new[] { (c.DentistA, "Completed"), (c.DentistB, "NoShow") })
        {
            var x = await Created(await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, dentistId, $"{today:yyyy-MM-dd}T00:00:00+03:00", allowOutside: true)));
            Assert.Equal(HttpStatusCode.OK, (await c.Admin.PostJson($"/api/v1/clinic/appointments/{IdOf(x)}/status", new { version = VersionOf(x), status })).StatusCode);
        }
        var t = await (await c.Admin.GetAsync($"/api/v1/clinic/reports?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}")).ReadAs<JsonElement>();
        Assert.Equal(0.5, t.GetProperty("totals").GetProperty("noShowRate").GetDouble());

        // Hekim yalnızca kendini görür (başka hekim istese de), ünite tablosu boş; sekreter erişemez; aralık sınırı.
        var dentist = await _api.As(dentistUser.Email, dentistUser.Password);
        var mine = await (await dentist.GetAsync($"/api/v1/clinic/reports?from={day}&to={day}&dentistId={c.DentistA}")).ReadAs<JsonElement>();
        Assert.Equal(own, mine.GetProperty("dentistId").GetGuid());
        Assert.Equal(1, mine.GetProperty("totals").GetProperty("total").GetInt32());
        Assert.Equal([own], mine.GetProperty("dentists").EnumerateArray().Select(x => x.GetProperty("id").GetGuid()));
        Assert.Equal(0, mine.GetProperty("units").GetArrayLength());
        var receptionistUser = await _api.CreateStaff(c.Admin, "Receptionist");
        var receptionist = await _api.As(receptionistUser.Email, receptionistUser.Password);
        Assert.Equal(HttpStatusCode.Forbidden, (await receptionist.GetAsync($"/api/v1/clinic/reports?from={day}&to={day}")).StatusCode);
        Assert.Equal("validation.range", await (await c.Admin.GetAsync($"/api/v1/clinic/reports?from={day}&to={Monday.AddDays(400):yyyy-MM-dd}")).ErrorCode());
        Assert.Equal("validation.range", await (await c.Admin.GetAsync($"/api/v1/clinic/reports?from={day}&to={Monday.AddDays(-1):yyyy-MM-dd}")).ErrorCode());

        // Klinikler arası: başka kliniğin yöneticisi bu randevuları görmez.
        var (_, e2, p2) = await _api.CreateClinicWithAdmin();
        var other = await _api.As(e2, p2);
        var o = await (await other.GetAsync($"/api/v1/clinic/reports?from={day}&to={day}")).ReadAs<JsonElement>();
        Assert.Equal(0, o.GetProperty("totals").GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task New_dentist_gets_all_treatments_and_dentist_with_empty_list_cannot_be_booked()
    {
        var c = await Setup();
        var dentist = await (await c.Admin.GetAsync($"/api/v1/clinic/dentists/{c.DentistA}")).ReadAs<JsonElement>();
        Assert.Equal(8, dentist.GetProperty("treatmentTypeIds").GetArrayLength());
        Assert.False(dentist.GetProperty("hasNoTreatmentTypes").GetBoolean());

        // Liste verilmeden güncelleme mevcut seçimi korur.
        var body = new { fullName = "Dt. A", isBookableOnline = true, isVisibleOnPage = true, displayOrder = 0, isActive = true };
        var updated = await (await c.Admin.PutJson($"/api/v1/clinic/dentists/{c.DentistA}", body)).ReadAs<JsonElement>();
        Assert.Equal(8, updated.GetProperty("treatmentTypeIds").GetArrayLength());

        var emptied = await (await c.Admin.PutJson($"/api/v1/clinic/dentists/{c.DentistA}", new
        {
            fullName = "Dt. A", isBookableOnline = true, isVisibleOnPage = true, displayOrder = 0, isActive = true, treatmentTypeIds = Array.Empty<Guid>(),
        })).ReadAs<JsonElement>();
        Assert.True(emptied.GetProperty("hasNoTreatmentTypes").GetBoolean());

        var res = await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistA, At("09:00"), allowOutside: true));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Equal("dentist.noTreatments", await res.ErrorCode());
        var slots = await (await c.Admin.GetAsync($"/api/v1/clinic/availability?treatmentTypeId={c.Exam}&from={Monday:yyyy-MM-dd}&dentistId={c.DentistA}"))
            .ReadAs<JsonElement>();
        Assert.Equal(0, slots.GetArrayLength());
    }

    private static async Task<Guid> TreatmentId(HttpClient admin, string trName) =>
        (await (await admin.GetAsync("/api/v1/clinic/treatment-types")).ReadAs<JsonElement>()).EnumerateArray()
            .First(t => t.GetProperty("name").GetProperty("tr").GetString() == trName).GetProperty("id").GetGuid();

    [Fact]
    public async Task Series_from_appointment_plans_sessions_and_links_bookings()
    {
        var c = await Setup();
        var canal = await TreatmentId(c.Admin, "Kanal tedavisi");
        var body = new
        {
            patient = new { fullName = "Seri Hasta", phone = "05320000000", email = "seri@example.com" },
            treatmentTypeId = canal, dentistId = c.DentistA, start = At("09:00"), informationNoticeConfirmed = true,
        };
        var first = await Created(await c.Admin.PostJson("/api/v1/clinic/appointments", body));

        // Tedavi türünün varsayılanı: 3 seans, 7 gün arayla; ilk randevu 1. seans olur.
        var series = await Created(await c.Admin.PostJson("/api/v1/clinic/series", new { fromAppointmentId = IdOf(first) }));
        var sessions = series.GetProperty("sessions");
        Assert.Equal(3, sessions.GetArrayLength());
        Assert.Equal(IdOf(first), sessions[0].GetProperty("appointmentId").GetGuid());
        Assert.Equal(Monday.AddDays(7).ToString("yyyy-MM-dd"), sessions[1].GetProperty("plannedDate").GetString());
        Assert.Equal(JsonValueKind.Null, sessions[1].GetProperty("appointmentId").ValueKind);

        // Aynı randevudan ikinci seri yok.
        var dup = await c.Admin.PostJson("/api/v1/clinic/series", new { fromAppointmentId = IdOf(first) });
        Assert.Equal("series.appointmentAlreadyInSeries", await dup.ErrorCode());

        // 2. seansa randevu: hasta seriden gelir.
        var s2 = sessions[1].GetProperty("id").GetGuid();
        var book = new { treatmentTypeId = canal, dentistId = c.DentistA, start = At("10:00", 7), informationNoticeConfirmed = true, seriesSessionId = s2 };
        var second = await Created(await c.Admin.PostJson("/api/v1/clinic/appointments", book));
        var item = second.GetProperty("appointment");
        Assert.Equal(first.GetProperty("appointment").GetProperty("patientId").GetGuid(), item.GetProperty("patientId").GetGuid());
        Assert.Equal(2, item.GetProperty("sessionNo").GetInt32());
        Assert.Equal(3, item.GetProperty("sessionCount").GetInt32());

        var again = await c.Admin.PostJson("/api/v1/clinic/appointments", book with { start = At("11:00", 7) });
        Assert.Equal("series.sessionAlreadyBooked", await again.ErrorCode());
        var wrongType = await c.Admin.PostJson("/api/v1/clinic/appointments", new
        {
            treatmentTypeId = c.Exam, dentistId = c.DentistA, start = At("11:00", 8), informationNoticeConfirmed = true,
            seriesSessionId = sessions[2].GetProperty("id").GetGuid(),
        });
        Assert.Equal("series.treatmentMismatch", await wrongType.ErrorCode());

        // Seans randevusu iptal edilince seans boşalır; yeniden planlanıp randevu verilebilir.
        var cancel = await c.Admin.PostJson($"/api/v1/clinic/appointments/{IdOf(second)}/status", new { version = VersionOf(second), status = "Cancelled" });
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        var replanned = await (await c.Admin.PutJson($"/api/v1/clinic/series/{series.GetProperty("id").GetGuid()}/sessions/2",
            new { plannedDate = Monday.AddDays(9).ToString("yyyy-MM-dd") })).ReadAs<JsonElement>();
        Assert.Equal(JsonValueKind.Null, replanned.GetProperty("sessions")[1].GetProperty("appointmentId").ValueKind);
        Assert.Equal(Monday.AddDays(9).ToString("yyyy-MM-dd"), replanned.GetProperty("sessions")[1].GetProperty("plannedDate").GetString());
        await Created(await c.Admin.PostJson("/api/v1/clinic/appointments", book with { start = At("10:00", 9) }));
    }

    [Fact]
    public async Task Series_rules_and_isolation()
    {
        var c = await Setup();
        var appt = await Created(await c.Admin.PostJson("/api/v1/clinic/appointments", Booking(c, c.DentistA, At("09:00"))));
        // Muayene çok seanslı değil.
        var res = await c.Admin.PostJson("/api/v1/clinic/series", new { fromAppointmentId = IdOf(appt) });
        Assert.Equal("series.notMultiSession", await res.ErrorCode());

        var canal = await TreatmentId(c.Admin, "Kanal tedavisi");
        var patientId = appt.GetProperty("appointment").GetProperty("patientId").GetGuid();
        res = await c.Admin.PostJson("/api/v1/clinic/series", new
        {
            patientId, treatmentTypeId = canal, dentistId = c.DentistA, firstDate = Monday.ToString("yyyy-MM-dd"), sessionCount = 25,
        });
        Assert.Equal("validation.range", await res.ErrorCode());
        var series = await Created(await c.Admin.PostJson("/api/v1/clinic/series", new
        {
            patientId, treatmentTypeId = canal, dentistId = c.DentistA, firstDate = Monday.ToString("yyyy-MM-dd"), sessionCount = 4, intervalDays = 14,
        }));
        Assert.Equal(4, series.GetProperty("sessions").GetArrayLength());
        Assert.All(series.GetProperty("sessions").EnumerateArray(), x => Assert.Equal(JsonValueKind.Null, x.GetProperty("appointmentId").ValueKind));
        var seriesId = series.GetProperty("id").GetGuid();

        // Başka klinik göremez/değiştiremez.
        var other = await Setup();
        Assert.Equal(HttpStatusCode.NotFound, (await other.Admin.GetAsync($"/api/v1/clinic/series/{seriesId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.Admin.PostJson($"/api/v1/clinic/series/{seriesId}/cancel", new { cancelFutureAppointments = false })).StatusCode);

        // Hekim yalnızca kendi serilerini görür.
        var dentistUser = await _api.CreateStaff(c.Admin, "Dentist");
        await CreateDentist(c.Admin, "Dt. Başka", dentistUser.Id);
        var dentist = await _api.As(dentistUser.Email, dentistUser.Password);
        Assert.Equal(HttpStatusCode.NotFound, (await dentist.GetAsync($"/api/v1/clinic/series/{seriesId}")).StatusCode);
        Assert.Equal(0, (await (await dentist.GetAsync("/api/v1/clinic/series")).ReadAs<JsonElement>()).GetArrayLength());

        // İptal edilen seriye seans randevusu verilemez.
        // Gelecek randevuların ne olacağı açıkça belirtilmeli.
        Assert.Equal("validation.required", await (await c.Admin.PostJson($"/api/v1/clinic/series/{seriesId}/cancel", new { })).ErrorCode());
        var cancelled = await (await c.Admin.PostJson($"/api/v1/clinic/series/{seriesId}/cancel", new { cancelFutureAppointments = false })).ReadAs<JsonElement>();
        Assert.Equal("Cancelled", cancelled.GetProperty("status").GetString());
        res = await c.Admin.PostJson("/api/v1/clinic/appointments", new
        {
            treatmentTypeId = canal, dentistId = c.DentistA, start = At("14:00"), informationNoticeConfirmed = true,
            seriesSessionId = series.GetProperty("sessions")[0].GetProperty("id").GetGuid(),
        });
        Assert.Equal("series.cancelled", await res.ErrorCode());
    }

    [Fact]
    public async Task Cancelling_series_optionally_cancels_future_appointments()
    {
        var c = await Setup();
        var canal = await TreatmentId(c.Admin, "Kanal tedavisi");
        async Task<(Guid SeriesId, Guid[] Appts)> MakeSeries(string patient, string time)
        {
            var first = await Created(await c.Admin.PostJson("/api/v1/clinic/appointments", new
            {
                patient = new { fullName = patient, phone = "05320000000", email = "x@example.com" },
                treatmentTypeId = canal, dentistId = c.DentistA, start = At(time), informationNoticeConfirmed = true,
            }));
            var series = await Created(await c.Admin.PostJson("/api/v1/clinic/series", new { fromAppointmentId = IdOf(first) }));
            var s2 = series.GetProperty("sessions")[1].GetProperty("id").GetGuid();
            var second = await Created(await c.Admin.PostJson("/api/v1/clinic/appointments", new
            {
                treatmentTypeId = canal, dentistId = c.DentistA, start = At(time, 7), informationNoticeConfirmed = true, seriesSessionId = s2,
            }));
            return (series.GetProperty("id").GetGuid(), [IdOf(first), IdOf(second)]);
        }

        var keep = await MakeSeries("Hasta Bir", "09:00");
        var preview = await (await c.Admin.GetAsync($"/api/v1/clinic/series/{keep.SeriesId}")).ReadAs<JsonElement>();
        Assert.Equal(2, preview.GetProperty("futureAppointmentCount").GetInt32());
        await c.Admin.PostJson($"/api/v1/clinic/series/{keep.SeriesId}/cancel", new { cancelFutureAppointments = false });
        foreach (var id in keep.Appts)
            Assert.Equal("Confirmed", (await (await c.Admin.GetAsync($"/api/v1/clinic/appointments/{id}")).ReadAs<JsonElement>())
                .GetProperty("appointment").GetProperty("status").GetString());

        var drop = await MakeSeries("Hasta İki", "11:00");
        var res = await c.Admin.PostJson($"/api/v1/clinic/series/{drop.SeriesId}/cancel", new { cancelFutureAppointments = true });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal(0, (await res.ReadAs<JsonElement>()).GetProperty("futureAppointmentCount").GetInt32());
        foreach (var id in drop.Appts)
        {
            var d = await (await c.Admin.GetAsync($"/api/v1/clinic/appointments/{id}")).ReadAs<JsonElement>();
            Assert.Equal("Cancelled", d.GetProperty("appointment").GetProperty("status").GetString());
            Assert.Equal("series.cancelled", d.GetProperty("cancelReason").GetString());
        }
    }

    [Fact]
    public async Task New_treatment_type_is_added_to_all_dentists_unless_disabled()
    {
        var c = await Setup();
        object Body(string name, bool? addToAll) => new
        {
            name = new { tr = name, en = name }, durationMinutes = 30, isOnlineBookable = true, isActive = true, displayOrder = 20,
            addToAllDentists = addToAll,
        };
        var withDefault = (await (await c.Admin.PostJson("/api/v1/clinic/treatment-types", Body("Beyazlatma", null))).ReadAs<JsonElement>()).GetProperty("id").GetGuid();
        var optedOut = (await (await c.Admin.PostJson("/api/v1/clinic/treatment-types", Body("Protez", false))).ReadAs<JsonElement>()).GetProperty("id").GetGuid();
        foreach (var dentistId in new[] { c.DentistA, c.DentistB })
        {
            var ids = (await (await c.Admin.GetAsync($"/api/v1/clinic/dentists/{dentistId}")).ReadAs<JsonElement>())
                .GetProperty("treatmentTypeIds").EnumerateArray().Select(x => x.GetGuid()).ToList();
            Assert.Contains(withDefault, ids);
            Assert.DoesNotContain(optedOut, ids);
        }
    }
}
