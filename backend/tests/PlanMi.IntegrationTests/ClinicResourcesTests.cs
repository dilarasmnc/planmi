using System.Net;
using System.Text.Json;

namespace PlanMi.IntegrationTests;

[Collection(ApiCollection.Name)]
public class ClinicResourcesTests(PlanMiFactory f)
{
    private readonly TestApi _api = new(f);

    private static object DentistBody(string name, Guid? userId = null) => new
    {
        userId, fullName = name, title = "Dt.", specialty = new { tr = "Endodonti", en = "Endodontics" },
        isBookableOnline = true, isVisibleOnPage = true, displayOrder = 0, isActive = true,
    };

    private static object Week(string start = "09:00:00", string end = "18:00:00") => Enumerable.Range(1, 5).Select(d => new
    {
        dayOfWeek = ((DayOfWeek)d).ToString(),
        working = new[] { new { start, end } },
        breaks = new[] { new { start = "12:30:00", end = "13:30:00" } },
    }).ToArray();

    [Fact]
    public async Task New_clinic_gets_default_treatments_unit_and_opening_hours()
    {
        var (_, email, pw) = await _api.CreateClinicWithAdmin();
        var c = await _api.As(email, pw);
        var tts = await (await c.GetAsync("/api/v1/clinic/treatment-types")).ReadAs<JsonElement>();
        Assert.Equal(8, tts.GetArrayLength());
        Assert.Contains(tts.EnumerateArray(), t => t.GetProperty("name").GetProperty("tr").GetString() == "Kanal tedavisi"
                                                  && t.GetProperty("isMultiSession").GetBoolean());
        Assert.Contains(tts.EnumerateArray(), t => t.GetProperty("isEmergencyType").GetBoolean());
        Assert.Equal(1, (await (await c.GetAsync("/api/v1/clinic/units")).ReadAs<JsonElement>()).GetArrayLength());
        Assert.Equal(7, (await (await c.GetAsync("/api/v1/clinic/opening-hours")).ReadAs<JsonElement>()).GetArrayLength());
    }

    [Fact]
    public async Task Clinics_cannot_see_or_touch_each_others_resources()
    {
        var a = await _api.CreateClinicWithAdmin();
        var b = await _api.CreateClinicWithAdmin();
        var ca = await _api.As(a.AdminEmail, a.Password);
        var cb = await _api.As(b.AdminEmail, b.Password);

        var dentistB = await (await cb.PostJson("/api/v1/clinic/dentists", DentistBody("Dt. B Hekim"))).ReadAs<JsonElement>();
        var idB = dentistB.GetProperty("id").GetGuid();
        var unitB = (await (await cb.GetAsync("/api/v1/clinic/units")).ReadAs<JsonElement>())[0].GetProperty("id").GetGuid();

        var listA = await (await ca.GetAsync("/api/v1/clinic/dentists")).ReadAs<JsonElement>();
        Assert.DoesNotContain(listA.EnumerateArray(), d => d.GetProperty("id").GetGuid() == idB);
        Assert.Equal(HttpStatusCode.NotFound, (await ca.GetAsync($"/api/v1/clinic/dentists/{idB}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ca.PutJson($"/api/v1/clinic/dentists/{idB}", DentistBody("Ele geçirildi"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ca.GetAsync($"/api/v1/clinic/dentists/{idB}/schedule")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ca.PutJson($"/api/v1/clinic/units/{unitB}", new { name = "X", isActive = true, displayOrder = 0 })).StatusCode);

        // Başka kliniğin ünitesi tedavi türüne bağlanamaz.
        var res = await ca.PostJson("/api/v1/clinic/treatment-types", new
        {
            name = new { tr = "Test" }, durationMinutes = 30, isOnlineBookable = true, isActive = true, displayOrder = 9, allowedUnitIds = new[] { unitB },
        });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Equal("unit.notFound", await res.ErrorCode());

        // Acil blok başka kliniğin hekimine eklenemez.
        var block = await ca.PostJson("/api/v1/clinic/reserved-blocks", new
        {
            dentistId = idB, start = "2030-01-07T10:00:00+03:00", end = "2030-01-07T11:00:00+03:00",
        });
        Assert.Equal(HttpStatusCode.NotFound, block.StatusCode);
    }

    [Fact]
    public async Task Dentist_edits_only_own_schedule_receptionist_cannot()
    {
        var (_, email, pw) = await _api.CreateClinicWithAdmin();
        var admin = await _api.As(email, pw);
        var dentistUser = await _api.CreateStaff(admin, "Dentist");
        var receptionist = await _api.CreateStaff(admin, "Receptionist");

        var own = (await (await admin.PostJson("/api/v1/clinic/dentists", DentistBody("Dt. Kendi", dentistUser.Id))).ReadAs<JsonElement>()).GetProperty("id").GetGuid();
        var other = (await (await admin.PostJson("/api/v1/clinic/dentists", DentistBody("Dt. Diğer"))).ReadAs<JsonElement>()).GetProperty("id").GetGuid();

        var dc = await _api.As(dentistUser.Email, dentistUser.Password);
        Assert.Equal(HttpStatusCode.OK, (await dc.PutJson($"/api/v1/clinic/dentists/{own}/schedule", Week())).StatusCode);
        var forbidden = await dc.PutJson($"/api/v1/clinic/dentists/{other}/schedule", Week());
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal("dentist.notOwnSchedule", await forbidden.ErrorCode());

        // Hekim kendi profilini (tanıtım sayfası bilgileri) değiştiremez, yalnızca müsaitliğini.
        Assert.Equal(HttpStatusCode.Forbidden, (await dc.PutJson($"/api/v1/clinic/dentists/{own}", DentistBody("Yeni Ad", dentistUser.Id))).StatusCode);
        // Hekim kendi iznini girebilir, başkasınınkini ve klinik tatilini giremez.
        Assert.Equal(HttpStatusCode.OK, (await dc.PostJson("/api/v1/clinic/time-offs", new { dentistId = own, start = "2030-02-01T00:00:00+03:00", end = "2030-02-03T00:00:00+03:00", type = "Leave" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await dc.PostJson("/api/v1/clinic/time-offs", new { dentistId = other, start = "2030-02-01T00:00:00+03:00", end = "2030-02-03T00:00:00+03:00", type = "Leave" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await dc.PostJson("/api/v1/clinic/time-offs", new { start = "2030-02-01T00:00:00+03:00", end = "2030-02-02T00:00:00+03:00", type = "Holiday" })).StatusCode);

        var rc = await _api.As(receptionist.Email, receptionist.Password);
        Assert.Equal(HttpStatusCode.Forbidden, (await rc.PutJson($"/api/v1/clinic/dentists/{own}/schedule", Week())).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await rc.GetAsync($"/api/v1/clinic/dentists/{own}/schedule")).StatusCode);
    }

    [Fact]
    public async Task Schedule_and_block_validation()
    {
        var (_, email, pw) = await _api.CreateClinicWithAdmin();
        var admin = await _api.As(email, pw);
        var id = (await (await admin.PostJson("/api/v1/clinic/dentists", DentistBody("Dt. Test"))).ReadAs<JsonElement>()).GetProperty("id").GetGuid();

        var overlapping = new[] { new { dayOfWeek = "Monday", working = new[] { new { start = "09:00:00", end = "13:00:00" }, new { start = "12:00:00", end = "17:00:00" } }, breaks = Array.Empty<object>() } };
        Assert.Equal("validation.overlappingRanges", await (await admin.PutJson($"/api/v1/clinic/dentists/{id}/schedule", overlapping)).ErrorCode());
        var reversed = new[] { new { dayOfWeek = "Monday", working = new[] { new { start = "17:00:00", end = "09:00:00" } }, breaks = Array.Empty<object>() } };
        Assert.Equal("validation.timeRange", await (await admin.PutJson($"/api/v1/clinic/dentists/{id}/schedule", reversed)).ErrorCode());

        var ok = await admin.PutJson($"/api/v1/clinic/dentists/{id}/schedule", Week());
        var week = await ok.ReadAs<JsonElement>();
        var monday = week.GetProperty("days").EnumerateArray().First();
        Assert.Equal("Monday", monday.GetProperty("dayOfWeek").GetString());
        Assert.Equal("12:30:00", monday.GetProperty("breaks")[0].GetProperty("start").GetString());

        var b1 = await admin.PostJson("/api/v1/clinic/reserved-blocks", new { dentistId = id, start = "2030-01-07T10:00:00+03:00", end = "2030-01-07T11:00:00+03:00" });
        Assert.Equal(HttpStatusCode.OK, b1.StatusCode);
        Assert.Equal("2030-01-07T07:00:00Z", (await b1.ReadAs<JsonElement>()).GetProperty("startUtc").GetString());
        var b2 = await admin.PostJson("/api/v1/clinic/reserved-blocks", new { dentistId = id, start = "2030-01-07T10:30:00+03:00", end = "2030-01-07T11:30:00+03:00" });
        Assert.Equal("reservedBlock.overlap", await b2.ErrorCode());
    }

    [Fact]
    public async Task Dentist_profile_can_only_link_a_dentist_user_of_same_clinic()
    {
        var a = await _api.CreateClinicWithAdmin();
        var b = await _api.CreateClinicWithAdmin();
        var ca = await _api.As(a.AdminEmail, a.Password);
        var cb = await _api.As(b.AdminEmail, b.Password);
        var foreignDentist = await _api.CreateStaff(cb, "Dentist");
        var localReceptionist = await _api.CreateStaff(ca, "Receptionist");

        Assert.Equal("dentist.invalidUser", await (await ca.PostJson("/api/v1/clinic/dentists", DentistBody("X", foreignDentist.Id))).ErrorCode());
        Assert.Equal("dentist.invalidUser", await (await ca.PostJson("/api/v1/clinic/dentists", DentistBody("X", localReceptionist.Id))).ErrorCode());
    }

    [Fact]
    public async Task Settings_validation_and_only_admin_can_change()
    {
        var (_, email, pw) = await _api.CreateClinicWithAdmin();
        var admin = await _api.As(email, pw);
        var s = await (await admin.GetAsync("/api/v1/clinic/settings")).ReadAs<JsonElement>();
        Assert.Equal(15, s.GetProperty("slotStepMinutes").GetInt32());
        Assert.Equal(24, s.GetProperty("patientChangeDeadlineHours").GetInt32());
        Assert.Equal(365, s.GetProperty("complaintRetentionDays").GetInt32());

        object Body(int step) => new
        {
            name = s.GetProperty("name").GetString(), defaultLanguage = "Tr", slotStepMinutes = step, onlineBookingAutoConfirm = false,
            patientChangeDeadlineHours = 12, reminder2hEnabled = false, patientDataRetentionMonths = 120, complaintRetentionDays = 365,
        };
        Assert.Equal("validation.slotStep", await (await admin.PutJson("/api/v1/clinic/settings", Body(7))).ErrorCode());
        var updated = await (await admin.PutJson("/api/v1/clinic/settings", Body(30))).ReadAs<JsonElement>();
        Assert.Equal(30, updated.GetProperty("slotStepMinutes").GetInt32());
        Assert.False(updated.GetProperty("onlineBookingAutoConfirm").GetBoolean());

        var rec = await _api.CreateStaff(admin, "Receptionist");
        var rc = await _api.As(rec.Email, rec.Password);
        Assert.Equal(HttpStatusCode.Forbidden, (await rc.PutJson("/api/v1/clinic/settings", Body(15))).StatusCode);

        // Saat dilimi yalnızca süper admin (düzenleme modundaki görüntüleme oturumu) tarafından değişir.
        object WithTz(string tz) => new
        {
            name = s.GetProperty("name").GetString(), defaultLanguage = "Tr", slotStepMinutes = 15, onlineBookingAutoConfirm = true,
            patientChangeDeadlineHours = 24, reminder2hEnabled = true, patientDataRetentionMonths = 120, complaintRetentionDays = 365, timeZoneId = tz,
        };
        Assert.Equal("clinic.timeZoneSuperAdminOnly", await (await admin.PutJson("/api/v1/clinic/settings", WithTz("Europe/Berlin"))).ErrorCode());
        Assert.Equal(HttpStatusCode.OK, (await admin.PutJson("/api/v1/clinic/settings", WithTz("Europe/Istanbul"))).StatusCode); // değişmeyen değer serbest
        var sa = await _api.AsSuperAdmin();
        var vs = await (await sa.PostJson($"/api/v1/admin/clinics/{s.GetProperty("id").GetGuid()}/view-session",
            new { editMode = true, reason = "Saat dilimi düzeltme talebi" })).ReadAs<JsonElement>();
        var view = _api.Anon().WithToken(vs.GetProperty("accessToken").GetString()!);
        Assert.Equal("validation.timeZone", await (await view.PutJson("/api/v1/clinic/settings", WithTz("Mars/Olympus"))).ErrorCode());
        var tzOk = await (await view.PutJson("/api/v1/clinic/settings", WithTz("Europe/Berlin"))).ReadAs<JsonElement>();
        Assert.Equal("Europe/Berlin", tzOk.GetProperty("timeZoneId").GetString());
    }

    [Fact]
    public async Task Reorder_sets_positions_for_all_items_and_rejects_partial_lists()
    {
        var (_, email, pw) = await _api.CreateClinicWithAdmin();
        var admin = await _api.As(email, pw);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostJson("/api/v1/clinic/units", new { name = "Ünite 2", isActive = true, displayOrder = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostJson("/api/v1/clinic/units", new { name = "Ünite 3", isActive = false, displayOrder = 2 })).StatusCode);
        async Task<List<(Guid Id, string Name, int Order)>> Units() =>
            (await (await admin.GetAsync("/api/v1/clinic/units?includeInactive=true")).ReadAs<JsonElement>()).EnumerateArray()
            .Select(u => (u.GetProperty("id").GetGuid(), u.GetProperty("name").GetString()!, u.GetProperty("displayOrder").GetInt32())).ToList();
        var units = await Units();
        Assert.Equal(["Ünite 1", "Ünite 2", "Ünite 3"], units.Select(u => u.Name));

        // Pasif ünite dahil tüm liste gönderilir; sıra 0'dan yazılır.
        var res = await admin.PutJson("/api/v1/clinic/units/order", new { ids = new[] { units[2].Id, units[0].Id, units[1].Id } });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal([("Ünite 3", 0), ("Ünite 1", 1), ("Ünite 2", 2)], (await Units()).Select(u => (u.Name, u.Order)));

        // Eksik, tekrarlı veya yabancı id → reorder.mismatch; sıra değişmez.
        foreach (var ids in new[] { new[] { units[0].Id, units[1].Id }, new[] { units[0].Id, units[0].Id, units[1].Id },
                     new[] { units[0].Id, units[1].Id, Guid.NewGuid() } })
            Assert.Equal("reorder.mismatch", await (await admin.PutJson("/api/v1/clinic/units/order", new { ids })).ErrorCode());
        Assert.Equal(["Ünite 3", "Ünite 1", "Ünite 2"], (await Units()).Select(u => u.Name));

        // Başka kliniğin öğesi görünmez → mismatch; tedavi türleri ve hekimler de aynı uç noktayla sıralanır.
        var (_, email2, pw2) = await _api.CreateClinicWithAdmin();
        var other = await _api.As(email2, pw2);
        var otherUnit = (await (await other.GetAsync("/api/v1/clinic/units")).ReadAs<JsonElement>())[0].GetProperty("id").GetGuid();
        Assert.Equal("reorder.mismatch", await (await admin.PutJson("/api/v1/clinic/units/order",
            new { ids = new[] { units[0].Id, units[1].Id, otherUnit } })).ErrorCode());

        var tts = (await (await admin.GetAsync("/api/v1/clinic/treatment-types?includeInactive=true")).ReadAs<JsonElement>())
            .EnumerateArray().Select(x => x.GetProperty("id").GetGuid()).ToList();
        tts.Reverse();
        var reordered = await (await admin.PutJson("/api/v1/clinic/treatment-types/order", new { ids = tts })).ReadAs<JsonElement>();
        Assert.Equal(tts, reordered.EnumerateArray().Select(x => x.GetProperty("id").GetGuid()));

        var d1 = (await (await admin.PostJson("/api/v1/clinic/dentists", DentistBody("Dt. Bir"))).ReadAs<JsonElement>()).GetProperty("id").GetGuid();
        var d2 = (await (await admin.PostJson("/api/v1/clinic/dentists", DentistBody("Dt. İki"))).ReadAs<JsonElement>()).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await admin.PutJson("/api/v1/clinic/dentists/order", new { ids = new[] { d2, d1 } })).StatusCode);
        var dentists = await (await admin.GetAsync("/api/v1/clinic/dentists")).ReadAs<JsonElement>();
        Assert.Equal([d2, d1], dentists.EnumerateArray().Select(x => x.GetProperty("id").GetGuid()));

        // Yalnızca yönetici sıralar.
        var staff = await _api.CreateStaff(admin, "Receptionist");
        var receptionist = await _api.As(staff.Email, staff.Password);
        Assert.Equal(HttpStatusCode.Forbidden, (await receptionist.PutJson("/api/v1/clinic/dentists/order", new { ids = new[] { d1, d2 } })).StatusCode);
    }

    [Fact]
    public async Task Unit_treatment_mapping_from_unit_side_keeps_every_treatment_bookable()
    {
        var (_, email, pw) = await _api.CreateClinicWithAdmin();
        var admin = await _api.As(email, pw);
        var tts = await (await admin.GetAsync("/api/v1/clinic/treatment-types")).ReadAs<JsonElement>();
        var all = tts.EnumerateArray().Select(t => t.GetProperty("id").GetGuid()).ToList();
        var implant = tts.EnumerateArray().First(t => t.GetProperty("name").GetProperty("tr").GetString() == "İmplant").GetProperty("id").GetGuid();
        var unit1 = (await (await admin.GetAsync("/api/v1/clinic/units")).ReadAs<JsonElement>())[0];
        var u1 = unit1.GetProperty("id").GetGuid();
        Assert.Equal(all.Count, unit1.GetProperty("treatmentTypeIds").GetArrayLength()); // boş liste = tüm üniteler

        // Tek ünite varken bir tedaviyi çıkarmak o tedaviyi ünitesiz bırakır → reddedilir.
        var res = await admin.PutJson($"/api/v1/clinic/units/{u1}", new { name = "Ünite 1", isActive = true, displayOrder = 0, treatmentTypeIds = all.Where(x => x != implant) });
        Assert.Equal("unit.treatmentNeedsUnit", await res.ErrorCode());

        // İkinci ünite yalnızca implant için (cerrahi ünite); sonra implant Ünite 1'den çıkarılır.
        var u2 = (await (await admin.PostJson("/api/v1/clinic/units", new { name = "Cerrahi", isActive = true, displayOrder = 1, treatmentTypeIds = new[] { implant } })).ReadAs<JsonElement>());
        Assert.Equal(implant, Assert.Single(u2.GetProperty("treatmentTypeIds").EnumerateArray()).GetGuid());
        var upd = await (await admin.PutJson($"/api/v1/clinic/units/{u1}", new { name = "Ünite 1", isActive = true, displayOrder = 0, treatmentTypeIds = all.Where(x => x != implant) })).ReadAs<JsonElement>();
        Assert.DoesNotContain(upd.GetProperty("treatmentTypeIds").EnumerateArray(), x => x.GetGuid() == implant);

        var after = await (await admin.GetAsync("/api/v1/clinic/treatment-types")).ReadAs<JsonElement>();
        var imp = after.EnumerateArray().First(t => t.GetProperty("id").GetGuid() == implant);
        Assert.Equal(u2.GetProperty("id").GetGuid(), Assert.Single(imp.GetProperty("allowedUnitIds").EnumerateArray()).GetGuid());
        // Diğer tedaviler: Ünite 1 açık listede, cerrahi ünitede değil.
        var filling = after.EnumerateArray().First(t => t.GetProperty("name").GetProperty("tr").GetString() == "Dolgu");
        Assert.Equal(u1, Assert.Single(filling.GetProperty("allowedUnitIds").EnumerateArray()).GetGuid());
        // Son ünitesi çıkarılamaz.
        res = await admin.PutJson($"/api/v1/clinic/units/{u2.GetProperty("id").GetGuid()}", new { name = "Cerrahi", isActive = true, displayOrder = 1, treatmentTypeIds = Array.Empty<Guid>() });
        Assert.Equal("unit.treatmentNeedsUnit", await res.ErrorCode());
        // Liste verilmezse eşleme değişmez.
        var kept = await (await admin.PutJson($"/api/v1/clinic/units/{u2.GetProperty("id").GetGuid()}", new { name = "Cerrahi ünite", isActive = true, displayOrder = 1 })).ReadAs<JsonElement>();
        Assert.Single(kept.GetProperty("treatmentTypeIds").EnumerateArray());
    }
}
