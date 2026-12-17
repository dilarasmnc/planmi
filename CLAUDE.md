# PlanMi — Proje Rehberi (Claude ve geliştiriciler için)

PlanMi, Devora Yazılım Ltd. Şti. ürünü; diş poliklinikleri için online randevu ve klinik tanıtım
platformu. Faz 1 yalnızca diş klinikleri içindir; kod `ClinicType` ile başka klinik türlerine
genişleyebilir ama onlara özel özellik **eklenmez**.

## Çalışma kuralları
- Küçük adımlarla ilerle; her adım sonunda ne yapıldığını ve nasıl test edileceğini yaz.
- Her anlamlı adımda anlamlı commit (Conventional Commits: `feat:`, `fix:`, `chore:`, `test:`, `docs:`).
- Emin olunmayan kararda varsayım yapma, Dilara'ya sor.
- Kritik iş kurallarına test yaz: slot hesaplama, çakışma, yetkilendirme/tenant izolasyonu, bildirim tekrarı.
- Repo: `github.com/dilarasmnc/planmi`. `.env` asla commit edilmez.

## Teknoloji
- Backend: ASP.NET Core Web API **.NET 10 (LTS)**, EF Core, SQL Server (dev: Docker, canlı: Azure SQL)
- Frontend: React + Vite + **TypeScript**, react-router, react-i18next, TanStack Query
- Zamanlanmış işler: Azure Functions (isolated, Timer) → `PlanMi.Jobs` kütüphanesini tetikler
- Dosya: `IFileStorage` (Azure Blob / LocalDisk) · E-posta: `INotificationSender` → SMTP (MailKit) + Brevo
- AI: `IAiProvider` → Groq, hata/kota durumunda otomatik Gemini (`FallbackAiProvider`)
- Auth: backend JWT (access + rotating refresh token). **Static Web Apps yerleşik auth KULLANILMAZ.**
- Hedef: App Service F1 (CPU kotası) → kod hafif tutulur; ağır iş Functions'ta.

## Klasör yapısı
```
backend/src/PlanMi.Domain          entity, enum, LocalizedText
backend/src/PlanMi.Application     servisler, DTO, arayüzler (INotificationSender, IFileStorage, IAiProvider, ITenantContext, IClock)
backend/src/PlanMi.Infrastructure  EF Core DbContext + Migrations, Storage, Notifications, Ai implementasyonları
backend/src/PlanMi.Jobs            bildirim zamanlama/gönderme, KVKK saklama işleri (tetikleyiciden bağımsız)
backend/src/PlanMi.Api             controller, auth, rate limit, hata middleware
backend/src/PlanMi.Functions       yalnızca Timer tetikleyici
backend/tests/PlanMi.UnitTests     saf iş kuralları
backend/tests/PlanMi.IntegrationTests  WebApplicationFactory + Testcontainers SQL Server
frontend/src/{api,i18n,theme,components,features/*}
```

## Mimari kurallar
- **Tenant izolasyonu:** Klinik verisi içeren her entity `IClinicScoped` (ClinicId) uygular; EF global
  query filter ile otomatik filtrelenir. `ClinicId` **asla istemciden alınmaz**, JWT `clinic_id` claim'inden gelir.
  Filtreyi yalnızca süper admin platform endpoint'leri (`/api/v1/admin/*`) bilinçli olarak atlar.
- **Süper admin klinik erişimi:** `POST admin/clinics/{id}/view-session` kısa süreli token verir
  (`view_mode=readonly|edit`). Varsayılan salt okunur; `edit` için gerekçe zorunlu. Bu token ile yapılan
  **her istek** (okuma dahil) AuditLog'a yazılır. Readonly modda yazma istekleri 403.
- **Roller:** SuperAdmin, ClinicAdmin, Dentist, Receptionist. Hasta hesabı **yok**; hasta randevusunu
  süreli, tek amaçlı, hash'lenmiş token linkleriyle yönetir. Online randevu öncesi e-postaya 6 haneli kod gider.
- **Zaman:** DB'de her şey UTC; klinik `TimeZoneId` (varsayılan `Europe/Istanbul`). `IClock` ile test edilebilir.
- **Çok dillilik:** UI metinleri `frontend/src/i18n/locales/{tr,en}`; varsayılan TR. Klinik içeriği iki dilli:
  `LocalizedText` owned type → `Xxx_Tr`, `Xxx_En` NVARCHAR sütunları. E-postalar hastanın dilinde.
- **Hatalar:** Servisler `AppException` (NotFound/Forbidden/Validation/Conflict) fırlatır; middleware
  ProblemDetails + `errorCode` döner, frontend `errorCode`'u çevirir. Ayrıntılar loglanır, kullanıcıya gösterilmez.
- **Yapılandırma:** Tüm ayarlar ortam değişkeni (`.env.example`); Azure'a özel sabit yok. .NET'te `__` ayırıcı.
- **DB taşınabilirliği:** EF migration; SQL Server'a özel özellik (JSON sütun, temporal tablo vb.) yok. Guid PK.
- **Rate limit:** auth, public, AI ve OTP uç noktalarında ASP.NET RateLimiter.

## Yasal / KVKK kuralları (kritik)
- **Hasta yorumu/puanı YOK** (Sağlık Hizmetlerinde Tanıtım ve Bilgilendirme Faaliyetleri Hk. Yönetmelik).
  Bunun yerine **iç memnuniyet anketi**: randevu `Completed` olunca tek kullanımlık link; sonuçlar yalnızca
  klinik raporlarında, hiçbir public endpoint'te dönmez.
- **Fiyat herkese açık gösterilmez.** `Price` alanı yalnızca iç kullanım.
- AI içerik asistanı sistem prompt'u: abartısız, sağlık reklamı kurallarına uygun; teşekkür/memnuniyet
  ifadesi, fiyat, indirim, kampanya, "garanti" vb. vaat **yasak**. Taslak onaysız yayınlanmaz.
- AI tedavi önerisi: tanı/ilaç/tedavi tavsiyesi yok; yalnızca kliniğin tedavi listesinden seçer (çıktı
  backend'de doğrulanır). Kişisel veri (ad/telefon/e-posta) AI'a gitmez. Uyarı metni her zaman görünür.
  Acil belirti → "Acil randevu" + klinik telefonu. AI hatasında elle seçim ekranına düşülür.
- Hastadan yalnızca ad, telefon, e-posta. KVKK aydınlatma + açık rıza onayı zaman damgalı (ConsentRecords).
- Randevu notları ve şikâyet metni yalnızca o kliniğin personeline görünür; hastaya/public'e dönmez.
- **Saklama/silme:** klinik bazında hasta verisi saklama süresi; hasta silme talebi → anonimleştirme
  (randevu istatistikleri korunur, kimlik/iletişim/not/şikâyet silinir); şikâyet metinleri süre sonunda
  (varsayılan 365 gün) otomatik silinir. İşler `PlanMi.Jobs` içinde.
- **Hasta veri silme talebi (onaylı akış):** hasta e-postadaki güvenli linkten talep oluşturur →
  hastaya "talebiniz alındı" e-postası gider → talep klinik panelinde listelenir → personel onaylayınca
  anonimleştirme yapılır (red de mümkün, gerekçeli). DataSubjectRequests'te durum
  (Received/Approved/Rejected/Completed) ve tüm tarihler (talep, karar, tamamlanma) + karar veren personel tutulur.
- Saklama süresi varsayılanları (hasta verisi 120 ay, şikâyet metni 365 gün) MVP için onaylı;
  **canlıya geçiş öncesi hukukçu teyidi alınacak.**

## Güvenlik kuralları
- Repoda build çıktısı/.env olmaz: `scripts/check-no-build-output.sh` (CI: repo-hygiene.yml).
- Commit yazarı GitHub noreply adresidir; kişisel e-posta commit'lere girmez.
- İlk süper admin: Development'ta boşsa `admin@planmi.local` geliştirme hesabı; diğer ortamlarda
  `Seed__SuperAdminEmail/Password` zorunlu, geliştirme varsayılanları reddedilir ve uygulama başlamaz
  (`SuperAdminSeedPolicy`).

## Veritabanı (özet)
Platform: Clinics, Users, RefreshTokens, PasswordResetTokens, AuditLogs
Kaynaklar: Dentists, TreatmentTypes, DentistTreatmentTypes, Units, TreatmentTypeUnits, WorkingHours,
BreakTimes, TimeOffs, ReservedBlocks, ClinicOpeningHours
Randevu: Patients, ConsentTexts, ConsentRecords, EmailVerificationCodes, TreatmentSeries, Appointments,
AppointmentStatusHistory, AppointmentNotes, AppointmentAccessTokens (Manage/Survey), Notifications (DedupKey unique),
SatisfactionSurveys, DataSubjectRequests
Sayfa/AI: ClinicPages, ClinicPageSections, ClinicSocialLinks, GalleryImages, Faqs, AiContentDrafts

## İş kuralı varsayılanları (onaylı)
- Online randevu durumu klinik ayarı (varsayılan otomatik onay). Slot adımı 15 dk (klinik ayarı).
- "Fark etmez" → en erken boş hekim. Ünite hastaya sorulmaz, uygun olan atanır (TreatmentTypeUnits boşsa tümü).
- Hatırlatma: 24 saat + 2 saat (2 saat klinik ayarıyla kapatılabilir), 6 ay kontrol, sonraki seans.
- Hasta iptal/değişiklik sınırı klinik ayarı, varsayılan 24 saat.
- Çok seanslı tedavi: seri oluşturulur; seanslar hemen veya sonradan randevuya bağlanır; randevusuz seans
  yaklaşınca "sonraki seansınızı planlayın" hatırlatması.
- Bildirim gönderimi: 15 dk'da bir; durum Pending/Processing/Sent/Failed; en fazla 3 deneme; DedupKey ile tekrar yok.
- Harita: Leaflet + OpenStreetMap. SEO: react-helmet-async + API sitemap.

## Randevu kuralları (2.3)
Onaylı: çift randevu yasağı, mesai dışı onayı + işaret + kayıt, hastaya yalnızca müsait slot.
`(öneri)` ile işaretliler 2.3'te uygulanan varsayılanlardır; Dilara'nın onayı bekleniyor.
- **Çift randevu hiçbir koşulda yok:** aynı hekime veya üniteye örtüşen aktif randevu (Pending/Confirmed/
  Completed/NoShow) kaydedilemez. Kontrol + yazma tek işlemde: `IAppDbContext.InBookingTransactionAsync`
  (klinik satırına yazma kilidi + SERIALIZABLE). Aralıklar yarı açık: 10:00–10:30 ile 10:30–11:00 çakışmaz.
- **Mesai dışı:** personel (yönetici, hekim, sekreter) açık onayla (`allowOutsideWorkingHours=true`,
  arayüzde "mesai dışı, yine de kaydet") mesai/mola dışına randevu girebilir. Onaysız istek 409
  `appointment.outsideWorkingHours` alır. Randevu `IsOutsideWorkingHours` ile işaretlenir (takvimde görsel işaret),
  kim/ne zaman `AppointmentStatusHistory.OutsideWorkingHoursConfirmed` + AuditLog
  `appointment.outsideWorkingHoursOverride`'da tutulur. Onay; izin/tatili ve çift randevuyu **aşamaz**.
- `(öneri)` Acil blokları yalnızca `isEmergency=true` randevu kullanır. Mevcut randevunun üzerine acil blok tanımlanamaz.
- Hastalar online akışta **yalnızca müsait slotları** görür (SlotEngine.FindSlots; mesai dışı seçeneği yok).
- `(öneri)` Hekim rolü yalnızca kendi randevularını görür/oluşturur/taşır; durumu yalnızca Completed/NoShow yapabilir.
  Yönetici ve sekreter tüm hekimler için her işlemi yapar.
- `(öneri)` Durum geçişleri: Pending→Confirmed/Cancelled; Confirmed→Cancelled/Completed/NoShow; Completed↔NoShow (düzeltme);
  Cancelled son durumdur. Completed/NoShow randevu saati gelmeden işaretlenemez.
- Eşzamanlı düzenleme: her randevuda `Version` (Guid); eski sürümle gelen yazma 409 `appointment.stale`.
- `(öneri)` Personel 15 dk geriye dönük kayıt girebilir (kapıya gelen hasta); daha eskisi `appointment.inPast`.
- `(öneri)` Personel hasta kaydında ad + (telefon veya e-posta) zorunlu; online akışta üçü de zorunlu (3. aşama).
- `(öneri)` Hekimin tedavi listesi boşsa tüm tedavileri yapar; tedavinin ünite listesi boşsa tüm üniteler uygundur.

## Faz 1 kilometre taşları
1. Altyapı, kimlik doğrulama, roller, süper admin, audit log
2. Randevu motoru (kaynaklar, slot, çakışma, seri, acil blok, takvim, raporlar)
3. Klinik tanıtım sayfası, AI asistanları, hasta randevu akışı
4. Bildirimler (Functions), anket, KVKK saklama işleri, test, deploy

## Komutlar
```bash
docker compose up -d sqlserver mailpit        # bağımlılıklar
dotnet run --project backend/src/PlanMi.Api   # API (http://localhost:5080)
dotnet test backend/PlanMi.slnx                # testler (Docker gerekir)
cd frontend && npm run dev                    # http://localhost:5173
dotnet ef migrations add <Ad> -p backend/src/PlanMi.Infrastructure -s backend/src/PlanMi.Infrastructure -o Persistence/Migrations
```

## Durum
- [x] 1. aşama: altyapı, JWT auth (dönen refresh token, hesap kilidi), roller, süper admin + görüntüleme oturumu,
      audit log, personel yönetimi, TR/EN panel iskeleti, Docker, CI. Testler: 46 birim + 31 entegrasyon.
- [ ] 2. aşama: randevu motoru
  - [x] 2.1 klinik kaynakları (hekim, tedavi, ünite, çalışma planı, izin, acil blok, ayarlar)
  - [x] 2.2 slot motoru (`Application/Scheduling/SlotEngine`, saf fonksiyon, yarı açık UTC aralıklar)
  - [x] 2.3 randevu oluşturma/taşıma, çakışma kontrolü, durumlar, notlar, müsaitlik API'si (API; panel ekranı 2.4). Testler: 66 birim + 41 entegrasyon.
  - [ ] 2.4 çok seanslı seri, takvim UI (sürükle-bırak), raporlar

## Yapılacaklar (canlıya geçiş öncesi)
- [ ] Refresh token'ı localStorage'dan **httpOnly + Secure + SameSite cookie**'ye taşı (API ve web aynı üst
      alan adına alındığında; mobil istemci için body tabanlı akış korunur). MVP'de localStorage onaylı.
- [ ] Hedef tarihleri kilometre taşlarına işle (Dilara'dan bekleniyor).
- [ ] KVKK saklama süreleri için hukukçu teyidi al.
