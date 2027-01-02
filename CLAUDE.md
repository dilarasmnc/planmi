# PlanMi — Proje Rehberi (Claude ve geliştiriciler için)

PlanMi, Devora Yazılım Ltd. Şti. ürünü; diş poliklinikleri için online randevu ve klinik tanıtım
platformu. Faz 1 yalnızca diş klinikleri içindir; kod `ClinicType` ile başka klinik türlerine
genişleyebilir ama onlara özel özellik **eklenmez**.

## Devir notu (31.12.2026 — yeni oturum önce burayı okusun)
Proje Dilara'nın **Windows bilgisayarındaki yerel Claude Code oturumunda (VS Code eklentisi)** sürüyor (klasör:
masaüstünde `PlanMi_Proje`). Yeni oturum önceki konuşmayı görmez; bağlam bu dosya, README ve repodur. Kurulum: README → "Lokal
kurulum (Windows + VS Code)", demo: README → "Demo sunumu", bu bilgisayara özgü bilgiler: aşağıdaki "Windows notları".

**Durum.** Tamamlanan aşamalar: **1, 2, 3, 4.1, 4.2, 4.3** ve **4.4 hazırlığı** (Azure rehberi, `deploy.yml`, canlı ortam denetimleri, gece kuralı).
**Yerel Windows kurulumu tamam** (27.12.2026): .NET 10 SDK, Node.js 22, WSL 2, Docker Desktop, C# Dev Kit; `.env` örnek değerlerle, demo kliniği
kurulu. Aynı gün eklenenler:
- Ad çakışması düzeltmesi (`legalTextParser.ts`) ve bunu yakalayan denetim (`scripts/check-no-build-output.sh`); `.gitattributes` ile her yerde LF.
- Demo betikleri: `scripts/start-demo.ps1` (`-Reset`: `seed-demo`) ve `scripts/stop-demo.ps1` (veritabanı verisi silinmez).
- Windows CI (`.github/workflows/windows.yml`): backend birim testleri + frontend tsc/lint/Vitest/build. Deploy'un ön kontrolü bu iş akışını beklemez.
- Panel sayfaları ayrı paketlerde (ana paket 662 → 490 kB; "Tasarım" → "Panel paketleri").
- Süper admin özeti klinik uçlarını çağırmıyor (403 düzeltmesi); karşılamanın altında platform özeti var (`GET /admin/summary`: toplam/aktif/askıda
  klinik, tüm kullanıcılar, son **gerçek** KVKK gece işi ve hata sayısı; kuru çalıştırma sayılmaz). `e2e/roles.e2e.js` her rolün menüsündeki tüm
  sayfaları gezer: 4xx/5xx yanıt veya konsol hatası testi düşürür.
- Hesabı hekim profiline bağlı olmayan hekim Özet, Takvim, Çalışma planı ve Raporlar'da hata yerine açıklama görür (`useOwnDentist` +
  `DentistNotLinked`; 403 veren uçlar çağrılmaz, API davranışı değişmedi).
- npm, Playwright (1.66.1) ve System.IdentityModel.Tokens.Jwt küçük/yama güncellemeleri. Büyük sürümler bilinçli olarak bekliyor: @fontsource 6,
  .NET 11 paketleri (proje .NET 10 LTS'te), MailKit 5, Test.Sdk 18, coverlet 10, xunit.runner.visualstudio 4, xunit.v3.
- README görüntüleri `node e2e/screenshots.js` ile demo kliniğinden üretilir (önce `start-demo.ps1 -Reset`; README → "Ekran görüntülerini yenileme").
- **xunit.v3 geçişi (yalnızca plan; Dilara'nın kararıyla ertelendi, bkz. Yapılacaklar):** geçici kopyada denendi, 326 + 127 test geçti. .NET 10 SDK'da `xunit.v3` 4.x şimdiki `dotnet test`
  (VSTest) kipinde çalışmaz; `xunit.v3.mtp-off` 4.0.4 + `xunit.runner.visualstudio` 4.0.2 + iki test projesinde `OutputType=Exe` +
  `PlanMiFactory`'de `ValueTask` yeter, CI komutları değişmez. 242 yerde xUnit1051 uyarısı (CancellationToken) çıkar.

- **Oturum değişince önbellek temizliği (28.12.2026):** her oturum yeni bir `QueryClient` ile başlar, eskisi `clear()` edilir (Mimari kurallar →
  "İstemci oturumu"; `e2e/session.e2e.js`).
- **E2E ayrı veritabanında:** `cd e2e; npm run serve` → `PlanMiE2E`, API 5081, web 5174 (derlenmiş; Vite aynı projede ikinci dev sunucusuna izin vermez). Demo `PlanMi`, 5080/5173.
- **Sekmeler arası oturum (28.12.2026):** bir sekmede çıkış, giriş veya görüntüleme oturumu başlangıcı/bitişi diğer panel sekmelerini gizleyip
  yeniler (`api/tabSync.ts`; Mimari kurallar → "Sekmeler arası oturum"). Aynı anda yenilenen sekmelerin oturumu düşürmesi de düzeltildi.
- **Demo veritabanı sıfırlandı (28.12.2026, Dilara'nın onayıyla):** `PlanMi` ve `PlanMiE2E` silinip yeniden kuruldu; demoda yalnızca demo kliniği var.
- **Demo incelemesi (28.12.2026):** demo beş kullanıcı gözüyle gezildi (hasta TR mobil + EN masaüstü, yönetici, hekim, sekreter, süper admin); görüntüler
  repo dışında, Dilara'nın masaüstünde `PlanMi_Demo_Inceleme/index.html`.
- **Demo önerileri uygulandı (28.12.2026, Dilara'nın onayıyla):** acil / online kapalı tedavi kartında "Kliniği ara" (`PublicTreatmentDto.CanBookOnline`);
  takvim ve Özet'te hasta adı öncelikli; okunur denetim kayıtları; iptalden sonra "Yeni randevu al"; hasta tarafında tek terim "Tedavi / Treatment"; e-postada
  üstte klinik adı; şikâyet paneli kapalı gelir; yeni randevu formunda "Diğer seçenekler" + sabit Kaydet; Özet'teki onay bekleyen satır randevuyu açar.
  **Bilinçli olarak değişmedi:** AI uyarı metni ve AI aktarım onayındaki "randevu türü" (birebir onaylı, KVKK şablonunda da geçer; değişirse şablon sürümü yükselir).
- **Gerçek AI testi ve düzeltmeler (31.12.2026):** eski varsayılan modeller kapatılmıştı (HTTP 404). Yeni varsayılanlar `openai/gpt-oss-120b`
  (Groq, `reasoning_effort=low`) ve `gemini-3.5-flash-lite`; `.env`'de model satırı gerekmez. Acil listesi, içerik kuralları ve denetim genişletildi
  (3.6, 3.7). Demo `.env`'de `Ai__Provider=Groq` ile **gerçek AI** kullanır; E2E ve CI sahte sağlayıcıyla çalışır.

Testler: 432 birim + 148 entegrasyon + 31 Vitest + 15 E2E betiği + 157 mobil. Bağımlılıklarda bilinen güvenlik açığı yok (npm + NuGet, 27.12.2026).
Açık kodlama görevi yok.

**Faz 2 (Flutter personel uygulaması):** plan onaylandı (02.01.2027), F2.1 (kurulum, iskelet), F2.2 (oturum), F2.3 (randevular, okuma) ve F2.4 (durum ve onay) tamamlandı; F2.5'e ayrıca onayla geçilir → "Faz 2 planı (onaylandı)".

**Demo / Azure kararı (onaylı, Aralık 2026).**
- Şimdilik demo **yerelde** gösterilir: `docker compose up -d sqlserver mailpit` + `seed-demo` + API + web (README → "Demo sunumu"). Canlı demo yok.
- Sunum/satış yaklaşınca **Azure ücretsiz denemesi** açılır ve **30 gün demo** olarak kullanılır; abonelik **yükseltilmez**, hiçbir ücret
  ödenmez, kayıtta istenen kart dışında ödeme bilgisi girilmez. Rehber: `docs/azure-deploy.md` (başında "askıda" notu; uygulamadan önce
  portal adımları ve deneme koşulları yeniden doğrulanır). `deploy.yml` `AZURE_DEPLOY_ENABLED=true` olmadan çalışmaz; ikisi de repoda kalır.
- Satış olursa kurulum **müşterinin ücretli aboneliğine** aynı rehberle yapılır (B1, ücretli veritabanı, `NotificationsSchedule` 15 dk).
- **Ücretsiz canlı demo (Netlify + MonsterASP.NET) araştırıldı, vazgeçildi:** MonsterASP ücretsiz planının kullanım koşulları ticari
  kullanımı ve "production processing of personal data"yı yasaklıyor (ürün demosu ticari sayılır, ziyaretçiler gerçek e-posta girer);
  ayrıca ücretsiz planda HTTPS destek talebiyle açılıyor, yerel SMTP yok, uygulama ~20 dk boşta uyuyor (uygulama içi zamanlayıcı
  güvenilmez), yedek yok, 6 ay kullanılmayan hesap silinebiliyor. Hiçbir kod yazılmadı. Yan bulgu (ileride işe yarar): API Release
  derlemesi Linux'ta iş istasyonu GC + `DOTNET_GCHeapHardLimit` 96 MB + ReadyToRun + `DOTNET_TieredPGO=0` ile 12 E2E boyunca ~150 MB özel
  bellekte kaldı (varsayılan sunucu GC ile ~364 MB RSS). Bundan sonra ücretsiz barındırma seçilirken **önce kullanım koşulları**
  (ticari kullanım, kişisel veri) kontrol edilir.

**Açık kararlar (Dilara verecek; iş bunlar için beklemez):** alan adı ve e-posta göndericisinin o alan adına taşınması; Azure denemesinin
açılacağı tarih; kilometre taşı hedef tarihleri; ticari harita karo sağlayıcısı; CAPTCHA (canlıdan sonra); refresh token'ın httpOnly cookie'ye
taşınması (gerçek kliniklerde); B1 + ücretli veritabanı (satışta); hukukçu teyitleri ve diş hekimi gözden geçirmesi. Ayrıntılı liste:
aşağıdaki "Yapılacaklar".

## Çalışma kuralları
- **Önce doğrula, sonra plan sun, onaydan sonra kodla:** kod yazmadan önce yapılacakları (dosyalar, kararlar, testler) plan olarak sun ve
  Dilara'nın onayını bekle. Emin olunmayan kararda varsayım yapma, Dilara'ya sor. Kapsam dışında kendiliğinden yapılan bir değişiklik olursa
  raporda açıkça belirtilir.
- Küçük adımlarla ilerle; her adım sonunda **Türkçe** rapor: ne yapıldı ve nasıl test edilir.
- Her anlamlı adımda anlamlı commit (Conventional Commits, Türkçe açıklama: `feat:`, `fix:`, `chore:`, `test:`, `docs:`).
- **Geri alınamayan işlemlerde önce onay:** dosya/veri silme, veritabanı sıfırlama (`docker compose down -v`), `git push --force`, geçmişi
  yeniden yazma, dal silme, dış bir servise veri gönderme/yayınlama, ücret doğurabilecek her işlem (abonelik yükseltme, ücretli plan).
- **Gizli değerler** (şifre, anahtar, bağlantı dizesi, token) asla repoya, koda, loga, commit mesajına, ekrana/rapora yazılmaz ve sohbette
  **sorulmaz**; anahtarları Dilara kendisi girer (`.env`, Azure portalı, GitHub Secrets). `.env` asla commit edilmez; yalnızca `.env.example`
  (değişken adları, gizli olmayan örnekler). Loglarda e-posta adresi ve gizli değer yok (`SafeLog`).
- **Repo public:** kişisel e-posta adresleri (demo gönderici Gmail adresi dahil; yalnızca `Email__FromAddress` ortam değişkeninde) repoda,
  belgelerde ve testlerde geçmez. Commit e-postası GitHub noreply: `git config user.email "217093397+dilarasmnc@users.noreply.github.com"`.
- Repoda build çıktısı (bin/obj, dist) olmaz (`scripts/check-no-build-output.sh`).
- **Taşınabilirlik:** bir barındırma sağlayıcısına özel kod eklenip diğeri kaldırılmaz; yeni ortam yalnızca yapılandırmayla eklenir.
- Kritik iş kurallarına test yaz: slot hesaplama, çakışma, yetkilendirme/tenant izolasyonu, bildirim tekrarı.
- Repo: `github.com/dilarasmnc/planmi`. `.env` asla commit edilmez.
- **Push öncesi tam doğrulama (onaylı):** her push'tan önce yerelde backend testleri (`dotnet test`, birim + entegrasyon),
  frontend kontrolleri (`tsc -b`, `npm run lint`, `npm test`, `npm run i18n:check`, `npm run build`) ve **tüm** E2E betikleri
  (`cd e2e && npm test`) ile mobil denetimler (`dart format`, `flutter analyze`, `flutter test`) çalıştırılır; yalnızca hepsi geçerse push edilir. Bir seçici/metin değişince tüm betiklerde aranır.
- **Raporda CI durumu commit bazında** tablo olarak yazılır (her commit için iş akışları ayrı ayrı: Backend, Frontend, Windows,
  Mobile, Repo hygiene, E2E, Deploy); arada başarısız olan bir commit olduysa açıkça belirtilir; yol filtresi nedeniyle koşmayan iş akışı "koşmadı" diye yazılır.
- Testler başarısızsa çıktısıyla söylenir; atlanan adım varsa atlandığı yazılır.
- GitHub Actions sürümleri Node 24 çalışma zamanlı güncel ana sürümlerdedir (checkout v7, setup-dotnet v6, setup-node v7,
  upload-artifact v7, download-artifact v8, setup-java v6, cache v6); yükseltmede sürüm notlarındaki kırıcı değişiklikler kontrol edilir.

## Windows notları
Yerel ortamda karşılaşılan sorunlar ve çözümleri:

| Belirti | Neden | Çözüm |
|---|---|---|
| `0x800711C7` (derlenen DLL engellendi), Node.js kurulumunda `1603` | Akıllı Uygulama Denetimi (Smart App Control) imzasız dosyaları engeller | Bu bilgisayarda Dilara **kapattı**; Defender açık. Güvenlik ayarını Claude değiştirmez, Dilara'ya söyler |
| Web boş sayfa, `tsc` TS1149/TS1261 | Yalnızca harf büyüklüğüyle ayrılan dosya adları (`LegalText.tsx` / `legalText.ts`) Windows'ta aynı modüle çözülür | Farklı ad verilir; `check-no-build-output.sh` ve Windows CI yakalar |
| Yalnızca Windows'ta düşen metin testi | Git'in CRLF ile indirmesi | `.gitattributes` (LF; `.ps1/.cmd/.bat` CRLF). `core.autocrlf` değiştirilmez |
| `dotnet build` "dosya kullanımda" | API çalışırken DLL'ler kilitlidir | Önce `stop-demo.ps1` veya API penceresinde Ctrl+C |
| SQL Server konteyneri 137 ile kapanıyor | İmajın başlatma betiği kapanma sinyalini SQL Server'a iletmez | `stop-demo.ps1` sinyali konteynerin içinde gönderir; elle `docker compose stop` veriyi silmez ama zorla kapatır |
| Yeni kurulan program "bulunamadı" | Açık pencere eski PATH'i kullanır | Yeni pencere açılır (VS Code dahil) |

- PowerShell betikleri Windows PowerShell 5.1 ile çalışmalıdır: `&&`, `??` yok; Türkçe metin için dosya **UTF-8 BOM** ile kaydedilir.
- npm komutları betiklerde `npm.cmd` / `npx.cmd` olarak çağrılır (yürütme ilkesinden etkilenmez).
- E2E ortamı `cd e2e; npm run serve` ile açılır (`PlanMiE2E`, 5081/5174, yüksek limitler, sahte AI, yalnızca Mailpit); E2E ve deneme betikleri
  demo veritabanında **çalıştırılmaz** (`lib.js` denetler). `start-demo.ps1` `PlanMi` veritabanını normal limitlerle açar.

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
scripts/                           demo başlat/kapat (PowerShell), repo temizliği denetimi (bash)
mobile/                            Flutter personel uygulaması (Android; Faz 2)
e2e/                               Playwright uçtan uca betikleri (*.e2e.js, run.js; serve.js: yerel E2E ortamı; CI: e2e.yml); screenshots.js: README görüntüleri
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
- **Rate limit:** auth, public ve OTP uç noktalarında ASP.NET RateLimiter; dış AI çağrıları ayrıca `IAiQuota` ile sınırlı
  (tedavi önerisi IP başına, içerik asistanı klinik başına).
- **İstemci oturumu (`AuthContext`, `api/client.ts`):** giriş, çıkış, oturumun sona ermesi ve görüntüleme oturumu başlangıç/bitişinde eski
  `QueryClient` temizlenir ve yenisi kurulur (`key` ile tüm ekranlar yeniden kurulur). `clear()` tek başına yetmez: geç dönen bir kayıt yanıtını
  yeni hesabın önbelleğine yazabilir (testli). Modül düzeyinde `queryClient` veya kullanıcı verisi tutan değişken **eklenmez**. Oturum değişince
  `generation` artar, süren token yenilemesi yok sayılır. Sekme verisi `planmi.` önekli `sessionStorage` anahtarlarındadır, girişte ve çıkışta
  silinir; localStorage'da yalnızca refresh token, oturum işareti ve dil bulunur. Görüntüleme süresi dolunca ekran kendiliğinden kapanır.
- **Sekmeler arası oturum (`api/tabSync.ts`, `leaveForOtherTab`):** giriş, çıkış (oturumun sona ermesi dahil) ve görüntüleme oturumunun başlangıcı/bitişi
  BroadcastChannel ile, desteklenmezse `storage` olayıyla duyurulur. Diğer panel sekmeleri ve `?preview=1` sayfaları hemen gizlenir, verileri
  silinir, **tam yenilenir** (kaydedilmemiş form korunmaz): çıkışta `/login`, başka hesapta `/panel`; başka sekmedeki görüntüleme oturumu da kapanır.
  Hastanın açtığı sayfalar etkilenmez. Haberi kaçıran sekme localStorage `planmi.session` işaretini (rastgele, her girişte yeni) öne gelince, sayfa
  değişince ve token yenilemeden önce denetler. Token yenileme sekmeler arasında sıralıdır (Web Locks), çünkü sunucu iki kez kullanılan refresh
  token'da tüm oturumları iptal eder. Süresi dolan görüntüleme oturumu duyurulmaz (her sekme kendi süresini izler).
- **API:** `/api/v1` sürümlü REST; ileride mobil uygulama da aynı API'yi kullanır (cookie'ye bağımlı akış yok).
- **Taşınabilirlik:** Docker/docker-compose; dış servisler arayüz arkasında (`INotificationSender`, `IFileStorage`,
  `IAiProvider`); iş mantığı `PlanMi.Jobs`'ta. README'de "Başka bir sağlayıcıya taşıma" bölümü güncel tutulur.

## Tasarım
- Renkler: ana #8C7CF0, arka plan #F5F3FE, CTA #5B4FD1, ikincil #FFD9C2, metin #2A2A38.
- Fontlar: logo Dancing Script, diğer her yer Inter — **self-hosted** (@fontsource, harici CDN yok; onaylı).
- Mobil uyumlu; hasta randevu akışı en fazla 4–5 adım
  (şikâyet/tedavi → hekim veya "fark etmez" → tarih/saat → bilgiler + e-posta kodu → onay).
- **Tarih/saat biçimi tarayıcı dilinden bağımsızdır (onaylı):** saat her yerde 24 saat `SS:dd` (`TimeInput`);
  tarih TR'de `GG.AA.YYYY`, EN'de `DD/MM/YYYY` (`DateInput` = metin alanı + açılır ay takvimi, pazartesiden başlar;
  gösterim `features/calendar/time.ts` → `formatDate`/`formatDay`/`formatInstant`). `<input type="date|time">` kullanılmaz.
- **Sayı/yüzde biçimi:** arayüz diline göre, tüm yüzdeler `i18n/format.ts` → `formatPercent` üzerinden
  (TR `%28,6`, EN `28.6%`; değer yoksa "—"); sayılar `formatNumber`. Elle `%` birleştirilmez (Vitest: `format.test.ts`).
- **Mobil tablolar:** rapor tabloları ≤600px'te satır başına karta döner (`.card-table`, başlık gizli, hücreler
  `data-label` ile etiketli); E2E TR+EN'de yatay taşma olmadığını denetler.
- Panel menüsünde etkin öğe CTA zemininde beyaz metin (ana renk #8C7CF0 beyaz metinle AA kontrastı sağlamıyor; axe, 4.3).
  Projede `btn-primary` sınıfı **yok**: birincil düğme `btn btn-cta`, tehlikeli işlem `btn btn-danger`.
- **Panel paketleri:** panel sayfaları `App.tsx`'te `lazy` ile ayrı paketlerdedir (Suspense: `AppLayout`). Panel CSS'i ise `src/panel-styles.ts` ile
  ana pakette ve sabit sırada kalır, çünkü sayfalar birbirinin sınıflarını kullanır; yeni panel CSS dosyası oraya da eklenir. Yeni sürümden sonra
  eski paket bulunamazsa sayfa bir kez yenilenir (`main.tsx`, `vite:preloadError`). Ana paket 496 kB, uyarı sınırı 500 kB: yaklaşık 130 kB'ı TR/EN
  metinleridir; sınır yine aşılırsa ilk aday dil dosyalarını ayırmaktır.
- **Terimler:** hasta tarafında ve e-postalarda yalnızca "Tedavi" / "Treatment" ("işlem", "randevu türü" yazılmaz; istisna: birebir onaylı AI uyarısı ve AI
  onay metni). Hesap sayfası her yerde "Hesabım" / "My account". Gün düğmesi "29 Ara" / "29 Dec" (`booking/time.ts` → `monthShort`).
- **E-posta başlığı:** kliniğin gönderdiği e-postada üstte klinik adı, altta küçük PlanMi (`EmailTemplates.Layout(html, clinicName)`); platform e-postasında üstte PlanMi.
- **Denetim kaydı adları:** yeni işlem kodu eklenince `frontend/src/features/admin/auditActions.ts`'e TR/EN adı yazılır (`auditActions.test.ts` backend
  kaynağını tarar, eksikse düşer). Bilinmeyen kod ekranda kodun kendisiyle görünür; kod ve ham ayrıntı "Ayrıntı"da.
- Onay kutusu/radio `accent-color` = CTA (#5B4FD1). İkincil renk (#FFD9C2) yalnızca vurgu: kurulum adımları,
  "Mesai dışı" rozeti, dikkat isteyen sayı kutusu.
- **Sıralama:** kullanıcıya 1'den gösterilir, sayı alanı yok; yukarı/aşağı ok düğmeleri (hekim, ünite, tedavi türü).
  API: `PUT /clinic/{dentists|units|treatment-types}/order` + tüm öğelerin (pasifler dahil) id listesi; eksik/fazla/
  tekrarlı/yabancı id → `reorder.mismatch`. Yeni öğe listenin sonuna eklenir.
- **Randevu durum renkleri** (takvim + özet): sol kenar 4px + 1px çerçeve + arka plan tonu, blokta önce hasta adı, yanında kısa durum yazısı
  (onaylı hariç; dar sütunda yalnızca simge ✓ ✕ ?, yazı ekran okuyucuda ve ipucunda); onay bekliyor amber, onaylı mor, geldi yeşil, gelmedi kırmızı (ad üstü çizili), iptal gri taralı
  (takvimde "İptalleri göster" ile). Kontrast WCAG AA: metin ≥ 6.8:1, kenar/zemin ≥ 3.8:1.
- Dil: varsayılan **TR**, tarayıcı dilinden algılanmaz (onaylı); kullanıcı seçimi localStorage'da tutulur.
  Tüm metinler çevrilebilir; `npm run i18n:check` TR/EN anahtar eşitliğini denetler.

## Yasal / KVKK kuralları (kritik)
- **Hasta yorumu/puanı YOK** (Sağlık Hizmetlerinde Tanıtım ve Bilgilendirme Faaliyetleri Hk. Yönetmelik).
  Bunun yerine **iç memnuniyet anketi**: randevu `Completed` olunca tek kullanımlık link; sonuçlar yalnızca
  klinik raporlarında, hiçbir public endpoint'te dönmez.
- **Fiyat herkese açık gösterilmez.** `Price` alanı yalnızca iç kullanım; hiçbir public endpoint döndürmez.
- AI içerik asistanı sistem prompt'u: abartısız, sağlık reklamı kurallarına uygun; teşekkür/memnuniyet
  ifadesi, fiyat, indirim, kampanya, "garanti" vb. vaat **yasak**. Taslak onaysız yayınlanmaz.
- AI tedavi önerisi: tanı/ilaç/tedavi tavsiyesi yok; yalnızca kliniğin tedavi listesinden seçer (çıktı
  backend'de doğrulanır). Kişisel veri (ad/telefon/e-posta) AI'a gitmez. Uyarı metni her zaman görünür.
  Acil belirti → "Acil randevu" + klinik telefonu. AI hatasında elle seçim ekranına düşülür.
  Uyarı metni (birebir): "Bu bir tanı değildir, yalnızca uygun randevu türünü seçmenize yardımcı olur.
  Kesin değerlendirmeyi hekiminiz yapar."
- AI anahtarları yalnızca backend'de (ortam değişkeni); AI uç noktaları rate limit'li. İçerik asistanında
  hata olursa kullanıcıya hata mesajı gösterilir. İçerik taslakları TR/EN üretilebilir.
- Hastadan yalnızca ad, telefon, e-posta. KVKK aydınlatma + açık rıza onayı zaman damgalı (ConsentRecords).
  Röntgen ve hasta dosyaları **kapsam dışı**.
- **E-posta doğrulama kodu (onaylı):** online randevu kesinleşmeden önce hastanın e-postasına 6 haneli kod
  gönderilir; kod doğrulanmadan randevu oluşmaz. Kod hash'li ve süreli saklanır (EmailVerificationCodes),
  deneme sayısı sınırlı, OTP uç noktası rate limit'li (uygulama 3. aşamada).
- Randevu notları ve şikâyet metni yalnızca o kliniğin personeline görünür; hastaya/public'e dönmez.
- **Saklama/silme:** klinik bazında hasta verisi saklama süresi; hasta silme talebi → anonimleştirme
  (randevu istatistikleri korunur, kimlik/iletişim/not/şikâyet silinir); şikâyet metinleri süre sonunda
  (varsayılan 365 gün) otomatik silinir. İşler `PlanMi.Jobs` içinde.
- **Hasta veri silme talebi (onaylı akış):** hasta e-postadaki güvenli linkten talep oluşturur →
  hastaya "talebiniz alındı" e-postası gider → talep klinik panelinde listelenir → personel onaylayınca
  anonimleştirme yapılır (red de mümkün, gerekçeli). DataSubjectRequests'te durum
  (Received/Approved/Rejected/Completed) ve tüm tarihler (talep, karar, tamamlanma) + karar veren personel tutulur.
- **Saklama süreleri (klinik ayarı):** hasta verisi varsayılan 120 ay (izinli aralık 12–240 ay), şikâyet metni
  varsayılan 365 gün (30–3650 gün). MVP için onaylı; **canlıya geçiş öncesi hukukçu teyidi alınacak.**

## Süper admin kuralları
- Tüm klinikleri ve kullanıcıları yönetir (klinik oluştur/askıya al/aktifleştir, kullanıcı rol/aktiflik,
  şifre sıfırlama daveti). Askıya alınan kliniğin oturumları iptal edilir.
- Klinik paneline **varsayılan salt okunur** girer (view-session). Düzenleme modu için en az 10 karakterlik
  gerekçe zorunlu; gerekçe audit'e yazılır.
- Süper adminin klinik verisine eriştiği **her işlem** (okuma, yazma, engellenen istek) AuditLog'a yazılır:
  kim, ne zaman, ne yaptı (`admin.viewSession.read/write/blocked`). Platform işlemleri de audit'lidir.
- İlk süper admin: aşağıdaki "Güvenlik kuralları"ndaki seed politikası.

## Güvenlik kuralları
- Şifreler PBKDF2 ile hash'lenir (en az 10 karakter, harf + rakam); 5 hatalı girişte 15 dk kilit.
  Refresh token'lar hash'li saklanır, her kullanımda döner; yeniden kullanım tespitinde tüm oturumlar iptal
  (tek istisna: 5 dk içinde tek tekrar; "Faz 2 planı" → F2.2 sonucu).
- Rol tabanlı yetkilendirme; hiçbir klinik başka kliniğin verisini göremez (tenant filtresi + yazma koruması).
- Gizli bilgiler yalnızca ortam değişkeni / `.env`; `.env` asla commit edilmez (`.env.example` şablondur).
- CORS yalnızca `Cors__AllowedOrigins` içindeki origin'lere açık.
- Repoda build çıktısı/.env olmaz: `scripts/check-no-build-output.sh` (CI: repo-hygiene.yml).
- Commit yazarı GitHub noreply adresidir; kişisel e-posta commit'lere girmez.
- İlk süper admin: Development'ta boşsa `admin@planmi.local` geliştirme hesabı; diğer ortamlarda
  `Seed__SuperAdminEmail/Password` zorunlu, geliştirme varsayılanları reddedilir ve uygulama başlamaz
  (`SuperAdminSeedPolicy`).
- Canlı ortamda API, CORS/web adresi https değilse, örnek JWT anahtarıyla veya `Jobs__AllowManualKvkkRun=true` ile açılmaz
  (`ProductionSettings`, 4.4). Deploy yalnızca OIDC ile; repoda dağıtım parolası/token'ı yok.

## Veritabanı (özet)
Platform: Clinics, Users, RefreshTokens, PasswordResetTokens, AuditLogs
Kaynaklar: Dentists, TreatmentTypes, DentistTreatmentTypes, Units, TreatmentTypeUnits, WorkingHours,
BreakTimes, TimeOffs, ReservedBlocks, ClinicOpeningHours
Randevu: Patients, ConsentTexts, ConsentRecords, EmailVerificationCodes, TreatmentSeries, TreatmentSeriesSessions, Appointments,
AppointmentStatusHistory, AppointmentNotes, AppointmentAccessTokens (Manage/Survey/Unsubscribe/DataRequest), Notifications (DedupKey unique),
SatisfactionSurveys, DataSubjectRequests, JobRuns (platform: zamanlanmış iş çalıştırmaları)
Sayfa/AI: ClinicPages, ClinicPageSections, ClinicSocialLinks, GalleryImages, Faqs, AiContentDrafts

## İş kuralı varsayılanları (onaylı)
- Online randevu durumu klinik ayarı (varsayılan otomatik onay). Slot adımı 15 dk (klinik ayarı).
- "Fark etmez" → en erken boş hekim. Ünite hastaya sorulmaz, uygun olan atanır (TreatmentTypeUnits boşsa tümü).
- Hatırlatma: 24 saat + 2 saat (2 saat klinik ayarıyla kapatılabilir), 6 ay kontrol (varsayılan kapalı, yalnızca onay veren hastaya), sonraki seans.
- Hasta iptal/değişiklik sınırı klinik ayarı, varsayılan 24 saat.
- Çok seanslı tedavi: seri oluşturulur; seanslar hemen veya sonradan randevuya bağlanır; randevusuz seans
  yaklaşınca "sonraki seansınızı planlayın" hatırlatması.
- Bildirim gönderimi: 15 dk'da bir (demoda 10:05 + 18:05; zamanlanmış hasta e-postaları 21:00–10:00 arasında gitmez, 4.4); durum Pending/Processing/Sent/Failed/Skipped; kalıcı hatada en fazla 3 deneme (geçici hata ayrı, 4.1);
  DedupKey ile tekrar yok.
- **E-posta servisi (onaylı):** SMTP (MailKit) + **Brevo ücretsiz katman**; sağlayıcı yalnızca `Email__*` ortam
  değişkenleriyle değişir (lokalde Mailpit). `Email__Smtp__Username` verilirse `Email__Smtp__Password` zorunlu; eksikse
  uygulama veritabanına dokunmadan anlaşılır hatayla durur (`EmailOptionsValidator`); kullanıcı adı boşsa kimlik doğrulama yapılmaz. Onay/değişiklik/iptal e-postaları kuyruğa yazılıp commit sonrası
  anında gönderilir (başarısızsa kuyruktan yeniden denenir); hatırlatmalar Functions ile (4.1). E-postalar hastanın dilinde (TR/EN), iptal/değiştirme linkleri süreli ve tek amaçlı.
  `NotificationChannel` soyutlaması sayesinde ileride SMS eklenebilir (şimdilik yalnızca e-posta).
- **Harita (KVKK, onaylı):** varsayılan olarak **yüklenmez** (karo sunucusu ziyaretçi IP'sini görür); yerinde
  "Haritayı göster" düğmesi ve üçüncü taraf/IP notu, tıklanınca Leaflet tembel yüklenir, altında "üçüncü taraf hizmet"
  notu; seçim saklanmaz. "Yol tarifi al" her zaman görünür (Android `geo:`, iOS Apple Haritalar, masaüstü OSM yol tarifi;
  konum gizliyse adresle). Karo sağlayıcısı `VITE_MAP_TILE_URL/ATTRIBUTION/PROVIDER_NAME` (boşsa harita yok).
  OSM karo sunucusu yalnızca geliştirmede; E2E karoları yakalayıp yerel görselle yanıtlar.
- **"Randevu Al" (şartname md. 20, onaylı):** herkese açık sayfanın her yerinde: üst çubukta "Ara"nın yanında, mobilde
  ekranın altında sabit çubuk, online alınabilen her tedavi kartında "Bu tedavi için randevu al" (acil veya online kapalı tedavide yerine "Kliniği ara", `tel:`). Hepsi online randevu akışına gider
  (`links.ts` → `bookingTarget` → `/klinik/{slug}/randevu`, dil korunur); tedavi kartından gelince `?tedavi={id}` ile tedavi seçili.
- Harita kütüphanesi: Leaflet (atıf görünür, işaretçi resimsiz çember). SEO: React 19'un yerleşik `<title>/<meta>/<link>`
  etiketleri (react-helmet-async gerekmez) + JSON-LD `Dentist` (puan/yorum yok) + API site haritası + `robots.txt`.

## Randevu kuralları (onaylı)
- **Çift randevu hiçbir koşulda yok:** aynı hekime veya üniteye örtüşen aktif randevu (Pending/Confirmed/
  Completed/NoShow) kaydedilemez. Kontrol + yazma tek işlemde: `IAppDbContext.InBookingTransactionAsync`
  (klinik satırına yazma kilidi + SERIALIZABLE). Aralıklar yarı açık: 10:00–10:30 ile 10:30–11:00 çakışmaz.
- **Mesai dışı:** personel (yönetici, hekim, sekreter) açık onayla (`allowOutsideWorkingHours=true`,
  arayüzde "mesai dışı, yine de kaydet") mesai/mola dışına randevu girebilir. Onaysız istek 409
  `appointment.outsideWorkingHours` alır. Randevu `IsOutsideWorkingHours` ile işaretlenir (takvimde görsel işaret),
  kim/ne zaman `AppointmentStatusHistory.OutsideWorkingHoursConfirmed` + AuditLog
  `appointment.outsideWorkingHoursOverride`'da tutulur. Onay; izin/tatili ve çift randevuyu **aşamaz**.
- Hastalar online akışta **yalnızca müsait slotları** görür (SlotEngine.FindSlots; mesai dışı seçeneği yok).
- Acil bloklarını yalnızca `isEmergency=true` randevu kullanır. Mevcut randevunun üzerine acil blok tanımlanamaz.
- **Roller:** hekim yalnızca kendi randevularını görür/oluşturur/taşır, not ekler; durumu yalnızca
  Completed/NoShow yapabilir. Yönetici ve sekreter tüm hekimler için her işlemi yapar.
- **Durum geçişleri:** Pending→Confirmed/Cancelled; Confirmed→Cancelled/Completed/NoShow; Completed↔NoShow
  (düzeltme); Cancelled son durumdur. Completed/NoShow randevu saati gelmeden işaretlenemez.
- **Geriye dönük kayıt:** personel yalnızca **aynı gün** içinde (klinik saat dilimi) geriye dönük randevu
  girebilir/taşıyabilir (randevusuz gelen hasta). Önceki günler `appointment.inPast`. Başlangıcı geçmişte olan
  her kayıt/taşıma AuditLog'a `appointment.backdated` olarak yazılır.
- **Personelin hasta girişi:** ad + (telefon veya e-posta) zorunlu; online akışta üçü de zorunlu (3. aşama).
  E-posta yoksa randevu yanıtında `warnings: ["patient.noEmail"]` döner, arayüz
  "Bu hastaya hatırlatma gönderilemez" uyarısını gösterir.
- **KVKK onayı (personel girişi, online akışla aynı kurallar — onaylı):** "Hastaya aydınlatma metni bildirildi" kutusu
  (`informationNoticeConfirmed`) zorunlu (rıza değil), işaretlenmezse `appointment.consentRequired`; "Hasta açık rıza verdi"
  (`explicitConsent`) ayrı ve isteğe bağlı; şikâyet alanı yalnızca açık rıza işaretliyse açılır (API: oluşturma ve sonradan
  düzenlemede açık rıza yoksa `consent.complaintRequiresConsent`). ConsentRecords'a üç satır (aydınlatma, açık rıza, AI aktarımı
  = verilmedi), kanal Staff, işaretleyen kullanıcı, hasta, randevu ve zaman. (Eski geliştirme kayıtları düzeltilmedi — onaylı.)
- **Hekim–tedavi eşlemesi:** hekim yalnızca listesindeki tedavileri yapar. Yeni hekimde liste verilmezse tüm
  aktif tedavi türleri seçili gelir, yönetici istemediklerini kaldırır. Güncellemede liste verilmezse mevcut
  seçim korunur. **Boş liste = hiçbir randevu atanamaz** (`dentist.noTreatments`), panelde uyarı gösterilir
  (`hasNoTreatmentTypes`). Tedavinin ünite listesi boşsa tüm üniteler uygundur.
  Yeni tedavi türü oluşturulurken "Tüm hekimlere ekle" (`addToAllDentists`, arayüzde varsayılan işaretli;
  API'de verilmezse true) tüm hekimlerin listesine ekler.
- Eşzamanlı düzenleme: her randevuda `Version` (Guid); eski sürümle gelen yazma 409 `appointment.stale`.
- **Çok seanslı seri:** mevcut randevudan (randevu 1. seans olur) veya hasta + tedavi + hekim + ilk gün ile
  oluşturulur; yalnızca `IsMultiSession` tedavi türlerinde. Seans sayısı/aralığı verilmezse tedavi türü varsayılanı
  (2–20 seans, 1–365 gün). Seanslar `TreatmentSeriesSessions`'ta planlanan günle durur; randevu `seriesSessionId`
  ile bağlanır (hasta ve tedavi seriyle aynı olmalı, seans başına tek randevu). Seans randevusu iptal edilince
  bağ çözülür, seans yeniden planlanır. **Seri iptali:** `cancelFutureAppointments` zorunlu (varsayılan yok).
  Arayüz `futureAppointmentCount` > 0 ise "Bu seriye bağlı X gelecek randevu var, onlar da iptal edilsin mi?" sorar;
  evet → gelecek Pending/Confirmed randevular iptal edilir (gerekçe `series.cancelled`; hastaya iptal e-postası
  gider, 4.1), hayır → randevular olduğu gibi kalır. "Tamamlandı" saklanmaz,
  tüm seans randevuları Completed ise hesaplanır. Hekim yalnızca sorumlu olduğu serileri görür.

## 3. aşama kararları (onaylı)
- **Sayfa adresi:** yol tabanlı `/klinik/{slug}` (alt alan adı yok; kliniğe özel alan adı kapsam dışı).
- **KVKK metinleri:** Devora varsayılan şablonu verir, klinik düzenler; metinler **sürümlü** (ConsentTexts),
  hastanın onayladığı sürüm ConsentRecords'a yazılır.
- **Galeri:** yalnızca klinik/ekip/ortam görselleri; **tedavi öncesi/sonrası ve hasta görseli yasak**, panelde
  yükleme alanında kalıcı uyarı. Görseller içerik imzasıyla (magic bytes) doğrulanır; SVG kabul edilmez.
- **E-posta kodu:** 6 hane, 10 dk geçerli, 5 deneme, yeniden gönderim 60 sn'de bir, e-posta başına saatte en fazla 5 kod.
- **Online randevu sınırları (klinik ayarı):** en az X saat önce (varsayılan 2), en fazla Y gün sonra (varsayılan 60).
  Hasta başına en fazla 3 gelecek online randevu.
- **Tekrar gelen hasta:** aynı klinikte **e-posta + ad** (büyük/küçük harf, Türkçe İ/ı ve boşluk farkı normalize)
  eşleşirse mevcut hasta kaydına bağlanır; ad farklıysa aynı e-postayla **yeni** hasta açılır (aile aynı e-postayı
  paylaşabilir). Yalnızca e-postayla eşleştirme yapılmaz. Hastaya önceki kayıtlar hiçbir zaman gösterilmez.
- **Acil randevu:** acil belirtide yalnızca klinik telefonu gösterilir (online acil slot yok).
- **AI:** geliştirmede sahte sağlayıcı (`Ai__Provider=Fake`); gerçek Groq/Gemini testi Dilara'nın ortamında.
  Anahtarlar yalnızca `.env` (`.env.example`'da değişken adları).
- **AI içerik asistanı kapsamı:** Hakkımızda, tedavi açıklamaları, SSS, hekim özgeçmişi, SEO başlığı ve açıklaması.
- **KVKK onayları (online akış, onaylı):**
  - **Aydınlatma metni:** herkes için zorunlu "Okudum, bilgilendirildim" onayı (bilgilendirmedir, rıza değil).
  - **Açık rıza (şikâyet/sağlık verisi):** isteğe bağlı. Verilmezse şikâyet alanı ve AI tedavi önerisi kapalı kalır, hasta
    tedavi türünü elle seçer; randevu yine oluşur.
  - **AI aktarım onayı:** ayrı, varsayılan işaretsiz kutu: "Şikâyetimin, uygun randevu türünü önermek amacıyla yurt dışındaki
    bir yapay zekâ hizmetine gönderilmesine onay veriyorum." (açık rıza şablonunda da yer alır). Açık rıza olmadan verilemez.
    Onay yoksa şikâyet metni **hiçbir dış servise gitmez**. Gönderimden önce `Ai/PersonalDataScrubber` telefon, e-posta,
    bağlantı, tarih, IBAN, 7+ haneli numara ve hastanın adını yer tutucuya çevirir (birim testli); ad/telefon/e-posta alanları
    zaten gönderilmez.
  - **Kayıt:** ConsentRecords'ta onay türü başına **ayrı satır** (`InformationNoticeAcknowledged`, `ExplicitConsent`,
    `AiTransfer`), `Granted` ve gösterilen metin sürümü (`ConsentTextId`); verilmeyen isteğe bağlı onay da `Granted=false`
    ile yazılır. Personel formu da aynı üç satırı yazar (AI personel akışında sorulmaz → `Granted=false`).
- **Saklama süresi** son randevudan itibaren sayılır (onaylı; 4. aşama işi buna göre).
- **Şablon güncellemesi:** Devora şablonu yeni sürüme geçince (`ConsentTemplates.TemplateVersion`), metnini hiç düzenlememiş
  klinikler başlangıçta yeni şablondan yeni sürüme yükseltilir (`consentText.templateUpgrade` audit); düzenlenmiş metne dokunulmaz.
  Yükseltilen kliniğin yöneticisi panelin her sayfasında "KVKK şablonunuz güncellendi, lütfen inceleyin" uyarısını görür
  (`Clinic.ConsentTemplateUpgradedTo/AtUtc`, `GET /clinic/consent-texts/upgrade-notice`); "İnceledim, kapat" ile kapanır
  (`POST …/upgrade-notice/dismiss`, yalnızca yönetici, audit `consentText.templateUpgradeNoticeDismissed`).
- **Kötüye kullanım koruması:** herkese açık formlarda gizli honeypot alanı; IP başına kod gönderme ve randevu
  oluşturma limiti (amaç: formla rastgele adreslere e-posta gönderip e-posta kotasını tüketmeyi engellemek).

## 4. aşama kararları (onaylı)
- **Sıra:** 4.1 bildirimler → 4.2 anket → 4.3 KVKK işleri → 4.4 Azure deploy (Dilara'nın adımları için ekran ekran rehber;
  Dilara uygularken Claude kontrol eder).
- **E-posta göndericisi:** alan adı kararı ertelendi. Demoda gönderici Devora'nın Gmail adresi (Brevo ücretsiz planında gönderici olarak
  doğrulanır; spam'e düşebilir, demoda kabul). Adres ve görünen ad **yalnızca ortam değişkeninden** (`Email__FromAddress`, `Email__FromName`);
  kodda/repoda gerçek adres yok. Hasta e-postalarında görünen ad "{Klinik adı} · {FromName}" (ör. "Papatya Diş Kliniği · PlanMi"),
  **Reply-To kliniğin e-postası** (yoksa eklenmez); platform e-postaları (davet, şifre sıfırlama) yalnızca `FromName`.
- **Günlük gönderim sınırı (Brevo ücretsiz 300/gün):** sınır dolarsa e-postalar kuyrukta bekler ve sonra yeniden denenir; randevu işlemleri
  hiçbir zaman e-posta yüzünden başarısız olmaz.
- **Anket:** randevu "Geldi" (Completed) olunca **3 saat sonra**; bu an klinik saatiyle 21:00'den sonraya denk gelirse ertesi gün **10:00**
  (klinik saati). Sorular: 1–5 genel memnuniyet puanı + isteğe bağlı kısa yorum ("sağlık bilgisi yazmayın" uyarısıyla). Link **7 gün** geçerli,
  tek kullanımlık. Yorum, şikâyet metniyle **aynı saklama süresine** tabi.
- **KVKK işleri:** her gece **03:00 (Europe/Istanbul)**. Silme talebi: **7. günde** yöneticiye hatırlatma, **20. günde** süper admine bildirim
  (KVKK 30 günlük yanıt süresi). Süre dolsa bile **otomatik silme yok**; karar her zaman personelde. Panelde talebin kaç gündür beklediği görünür.
- **Azure:** bölge **West Europe**; App Service **F1** (gerçek kliniklere geçişte B1); Azure SQL ücretsiz teklif; özel alan adı şimdilik yok.
  README'de Azure bütçe uyarısı kurma adımı. Refresh token'ın cookie'ye taşınması gerçek kliniklere geçişe kalır (Yapılacaklar).
- **AI anahtarları:** Groq ve Gemini anahtarlarını Azure ayarlarına Dilara girer (sohbette paylaşılmaz).
- **Hukukçu teyidi:** demo için gerekmez; **gerçek hasta verisi girilmeden önce zorunlu** (Yapılacaklar).
- **4.1 ek kararlar (onaylı):**
  - **6 aylık kontrol hatırlatması** ticari elektronik ileti sayılabileceği için **önceden onay** gerekir: klinik ayarı **varsayılan kapalı**;
    açıkken bile yalnızca randevu alırken "Kontrol zamanım geldiğinde e-posta ile hatırlatılmak istiyorum" kutusunu (isteğe bağlı,
    varsayılan işaretsiz) işaretleyen hastalara. Aynı kutu personel formunda. Onay `ConsentRecords`'a ayrı satır (`CheckupReminder`).
    E-postada tek tıkla "bu hatırlatmaları almak istemiyorum" bağlantısı (yanıtla değil). Hukukçu listesinde kalır.
  - Hatırlatma yalnızca onaylı randevulara; **Özet sayfasında 24 saatten uzun süredir onay bekleyenler için yöneticiye uyarı.**
  - Son 24 saatte alınan randevuya 24 saat hatırlatması yok, **2 saat hatırlatması gider** (testle doğrulandı).
  - Sonraki seans daveti 7 gün kala, yalnızca o seansa henüz randevu verilmemişse. Personel işlemlerinde e-posta: ayar yok.
  - **Kuyruktaki alıcı adresi:** gönderilmiş/başarısız bildirim satırlarında 30 gün sonra temizlenir (4.3).
  - **Azure'da demo (4.4'te ayrıntı):** `seed-demo` yalnızca ayrı bir ortam değişkeniyle açıkça izin verilen ortamda çalışır; demo hesap
    şifreleri repodaki sabit değerden değil ortam değişkeninden gelir (repo public).

- **4.2 ek karar (onaylı):** anket yorumları raporda **isimsiz**: yalnızca **hafta** (TR "Aralık 2026, 3. hafta", EN "Week of 14 Dec"),
  hekim, puan, yorum. Hasta adı/iletişim bilgisi hiçbir anket ekranında ve anket API yanıtında yok. Anket sayfasında "Yorumunuz ve
  puanınız kliniğe isminiz olmadan iletilir." bilgisi.
- **4.3 kararları (onaylı):**
  - **A.** Randevu notları anonimleştirmede silinir.
  - **B.** Saklama süresi (son randevudan itibaren) dolan hasta gece işiyle **otomatik** anonimleştirilir; ancak **30 günlük ön bildirimden
    sonra**: yönetici panelinde "Önümüzdeki 30 gün içinde X hastanın verisi saklama süresi dolduğu için anonimleştirilecek" uyarısı ve
    hasta listesi. Gece işi hastanın listeye girdiği anı kaydeder (`Patient.RetentionNoticeAtUtc`); anonimleştirme süre dolmuş **ve**
    duyurunun üzerinden 30 gün geçmişse yapılır. Yeni randevu gelirse duyuru kalkar.
  - **C.** Onay kayıtları (`ConsentRecords`) kalır, IP silinir (onayın alındığının ispatı; hasta artık anonim).
  - **D.** Silme talebi onaylanınca hastanın gelecek randevuları sistemce "veri silme talebi" (`dataRequest.approved`) nedeniyle iptal edilir,
    saatler boşalır; ayrı iptal e-postası gitmez, hastaya giden tek "talebiniz tamamlandı" e-postası kaç randevunun iptal edildiğini söyler
    (alıcı anonimleştirmeden önce bildirim satırına yazılır). Onay penceresi gelecek randevuları listeler ve "Bu işlem geri alınamaz" der.
  - **E.** Gece işinin **kuru çalıştırma** modu (hiçbir şey değiştirmez, kalem başına sayı raporlar); süper admin panelinde son
    çalıştırmalar (tarih, tür, kayıt sayıları, hata var mı) ve "Kuru çalıştır" düğmesi. Gerçek çalıştırma Functions'ta 03:00'te;
    geliştirmede elle tetiklenir.
  - Talebin kabulü veya reddi hastaya e-postayla bildirilir (red gerekçesiyle). Otomatik silme yok; karar personelde.
  - **Yedekler:** Azure SQL otomatik yedekleri anonimleştirilen veriyi yedek saklama süresi dolana kadar tutar. KVKK şablonuna (2026.3)
    "yedeklerden en geç {yedek_saklama_gun} gün içinde kalkar" cümlesi; süre `DataRetention.BackupRetentionDays` (7) = Azure SQL PITR
    saklama süresi, uzun süreli yedek (LTR) kapalı. Hukukçu listesinde.
  - **4.3 ek karar (onaylı):** "veri silme talebi" nedeniyle (`dataRequest.approved`) iptal edilen randevular **iptal oranına katılmaz**
    (pay ve paydadan çıkar; günlük ve hekim iptal sayılarında da yok); raporda ayrı satır: "Veri silme nedeniyle iptal: X"
    (`ReportTotals.DataRequestCancelled`, yalnızca > 0 ise görünür). `Total` tüm randevuları sayar.
- **4.4 kararları (onaylı):** önce yalnızca hazırlık; Azure adımlarını Dilara `docs/azure-deploy.md`'den kendisi uygular, gizli değerleri
  portala ve GitHub Secrets'a kendisi girer (sohbette sorulmaz, repoya yazılmaz).
  - **Functions planı: Flex Consumption** (512 MB, always ready 0). Gerekçe: Microsoft'un önerdiği sunucusuz plan; Linux Consumption
    "legacy", 30.09.2028'de kapanıyor ve .NET 10 almıyor; on-demand modunda aylık ücretsiz kota var.
  - **Azure SQL ücretsiz teklif:** "Auto-pause the database until next month" (ücretli devam değil). Ücretsiz veritabanı 15 dk boşta
    kalınca duraklar (sabit) ve ayda 100.000 vCore saniyesi var → 15 dakikalık bildirim işi veritabanını hiç duraklatmaz, kota 2–3 günde
    biter. Bu yüzden bildirim zamanı uygulama ayarı **`NotificationsSchedule`** (Function App); demoda `0 5 7,15 * * *` (10:05 ve 18:05
    İstanbul), gerçek klinikte ücretli veritabanıyla `0 */15 * * * *`. KVKK işi sabit 03:00. Anlık e-postalar bu işi beklemez.
    Ücretsiz teklifte PITR 7 gün sabit, LTR yok (KVKK metniyle uyumlu; rehberde portaldan doğrulama adımı).
  - **Deploy:** `.github/workflows/deploy.yml`, **OIDC** (user-assigned managed identity + federated credential, `production` ortamı,
    rol: **yalnızca `rg-planmi-prod` kaynak grubunda** Contributor, abonelikte değil; federated credential yalnızca `production` ortamı); publish profile / SWA token'ı repoda yok (SWA anahtarı her çalıştırmada `az staticwebapp secrets
    list` ile okunur, maskelenir). Tetik: main'de E2E başarılı + aynı commit'in Backend/Frontend/Repo hygiene'ı (koştuysa) başarılı, veya
    elle. Repo değişkeni `AZURE_DEPLOY_ENABLED=true` olmadan işler atlanır (CI kırmızıya dönmez). Sıra: API (`/health` beklenir) →
    Functions + Web (CSP adresleri https/localhost değil/OSM değil denetimi; yayından sonra CSP ve HSTS başlığı denetimi).
    backend.yml/frontend.yml'deki eski publish profile deploy işleri kaldırıldı.
  - **Canlı ortam denetimi** (`Infrastructure/ProductionSettings`, Development/Testing dışında web sunucusu başlamadan; CLI komutları
    hariç): CORS ve `App__PublicWebUrl` yalnızca https, localhost/`.local`/joker yok, öğe yalnızca köken, web adresi CORS listesinde;
    `Jwt__SigningKey` örnek değer değil; `Jobs__AllowManualKvkkRun=false`. Hata → veritabanına dokunmadan çıkış kodu 1 ve değişken adı.
  - **Demo verisi canlıda:** `seed-demo` Development dışında yalnızca `Demo__AllowSeed=true` + `Demo__Password` ile (`DemoSeedPolicy`;
    repodaki geliştirme şifresi `DemoContent.DevPassword` reddedilir, şifre politikası); kurulumdan sonra bayrak silinir. Varsayılan süper
    admin yok (`SuperAdminSeedPolicy`, değişmedi).
  - App Service F1 kısıtları ve B1'e geçiş README'de; health check kapalı (CPU kotası).
  - **4.4 ek kararlar (onaylı):** `/health` veritabanına gitmez (kayıtlı kontrol yok); rehberde dış izleme (uptime) servisi /
    availability test / Health check kurulmaması uyarısı (diğer adresler veritabanını uyandırır, F1'de her uyanış açılışta veritabanına
    bağlanır). Süper admin ilk girişten sonra şifresini **Hesabım → Şifre değiştir** (`/panel/account`, tüm roller; `POST /auth/change-password`,
    tüm oturumları kapatır, görüntüleme oturumunda kapalı) ile değiştirir, sonra `Seed__SuperAdminPassword` silinir; süper admin varken
    Seed değişkenleri olmadan Production açılışı testli (`ProductionStartupTests`). Demo bildirim zamanı **10:05 + 18:05** (`0 5 7,15 * * *`).
    **Gece kuralı (onaylı):** zamanlanmış hasta e-postaları (24 sa ve 2 sa hatırlatması, sonraki seans, kontrol, anket) klinik saatiyle
    21:00–10:00 arasında gitmez; gönderim anında denetlenir (`Application/Notifications/QuietHours`, `NotificationDispatcher`), deneme
    sayılmadan 10:00'a ertelenir (`notification.quietHours`). Kod, onay, değişiklik, iptal ve silme talebi e-postaları anında gider. Ertelenen
    24 sa hatırlatmasına 10:00'da 2 saatten az kaldıysa `reminder.late` ile atlanır. Kaymalar rehberde "Bilinen sınırlar".

## Kişisel veri envanteri (tek liste)
Anonimleştirme/silmenin kapsadığı her yer. Yeni kişisel veri alanı eklenirse **önce bu tabloya** yazılır ve `PatientAnonymizer`/`KvkkJob`
ile testleri güncellenir. "Talep" = silme talebi onayı veya saklama süresi dolan hastanın anonimleştirilmesi (ikisi aynı `PatientAnonymizer`).

| # | Veri (yer) | Talep / saklama süresi dolunca | Periyodik (gece işi, 03:00) |
|---|---|---|---|
| 1 | Hasta adı, telefon, e-posta (`Patients`) | Ad "Anonim hasta", telefon/e-posta silinir, `IsAnonymized` | Saklama süresi (son randevudan, varsayılan 120 ay) + 30 gün ön bildirim |
| 2 | Şikâyet metni (`Appointments.ComplaintText`) | Silinir | Randevu tarihinden `ComplaintRetentionDays` (varsayılan 365) gün sonra |
| 3 | Anket yorumu (`SatisfactionSurveys.Comment`) | Silinir, **puan kalır** | Şikâyetle aynı süre |
| 4 | Randevu notları (`AppointmentNotes`) | Silinir | — |
| 5 | İptal nedeni (`Appointments.CancelReason`, `AppointmentStatusHistory.Reason`) | Serbest metin silinir, yalnızca sistem kodu kalır (`patient.cancelled`, `series.cancelled`, `dataRequest.approved`); iptal durumu ve tarihi kalır | — |
| 6 | Bildirim alıcı adresi (`Notifications.Recipient`) | Hemen silinir, bekleyenler "patient.anonymized" ile atlanır (talep sonucu e-postası hariç) | Gönderilmiş/başarısız/atlanmış satırlarda 30 gün sonra |
| 7 | Audit'te eski telefon/dil (`patient.online.update`) | Değerler silinir; kayıt (kim, ne zaman, ne yaptı) kalır | — |
| 8 | Hastanın kendi işlemlerindeki IP (`AuditLogs.IpAddress`, personel değil) | Silinir | — |
| 9 | Onay kayıtları (`ConsentRecords`) | **Satır kalır**, `IpAddress` silinir | — |
| 10 | E-posta doğrulama kodları (`EmailVerificationCodes`: e-posta + IP, kod hash'li) | Hastanın e-postasına ait olanlar silinir | Süresi dolduktan 1 gün sonra silinir |
| 11 | Hasta bağlantı belirteçleri (`AppointmentAccessTokens`: yönetim, anket, vazgeçme, silme talebi) | Silinir | Süresi dolduktan 30 gün sonra silinir |
| 12 | Randevu satırı (tarih, hekim, ünite, tedavi, durum, kaynak) ve anket puanı | **Kalır** (istatistikler: randevu sayısı, iptal/gelmeme oranı, doluluk, anket ortalaması değişmez; testli) | — |
| 13 | **Veritabanı yedekleri** (Azure SQL otomatik yedek, PITR) | Anonimleştirilen veri yedekte saklama süresi dolana kadar kalır; en geç **7 gün** içinde kendiliğinden kalkar (KVKK metninde yazılı) | Azure yönetir; LTR kapalı |
| 14 | **Mobil cihaz** (personel uygulaması, F2.2) | **Hasta verisi saklanmaz** (yalnızca bellekte); telefonda yalnızca şifreli refresh token ve dil seçimi durur | Çıkışta ve oturum bitince refresh token silinir |

## Faz 1 kilometre taşları
1. Altyapı, kimlik doğrulama, roller, süper admin, audit log
2. Randevu motoru (kaynaklar, slot, çakışma, seri, acil blok, takvim, raporlar)
3. Klinik tanıtım sayfası, AI asistanları, hasta randevu akışı
4. Bildirimler (Functions), anket, KVKK saklama işleri, test, deploy

## Faz 2 planı (onaylandı)
**Durum: onaylandı (Dilara, 02.01.2027); F2.1–F2.4 tamamlandı, F2.5 onay bekliyor.** Her aşamanın sonunda rapor verilip durulur, sonrakine onayla geçilir. Sürümler, boyutlar ve kurallar bu tarihte
resmî kaynaklardan okundu; "tahmini" yazanlar ölçülmedi. Faz 1'in 2.1–2.4 aşamalarıyla karışmasın diye aşamalar **F2.x** diye adlandırılır.

**Karar (Dilara):** Flutter ile **personel** uygulaması (yönetici, sekreter, hekim); hasta tarafı web'de kalır. Önce Android, mağaza yok, ücret yok;
iOS sonra. **İlk sürüm (önerilen kapsam):** giriş/çıkış, günün ve haftanın randevuları, randevu ayrıntısı, durum değiştirme, onay bekleyenler, TR/EN.
**2. sürüm:** yeni randevu, push bildirimi. Rol kuralları backend'dedir; uygulama yalnızca izin verilmeyen düğmeyi göstermez.

### Önce bilinmesi gereken üç nokta
1. **Uygulamanın bağlanacağı canlı API yok.** API yalnızca bu bilgisayarda çalışıyor. Çözüm: `adb reverse tcp:5080 tcp:5080`; telefon (USB veya kablosuz hata
   ayıklama) ve emülatör bilgisayarın API'sine `localhost` üzerinden ulaşır. API ağa açılmaz, güvenlik duvarı değişmez, şifre Wi-Fi'da açık gitmez.
   Bilgisayardan bağımsız kullanım ancak https bir sunucuyla (Azure denemesi veya müşterinin aboneliği) mümkündür.
2. **APK'yı telefona doğrudan kurmak 2027'de zorlaşıyor.** Google geliştirici doğrulamasını 2027'de tüm ülkelere yayıyor (Türkiye için kesin gün bulunamadı):
   - **ADB ile kurulum** doğrulama istemez, ücretsizdir: geliştirme ve demo için **önerilen yol**.
   - "Advanced flow": telefonda geliştirici modu + yeniden başlatma + bir kez 24 saat bekleme; sonra doğrulanmamış APK uyarıyla kurulur. Ücretsiz.
   - Ücretsiz "limited distribution" hesabı (en fazla 50 cihaz) hobi/öğrenci içindir, "ticari amaç yok" diye tarif edilir; PlanMi'ye **uygun görünmüyor**.
   - Tam hesap 25 USD ister: şimdi **yapılmaz**, satışta yeniden karara bağlanır.
3. **Mevcut refresh kuralı mobilde kullanıcıyı haksız yere oturumdan atabilir** (aşağıda "Backend", madde 1).

### 1. Kurulum (onaydan sonra)
Bilgisayar: 118 GB boş disk, 16 GB RAM, Ryzen 7 6800H. Flutter, Java ve Android SDK kurulu değil. Hepsi ücretsiz.

| Ne | Sürüm | İndirme | Kaynak |
|---|---|---|---|
| Flutter SDK (Dart dahil; zip, `C:\dev\flutter`, SHA-256 denetlenir) | 3.50.4 stable | 1,9 GB | `storage.googleapis.com/flutter_infra_release` (docs.flutter.dev) |
| Android Studio (JDK dahil; Flutter'ın resmî yolu) | 2026.2.3.7 | 1,5 GB | winget `Google.AndroidStudio` |
| Android SDK: platform 36, build-tools 36, platform-tools (adb), cmdline-tools | API 36 | ~0,3 GB | Android Studio → SDK Manager (`dl.google.com`) |
| NDK 28.2 (Flutter 3.50'nin varsayılanı) + CMake | 28.2.13676358 | ~0,8 GB | aynı |
| Emülatör + Android 16 görüntüsü (`google_apis`, x86_64) | API 36 | 0,45 + 1,9 GB | aynı |
| Gradle ve paket önbelleği (ilk derlemede) | — | ~1–2 GB (tahmini) | services.gradle.org, Maven, pub.dev |
| VS Code Flutter + Dart eklentileri | güncel | küçük | VS Code Marketplace |

- Toplam ~8–9 GB indirme; diskte ~20–25 GB (tahmini).
- **"Windows Hypervisor Platform" kapalı**, hızlı emülatör için açılmalı: yönetici izni + yeniden başlatma. WSL 2 ve Docker ile birlikte çalışır. Dilara açar.
- Android SDK lisanslarını Dilara okuyup kabul eder. Flutter ve Android Studio'nun kullanım istatistikleri kapatılır. Defender'a istisna eklenmez.
- Docker + emülatör + VS Code birlikte 16 GB RAM'i zorlayabilir; gerçek telefon hem daha hafif hem daha gerçekçidir. Yalnızca telefon seçilirse
  emülatör (~2,3 GB) ve yeniden başlatma gerekmez, ama yerel E2E için telefon bağlı olmalıdır.

### 2. Repo ve CI
- `mobile/` (`flutter create --platforms=android`; iOS klasörü sonra). Yapı: `lib/{api,auth,l10n,theme,features/*}`, `test/`, `integration_test/`.
- Uygulama kimliği `com.devora.planmi.staff`; gerçek dağıtımdan sonra değiştirilemez.
- `.github/workflows/mobile.yml` (`mobile/**`, `ubuntu-latest`; public repoda ücretsiz): biçim denetimi, `flutter analyze`, `flutter test`, TR/EN anahtar eşitliği,
  APK derlemesi. Flutter resmî depodan sabit sürüm etiketiyle alınır ve önbelleklenir; üçüncü taraf action yok.
- **APK CI'dan yayınlanmaz:** repo public olduğu için artifact'i giriş yapmış herkes indirebilir. CI yalnızca derlendiğini kanıtlar.
- **İmza anahtarı** repo dışındadır; Dilara üretir, yedekler ve şifresini kendisi girer. Kaybolursa mevcut kurulum güncellenemez. `*.jks`, `*.keystore`, `key.properties`
  `.gitignore`'a ve `check-no-build-output.sh`'ye eklenir. `deploy.yml` mobil işe bağlanmaz.

### 3. Mimari

| Konu | Öneri | Neden |
|---|---|---|
| Durum yönetimi | `flutter_riverpod` 3 | Web'deki "her oturumda yeni `QueryClient`" kuralının karşılığı: oturum değişince `ProviderScope` yeniden kurulur, eski veri gider |
| Gezinme | `go_router` | Giriş yönlendirmesi tek yerde |
| API istemcisi | `http` + küçük `ApiClient` (`client.ts` ile aynı davranış) | Uç sayısı az; kod üretimi ve ağır bağımlılık gerekmez |
| Token | Refresh: `flutter_secure_storage` (Android Keystore); access: yalnızca bellek | Web'le aynı ayrım |
| Saat | `timezone`; saatler **klinik** saat diliminde | Telefonun saat dilimi farklı olabilir |
| Dil | Flutter `gen-l10n` (ARB), varsayılan TR, seçim cihazda; `SS:dd`, `GG.AA.YYYY` / `DD/MM/YYYY` | Mevcut biçim kuralları |

- **Refresh sıralı:** aynı anda gelen 401'ler tek yenilemeyi bekler; yeni token **diske yazıldıktan sonra** kullanılır; oturum yalnızca 400/401/403'te silinir; `generation`
  sayacı geç dönen yanıtı yok sayar. Arka planda iş veya ikinci isolate yoktur.
- **Hata:** `errorCode` → TR/EN metin; bilinmeyen kod genel mesaj, bilinmeyen enum değeri çökme değil "bilinmiyor".
- **Çevrimdışı:** ekrandaki veri "bağlantı yok, son güncelleme SS:dd" bandıyla kalır; yazma kapalıdır, kuyruğa alınmaz. Diske yazılmadığı için uygulama yeniden açılınca
  çevrimdışı veri yoktur.
- **Yazma isteği kendiliğinden tekrarlanmaz:** yanıt kaybolursa randevu yeniden okunur ve gerçek durum gösterilir. 409 `appointment.stale` → yenile ve bilgilendir.
- **Durum düğmeleri:** sekreter/yönetici onayla, iptal, geldi, gelmedi; hekim yalnızca geldi/gelmedi. İptal onay penceresi ister. Onay ve iptal hastaya **e-posta
  gönderir**, "Geldi" anket başlatır; ekranda yazar.
- **Süper admin** mobilde desteklenmez: girişte açıklama gösterilir, token hemen iptal edilir. Hekim profiline bağlı olmayan hekim web'deki açıklamayı görür.

**Backend.** API büyük ölçüde yeterli. Çerez kullanılmıyor: refresh token **zaten istek gövdesinde** taşınıyor, CORS mobil uygulamayı etkilemez. Gerekenler:
1. **Kayıp yenileme yanıtı (önerilir, güvenlik kararı).** Sunucu token'ı değiştirip yanıt telefona ulaşmazsa telefon eski token'ı yeniden gönderir; sunucu bunu çalınma sayıp
   **web dahil tüm oturumları** kapatır. Öneri: değiştirilmiş token, ancak (a) değişimin üzerinden en fazla **5 dakika** geçmişse ve (b) yerine verilen token hiç
   kullanılmamışsa bir kez daha kabul edilir; yerine verilen iptal edilir, yenisi verilir ve iptal edilen token bu haktan yararlanamaz. Çıkış, şifre değişikliği veya
   yönetici işlemiyle iptal edilen token hiç kabul edilmez.
   **Güvenlik etkisi:** eski token'ı ele geçiren biri en fazla 5 dakikalık pencerede oturum alabilir. Gerçek kullanıcı da yenilemeye çalışınca iptal edilmiş token görülür ve tüm
   oturumlar yine kapanır: tespit kalkmaz, en fazla bir access token ömrü (15 dk) gecikir; gerçek kullanıcı hiç yenileme yapmazsa tespit de olmaz. Kural web için de
   geçerli olur. `Refresh_token_rotates_and_reuse_revokes_all_sessions` testi bugün hemen tekrarı da reddettiği için bilinçli olarak değişir; yeni testler: pencere içi,
   pencere dışı, yerine verilen kullanılmış, çıkıştan sonra, eşzamanlı iki istek.
   Alternatif: değiştirmemek; zayıf ağda ara sıra tüm cihazlardan çıkış kabul edilir.
2. **Onay bekleyenler ucu:** `GET /clinic/appointments/pending` (gelecekteki Pending, tarihe göre, sınırlı sayıda, mevcut rol süzgeciyle). Bugünkü liste 42 günle sınırlı, online
   randevu 365 güne kadar açılabiliyor; Özet'teki liste yalnızca yöneticiye ve 24 saati geçenlere ait.
3. **Cihaz kaybı:** "Tüm cihazlardan çıkış" (kendi hesabı) ve yöneticinin personel satırında "Oturumlarını kapat" (audit'li), web panelinde.

Veritabanı değişikliği beklenmiyor. Sonraki API değişiklikleri **ekleyici** olmalı; telefondaki eski APK kendiliğinden güncellenmez (zorunlu sürüm denetimi 2. sürümde).

### 4. Güvenlik ve KVKK
- **Hasta verisi telefona yazılmaz:** yalnızca bellekte; diskte yalnızca refresh token ve dil. Çıkışta ve oturum bitince silinir. Çökme/analitik servisi yok, loglarda hasta
  verisi ve token yok. `allowBackup=false` ve cihazdan cihaza aktarım kapalı.
- **Ekran görüntüsü:** `FLAG_SECURE` ile görüntü, kayıt ve "son uygulamalar" önizlemesi kapalı. Ekran yansıtmayı da engeller; yalnızca kurgusal veriyle çalışan demo
  derlemesinde kapatılabilir.
- **Uygulama kilidi:** açılışta ve 5 dakika arka planda kalınca telefonun kendi kilidi (parmak izi/yüz/PIN, `local_auth`). Kilit ekranı olmayan telefonda oturum saklanmaz,
  her açılışta şifre istenir.
- **Oturum süresi:** access 15 dk, refresh 14 gün; bugün her yenilemede uzar, yani düzenli kullanılan telefon süresiz açık kalır. İlk sürümde uygulama kilidi bunu dengeler;
  90 günlük mutlak üst sınır gerçek kliniklere geçişte gelir (Yapılacaklar).
- **Cihaz kaybı:** (1) kullanıcı web'de şifresini değiştirir veya "Tüm cihazlardan çıkış" der, (2) ulaşamıyorsa yönetici oturumlarını kapatır, (3) alınmış access token en
  fazla 15 dk daha çalışır, (4) telefon açık ve kilitsizse veri görünür: klinik KVKK ihlali değerlendirmesi yapar (hukukçu).
- **Ağ:** yayın derlemesi yalnızca https; `http://localhost` yalnızca geliştirme/demo derlemesinde.
- **Telefonla arama** numarayı telefonun arama geçmişine yazar: uygulamanın silemeyeceği tek iz. Düğme ayrıntı ekranında bulunur (onaylı).
- **Envanter:** yeni kişisel veri alanı yok. F2.2'de tabloya "mobil cihaz: hasta verisi saklanmaz" satırı eklenir. Hukukçu listesine: personelin **kişisel telefonundan**
  hasta verisine erişmesi ve klinik içi kullanım kuralı. APK hasta verisiyle kullanılmadan önce bu teyit alınır.

### 5. Test
- **Birim:** `ApiClient` (sıralı yenileme, 429/5xx'te oturum korunur, geç yanıt), saat dilimi, biçimler, role ve duruma göre düğmeler, hata kodları.
- **Widget:** her ekran TR + EN, yükleniyor/boş/hata/çevrimdışı; büyük yazı boyutu, dokunma alanı ve kontrast (Flutter'ın erişilebilirlik denetimleri).
- **Backend:** yeni uç ve refresh kuralı için entegrasyon testleri (rol, tenant izolasyonu).
- **E2E:** Flutter'ın kendi `integration_test` paketi (ücretsiz, ek araç yok), `npm run serve` ortamına (`PlanMiE2E`, 5081) karşı; kurgusal veri, demo veritabanı değil.
  Senaryolar: üç rolle giriş, onay, geldi/gelmedi, iptal, çıkış sonrası veri kalmaması, başka kliniğin randevusu. Parmak izi penceresi elle denenir.
  Maestro (ücretsiz) yedek seçenektir; belgelerinde Android 15/16 desteği net değil, bu yüzden ilk tercih değil.
- **CI'da emülatör E2E** ilk sürümde yok (yavaş, kararsız olabilir); yerelde push öncesi koşar. F2.5'te yeniden değerlendirilir.

### 6. Aşamalar
Süreler **Claude'un çalışma süresi** (kod + derleme + test) için kaba tahmindir; indirme, Dilara'nın adımları ve onay beklemeleri hariç.

| Aşama | Çıktı | Tahmin |
|---|---|---|
| F2.1 Kurulum ve iskelet | Araçlar kurulu, `mobile/` boş uygulama telefonda/emülatörde açılıyor, `mobile.yml` yeşil, README kurulum bölümü | 30–60 dk |
| F2.2 Backend + oturum | Refresh kuralı, onay bekleyenler ucu, oturum kapatma (web paneli dahil); mobil giriş/çıkış, güvenli saklama, TR/EN, hata altyapısı | 1–2 saat |
| F2.3 Randevular (okuma) | Gün ve hafta listesi, hekim süzgeci (yönetici/sekreter), ayrıntı, çevrimdışı bandı | 1–1,5 saat |
| F2.4 Durum ve onay | Durum değiştirme, iptal, onay bekleyenler, 409 ve kayıp yanıt davranışı | 45–90 dk |
| F2.5 Güvenlik, E2E, demo | Uygulama kilidi, `FLAG_SECURE`, erişilebilirlik, E2E, imzalı APK, demo betiğine telefon adımı | 1–2 saat |
| F2.6 (2. sürüm, ayrı plan) | Yeni randevu, push (FCM: Google'a veri aktarımı, içerikte hasta adı olmaz), sürüm denetimi; iOS için Mac ve Apple hesabı (ücretli) | planlanmadı |

Her aşama sonunda rapor verilir, sonraki aşamaya onayla geçilir. F2.1'de Dilara'nın payı: kurulum onayı, lisanslar, bir yeniden başlatma, telefonda hata ayıklamayı açmak.

### 7. Kararlar (onaylı, 02.01.2027)
1. **Cihaz:** emülatör + telefon; en düşük Android 8 (API 26). F2.1 yalnızca emülatörle yapıldı; Dilara telefonu sonraki bir aşamada bağlayacak (Android sürümü o zaman).
2. **APK kurulumu:** şimdilik yalnızca ADB.
3. **Refresh kuralı:** 5 dakikalık tek seferlik tolerans, "Backend" madde 1'deki testlerle birlikte (F2.2).
4. **Cihaz kaybı:** "Tüm cihazlardan çıkış" ve yöneticinin personel oturumlarını kapatması ilk sürümde (F2.2).
5. **Uygulama kilidi** zorunlu, 5 dakika. Oturuma 90 günlük mutlak üst sınır gerçek kliniklere geçişte (Yapılacaklar).
6. **Ekran görüntüsü engeli** açık; yalnızca demo derlemesinde kapalı.
7. **Ayrıntı ekranında** şikâyet, notlar ve telefonla arama düğmesi görünür; şikâyet ve notlar dokununca açılır.
8. **Uygulama kimliği** `com.devora.planmi.staff`, telefonda görünen ad "PlanMi Klinik".

**Kurulum kuralları (onaylı):** indirmelerde SHA-256 doğrulanır; Windows ayarını, lisans kabulünü ve telefondaki USB hata ayıklamayı Dilara yapar; kullanım
istatistikleri kapalı; Defender'a istisna eklenmez.

**F2.1 sonucu:** `mobile/` iskeleti Android 16 emülatöründe (`planmi_api36`) açılıyor; `mobile.yml` eklendi; kurulum README → "8) Mobil uygulama".
- SHA-256: Flutter ve Android Studio resmî değerle eşleşti, Gradle `distributionSha256Sum` ile kilitli. Google, Android SDK paketlerinde yalnızca **SHA-1** yayımlar.
- `sdkmanager` artık `android` CLI'dır: lisans onayı **sormaz**, `android-sdk-license` kaydını kendisi yazar; yeni paket kurmadan önce Dilara'ya söylenir.
  Varsayılan olarak istatistik gönderir; `~/.androidrc` içindeki `--no-metrics` kapatır. Emülatör `-no-metrics` ile başlatılır. `android init` çalıştırılmaz.
- Flutter 3.50'de Material bileşenleri ayrı pakettedir: `package:material_ui/material_ui.dart` (`flutter/material.dart` değil).
- `lib/l10n/*.dart` üretilir, repoda yoktur; TR/EN eşitliğini `l10n_parity_test.dart` denetler. Inter fontu ve uygulama simgesi henüz yok (Flutter varsayılanı).
- Gradle eksik SDK paketini **sormadan kurar** (F2.2'de `flutter_secure_storage` için Platform 35); yeni eklenti eklenince Dilara'ya söylenir.
- Emülatör + Docker + Gradle birlikte 16 GB RAM'i doldurur (boş 0,8 GB): tam doğrulamadan önce emülatör kapatılır, `gradlew --stop` çalıştırılır.

**F2.2 sonucu (02.01.2027):**
- **Refresh toleransı** (`AuthService.RotateAsync`, `RefreshRetryWindow` 5 dk; web dahil): değiştirilmiş token, yerine verilen hiç kullanılmamışsa bir kez daha
  kabul edilir, yerine verilen iptal edilir. İkinci deneme, 5 dk sonrası, yerine verilen kullanılmışsa veya çıkış/şifre/yönetici iptali → tolerans yok. Yenileme
  ve tüm iptaller kullanıcı satırı kilidiyle sıralıdır (`IAppDbContext.InSessionTransactionAsync`). Migration yok. Audit: `auth.refreshRetry`, `auth.refreshReuse`.
- **Yeni uçlar:** `POST /auth/logout-all` (görüntüleme oturumunda 403; audit `auth.logoutAll`), `POST /clinic/staff/{id}/revoke-sessions` (yönetici; audit
  `clinic.staff.revokeSessions`), `GET /clinic/appointments/pending` (en fazla 100 + toplam; arayüzü F2.4'te). Kapatılan cihazda açık ekran en geç 15 dk (access
  token ömrü) çalışır; web metinlerinde yazar. Web: Hesabım → "Tüm cihazlardan çıkış", Personel → "Oturumlarını kapat" (`e2e/devices.e2e.js`).
- **Mobil:** `Session` (Riverpod dışında, oturumun tek sahibi) → her `SignedIn` için yeni `ProviderScope` + `MaterialApp`; `ApiClient` (sıralı yenileme, önce yaz sonra
  kullan, `generation`); `DeviceStore`: telefonda yalnızca refresh token ve dil. Gövdesinde `errorCode` olmayan 4xx (ağ giriş sayfası) oturumu kapatmaz. Süper admin
  ve bilinmeyen rolün token'ı telefona yazılmaz, hemen iptal edilir. Bağlantısız çıkış telefonda tamamlanır, kullanıcıya söylenir. `API_BASE_URL`: yayında yalnızca https.
- `GET /auth/me` yanıtı kullanıcıyı `user` alanında taşır.
- Emülatörde E2E ortamına karşı üç rol, süper admin, yeniden açılış ve çevrimdışı elle denendi; otomatik mobil E2E F2.5'te.

**F2.3 sonucu (02.01.2027; yalnızca okuma, backend değişmedi):**
- **Ekranlar** (`lib/features/appointments`): gün ve hafta listesi, tarih seçici (pazartesiden başlar), hekim süzgeci ve "İptalleri göster" (yalnızca yönetici/sekreter),
  ayrıntı, `features/account` (ad, rol, dil, çıkış). Hekimde süzgeç yoktur ve istek hekim kimliği taşımaz (kural sunucuda); profile bağlı olmayan hekimde randevu
  ucu çağrılmaz. Liste, uygulama öne gelince de yenilenir. Değişiklik geçmişi ve hasta e-postası mobilde gösterilmez.
- **Saat** (`lib/time/clinic_time.dart`): her gün ve saat `ClinicTime`'dan geçer (`GET /clinic/settings` → `timeZoneId`; çevrimdışı bandındaki saat dahil). `lib/` içinde
  `toLocal`, `DateTime.now()`, `TimeOfDay` kullanılmaz (testli; şimdiki an `nowProvider`). Bilinmeyen saat diliminde yanlış saat yerine hata gösterilir. CI testleri
  `TZ=Pacific/Auckland` ve `America/New_York` ile de koşar; emülatör New York saatindeyken denendi.
- **Veri** (`lib/api/loaded.dart` → `LoadNotifier`): bağlantı yok/429/5xx'te eski veri bantla kalır, 403/404'te kalmaz. Gün ve ayrıntı verisi `autoDispose`: ekrandan
  çıkınca bellekten düşer. Çıkışta ve oturum bitince hasta nesnelerinin bellekten silindiği çöp toplayıcı zorlanarak test edilir (`appointments_test.dart`).
  `go_router` adreslerinde yalnızca randevu kimliği bulunur.
- **Arama:** `url_launcher` (`tel:`) yalnızca telefonun arama ekranını açar, arama izni istenmez.
- **Bilinen sınır:** `FLAG_SECURE` F2.5'te geldiği için Android'in "son uygulamalar" önizlemesi randevu ekranını gösterebilir; o zamana kadar yalnızca kurgusal veri.
- **E2E veritabanına `seed-demo` kurulursa** `lib.js` orayı demo sanıp bütün betikleri durdurur: mobil deneme bitince `demo` kliniği süper admin ile askıya
  alınır (F2.3'te yapıldı; `PlanMiE2E`'de askıda duruyor).
- `flutter pub add/remove` üretilen `lib/l10n/*.dart` dosyalarını siler: ardından `flutter gen-l10n`.

**F2.4 sonucu (02.01.2027; backend değişmedi):**
- **Düğmeler** (`status_change.dart` → `allowedChanges`): sunucu kuralının kopyasıdır (`AppointmentService.ChangeStatusAsync`); orada kural değişirse burası ve
  `status_test.dart`'taki rol × durum tablosu da değişir. "Geldi/Gelmedi" yalnızca başlamış randevuda.
- **Yazma** (`StatusChangeNotifier`): istek bir kez gider. Yanıt kaybolursa veya 5xx gelirse randevu yeniden okunur ve gerçek durum yazılır; okuma da olmazsa
  "bilinmiyor" denir ve düğmeler kapanır. 409 `appointment.stale` → "başkası değiştirdi" + güncel durum. Ekrandaki veri güncel değilken (çevrimdışı, hata) düğmeler
  kapalıdır. Kayıttan önce başlamış okuma yeni durumun üstüne yazamaz (`LoadNotifier.reload/put`).
- **Çift dokunma:** kayıt sürerken ve sonraki 0,8 sn ayrıntı ekranı dokunmaya kapalıdır, pencere dışına dokununca kapanmaz. Emülatörde ikinci dokunmanın alttaki
  "Hastayı ara"ya geçtiği görüldü; widget testi tek başına yakalamamıştı.
- **Onay ve iptal penceresi** e-posta gidip gitmeyeceğini yazar: e-postası olmayan hastaya ve **saati geçmiş randevuda** gitmez (`NotificationComposer`). Gerekçe en
  fazla 500 (sunucu gibi UTF-16 uzunluğu), hastaya giden e-postada yer almaz. "Geldi/Gelmedi" sorulmadan kaydedilir, karşılıklı düzeltilebilir.
- **Onay bekleyenler** (`/pending`): rozet sunucunun `total` değeridir, en fazla 100 satır, en yakın tarih önce. Hekim yalnızca kendininkileri görür, onaylayamaz.
- **Web:** iptal nedenindeki sistem kodları okunur metindir (`features/calendar/cancelReason.ts`; mobilde `cancelReasonText`). Yeni sistem kodu eklenince ikisine de yazılır.
- Emülatörde Gboard'un "Try out your stylus" ekranı `adb input text`'i yutar: `settings put secure stylus_handwriting_enabled 0`, bitince `settings delete`.

## Komutlar
```bash
powershell -ExecutionPolicy Bypass -File scripts/start-demo.ps1 [-Reset]   # demoyu aç (Windows)
powershell -ExecutionPolicy Bypass -File scripts/stop-demo.ps1             # demoyu kapat (veri kalır)
docker compose up -d sqlserver mailpit        # bağımlılıklar
dotnet run --project backend/src/PlanMi.Api   # API (http://localhost:5080)
dotnet run --project backend/src/PlanMi.Api -- seed-demo   # demo kliniğini kur/sıfırla (yalnızca Development)
dotnet run --project backend/src/PlanMi.Api -- kvkk-job --dry-run   # KVKK gece işi: kuru çalıştırma (--dry-run'sız: gerçek, Development)
dotnet test backend/PlanMi.slnx                # testler (Docker gerekir)
cd frontend && npm run dev                    # http://localhost:5173
cd frontend && npm test                       # frontend birim testleri (Vitest)
cd mobile && flutter analyze && flutter test  # mobil denetimler (çalıştırma: README → "8) Mobil uygulama")
cd e2e && npm run serve                       # E2E ortamı (PlanMiE2E, 5081/5174; açık kalır)
cd e2e && npm test                            # uçtan uca (ikinci pencerede)
dotnet ef migrations add <Ad> -p backend/src/PlanMi.Infrastructure -s backend/src/PlanMi.Infrastructure -o Persistence/Migrations
```

## Durum
- [x] 1. aşama: altyapı, JWT auth (dönen refresh token, hesap kilidi), roller, süper admin + görüntüleme oturumu,
      audit log, personel yönetimi, TR/EN panel iskeleti, Docker, CI. Testler: 46 birim + 31 entegrasyon.
- [x] 2. aşama: randevu motoru (tamamlandı — onaylı)
  - [x] 2.1 klinik kaynakları (hekim, tedavi, ünite, çalışma planı, izin, acil blok, ayarlar)
  - [x] 2.2 slot motoru (`Application/Scheduling/SlotEngine`, saf fonksiyon, yarı açık UTC aralıklar)
  - [x] 2.3 randevu oluşturma/taşıma, çakışma kontrolü, durumlar, notlar, müsaitlik API'si (API; panel ekranı 2.4). Testler: 271 birim + 103 entegrasyon (2.4a, ayar ekranları, sıralama, özet, raporlar, 3.1–3.8 dahil) + 22 frontend Vitest (biçimlendiriciler, bağlantılar, KVKK metin ayrıştırıcı, klinik saat dilimi, iptal süresi).
  - [x] 2.4 çok seanslı seri, takvim UI (sürükle-bırak), raporlar
    - [x] 2.4a çok seanslı seri (API)
    - [x] 2.4b takvim ekranı (`/panel/calendar`): günlük (sütun = hekim veya ünite) ve haftalık (seçili kaynak);
          çalışma saatleri/mola gölgesi, şimdi çizgisi; sürükle-bırak taşıma (sütuna göre hekim/ünite değişir,
          mesai dışında onay penceresi); mesai dışı randevu kesikli turuncu + "Mesai dışı" etiketi; randevu formu
          (yeni/mevcut hasta, boş slot önerileri, KVKK kutusu zorunlu, e-posta yok uyarısı); detay penceresi (durum,
          iptal, taşı, not, geçmiş, seriye dönüştür, seri seans randevusu, seri iptali sorusu); tedavi türleri ekranı
          ("Tüm hekimlere ekle" varsayılan işaretli); özet sayfasında tedavi listesi boş hekim uyarısı.
          Takvimde hekim izni "İzinli" (şeftali, dik çizgili), klinik tatili "Tatil" (gri-mor, çapraz) gölge + etiketle
          görünür; bu alanlara tıklayınca form açılmaz. Çalışma planı ekranı (`/panel/schedule`): haftalık mesai
          (gün başına birden çok aralık), molalar (mesai içinde olmalı), hekim izinleri, klinik tatilleri (yalnızca
          yönetici). Yönetici tüm hekimleri, hekim yalnızca kendini düzenler; sekreter görüntüler. İzin eklenince
          yanıtta `affectedAppointmentCount` döner; randevular otomatik iptal edilmez, arayüz uyarır.
          Dokunmatikte sürükle-bırak yok; detaydaki "Taşı" yeterli (onaylı).
    - [x] Ayar ekranları: hekimler (`/panel/dentists`: profil TR/EN, fotoğraf, tedavi seçimi, online randevu /
          tanıtım sayfası görünürlüğü, sıra, aktiflik, giriş hesabı bağlama), üniteler (`/panel/units`: ekle/düzenle/
          pasifleştir, sıra, ünitede yapılabilen tedaviler), klinik ayarları (`/panel/settings`: iletişim/adres, slot adımı,
          otomatik onay, iptal süresi, 2 saat hatırlatma, KVKK süreleri, açılış saatleri). Özet sayfasında kurulum adımları
          listesi (yönetici; tümü bitince gizlenir). Panel akışı Playwright ile uçtan uca test edildi.
          **Ünite tarafından tedavi eşlemesi:** üniteden tedavi kaldırmak, tedaviyi hiçbir zaman "tüm üniteler"e (boş liste)
          çevirmez; "tüm üniteler" listesinden çıkarılırsa liste diğer aktif ünitelere açılır; tedavinin son ünitesi
          kaldırılamaz (`unit.treatmentNeedsUnit`). **Saat dilimi** ayarlar ekranında görünür ama yalnızca süper admin
          düzenleme oturumunda değişir (`clinic.timeZoneSuperAdminOnly`; klinik yöneticisine salt okunur — onaylı). Açılış saatleri yalnızca tanıtım sayfası
          içindir; randevu saatleri hekim çalışma planından gelir.
          **Saat biçimi:** her yerde tarayıcı dilinden bağımsız 24 saat (HH:mm); giriş `TimeInput` bileşeniyle
          (`<input type="time">` kullanılmaz; "930" → 09:30).
          **Refresh rate limit:** oturum yenileme giriş limitinden ayrı (`RateLimits__RefreshPerMinute`, varsayılan 120/dk/IP);
          istemci token'ları yalnızca 400/401/403'te siler (429/5xx oturumu kapatmaz).
    - [x] Özet sayfası (`GET /clinic/dashboard`): kurulum adımları bitince (yönetici) / her zaman (diğer roller)
          bugünkü randevu, onay bekleyen (başlangıcı gelmemiş Pending), bu haftaki iptal (pazartesi–pazar, klinik saat
          dilimi) sayıları + bugünün randevuları hekim bazında. Hekim yalnızca kendi randevularını ve sayılarını görür.
    - [x] E2E testleri repoda (`e2e/`), CI'da `e2e.yml` (main'e push/merge + elle tetikleme).
    - [x] 2.4c raporlar (`/panel/reports`, `GET /clinic/reports?from&to&dentistId`): dönem (bu hafta / bu ay /
          son 30 gün / özel, en fazla 366 gün, uçlar dahil, klinik saat dilimine göre gün). **Erişim:** yönetici tüm klinik
          (+ hekim filtresi), hekim yalnızca kendi verisi (başka hekim istese de kendisi), sekreter erişemez (403).
          Tanımlar: iptal oranı = iptal / toplam; gelmeme oranı = gelmedi / (geldi + gelmedi), sonuçlanan yoksa "—";
          doluluk = iptal edilmemiş randevuların müsait süreyle kesişimi / müsait süre. Hekim müsait süresi = mesai −
          mola − kendi izinleri − klinik tatilleri; ünite müsait süresi = açılış saatleri − klinik tatilleri (ünite
          tablosu yalnızca hekim filtresi yokken). Mesai dışı randevu doluluğa girmez ama sayılarda vardır. Tedavi ve
          kaynak dağılımı iptalleri saymaz. Dönemde randevusu olmayan pasif hekim/ünite listelenmez.
          Günlük grafik: randevu (#5B4FD1) + iptal (#E0703A) yığılmış çubuk (validate_palette geçti), ipucu, tablo
          görünümü. **İç memnuniyet anketi** bölümü 4.2'de bağlandı (gönderilen/yanıt/ortalama, dağılım, yorumlar; yalnızca klinik içi).

- [x] 3. aşama: klinik tanıtım sayfası, AI asistanları, hasta randevu akışı (tamamlandı)
  - [x] 3.1 tanıtım sayfası verisi + panel düzenleyici (`/panel/page`, `GET/PUT /clinic/page/*`, yalnızca yönetici yazar,
        personel okur). ClinicPages (klinik başına 1; slogan, Hakkımızda, SEO başlığı ≤70 / açıklaması ≤160, logo, kapak,
        harita göster), ClinicPageSections (7 bölüm: About, Treatments, Dentists, Gallery, Faq, OpeningHours, Contact;
        sıra + görünürlük, her bölüm bir kez), ClinicSocialLinks (en fazla 10, platform başına 1; yalnızca http(s), kullanıcı
        bilgisi yok; sosyal platformlarda https + platformun alan adı, Website http de olabilir), GalleryImages (en fazla 30,
        açıklama = alt metin), Faqs (en fazla 50; soru hangi dillerdeyse cevap da o dillerde). **Yayın:** Türkçe Hakkımızda +
        klinik telefonu + adres zorunlu (`page.aboutRequired/phoneRequired/addressRequired`); yayın/yayından kaldırma audit'li.
        Yayındaki sayfada kaydedilen değişiklik hemen yayına girer (ayrı taslak kopyası yok; AI taslakları 3.7'de ayrı tutulur).
        Boş EN alanı herkese açık sayfada TR'ye düşer. **Görsel yükleme (tüm görseller, hekim fotoğrafı dahil):**
        `ImageUpload` içerik imzasıyla JPEG/PNG/WebP doğrular, istemcinin Content-Type'ına güvenmez, SVG reddedilir,
        en fazla 2 MB, rastgele dosya adı; eski logo/kapak/galeri dosyası değişince/silinince depodan silinir.
        Düzenleyicinin üstünde "Sayfayı görüntüle" (taslakta "Önizle" → `?preview=1`, yeni sekme) ve yapışkan bölüm menüsü
        (Görseller · Metinler · Bölümler · Galeri · SSS · Sosyal medya; mobilde yatay kaydırılır).
  - [x] 3.2 herkese açık sayfa `/klinik/{slug}` (ayrı, tembel yüklenen paket). `GET /public/clinics/{slug}` anonim, rate limit'li,
        `Cache-Control: no-cache` (değişiklik hemen görünür); yalnızca aktif klinik + yayındaki sayfa, aksi 404 `page.notFound`.
        Her sorgu `IgnoreQueryFilters()` + açık `ClinicId ==`. Yanıtta fiyat, kullanıcı/iç alan yok; yalnızca aktif ve "sayfada
        göster" hekimler, aktif tedaviler ve SSS, görünür bölümler sırasıyla; konum yalnızca "harita göster" açıksa.
        Önizleme `GET /clinic/page/preview` (yalnızca yönetici; sayfada önizleme bandı + `noindex`). Dil: `?lang=en` (boş EN → TR),
        sayfadaki TR/EN düğmesi adresi günceller; canonical + hreflang. Çalışma saatlerinde bugün klinik saat diliminde vurgulanır.
        Galeri büyütme (`<dialog>`, ok tuşları). Acil durum için yalnızca telefon (altbilgi). Site haritası `GET /public/sitemap.xml`.
        Ek: "Randevu Al" her yerde (3.5'e kadar telefon) ve isteğe bağlı harita + "Yol tarifi al" (Tasarım bölümü).
  - [x] 3.3 KVKK metinleri (sürümlü). ConsentTexts (klinik, tür: InformationNotice/ExplicitConsent, sürüm, TR/EN gövde ≤20.000,
        şablon sürümü, yayınlayan; yayın tarihi = oluşturma). **Yayınlanan sürüm değiştirilemez**; düzenleme = yeni sürüm
        (`basedOnVersion` eskiyse 409 `consentText.stale`, değişmemiş metin `consentText.unchanged`), yalnızca yönetici yayınlar,
        personel okur, yayın audit'li (`consentText.publish`). Yeni klinikte Devora şablonundan v1 (mevcut klinikler için
        `DbInitializer` tamamlar). **Alanlar** (`{klinik_adi}`, `{klinik_adresi}`, `{klinik_telefonu}`, `{klinik_eposta}`,
        `{hasta_verisi_saklama_ay}`, `{sikayet_saklama_gun}`) görüntülemede klinik ayarlarından doldurulur: iletişim/saklama
        ayarı değişince metin güncel kalır, yeni sürüm gerekmez; bilinmeyen alan reddedilir (`consentText.unknownField`).
        Biçim: `## ` başlık, `- ` madde, boş satır paragraf (HTML yok). TR zorunlu, boş EN → TR. ConsentRecords
        onay türü başına ayrı satırla gösterilen sürüme bağlanır (3. aşama kararları → KVKK onayları). Panel `/panel/kvkk` (kalıcı hukukçu
        uyarısı, sürüm geçmişi); randevu formunda "Aydınlatma metnini göster"; herkese açık `/klinik/{slug}/kvkk` (noindex,
        `#acik-riza`) ve tanıtım sayfası alt bilgisinde "KVKK Aydınlatma Metni" + "Açık Rıza Metni" bağlantıları.
        Şablon **hukukçu teyidi bekliyor** (Yapılacaklar); güncel şablon `2026.3` (2026.2: AI aktarım maddesi; 2026.3: `{yedek_saklama_gun}` — silinen veri yedeklerden en geç 7 gün içinde kalkar).
  - [x] 3.4 online randevu API'si (`PublicBookingController`, `Application/Booking/OnlineBookingService`). Anonim, `no-store`.
        **Herkese açık kapsam:** `IPublicClinicScope.Enter(clinicId)` isteği slug'daki/bağlantıdaki kliniğe bağlar; bu kapsamda
        gönderilmiş personel token'ı yok sayılır (kullanıcı/rol yok), tenant filtresi ve yazma koruması açık kalır; slot ve çakışma
        mantığı personel akışıyla aynıdır (`InBookingTransactionAsync`). Yalnızca aktif klinik + yayındaki sayfa, aksi 404.
        **Seçenekler:** aktif, online alınabilir, acil olmayan ve en az bir online hekimi olan tedaviler; online hekimler (fotoğraf/uzmanlık
        yalnızca sayfada görünürse); güncel KVKK metin kimlik/sürümleri; pencere. Fiyat yok. **Slotlar:** en fazla 14 gün, pencere içinde;
        "fark etmez"de saat başına tek seçenek (en erken boş hekim), ünite hastaya gösterilmez.
        **Klinik ayarları:** `OnlineBookingMinLeadHours` (0–168, varsayılan 2), `OnlineBookingMaxDaysAhead` (1–365, varsayılan 60).
        **E-posta kodu:** `EmailVerificationCodes` (hash = SHA-256(id:kod), `RandomNumberGenerator`), yeni kod öncekileri geçersiz kılar,
        429 `otp.resendTooSoon`/`otp.tooManyCodes` (+`retryAfterSeconds`, Retry-After), gönderim hatasında kod iptal + 503
        `email.sendFailed`. Doğrulama: `otp.invalid` (+`attemptsLeft`), `otp.tooManyAttempts`, `otp.expired`; yanlış deneme hemen
        kaydedilir; kod yalnızca randevu oluşunca tüketilir (slot dolduysa hasta başka saatle aynı kodu kullanabilir).
        **Oluşturma kontrolleri:** honeypot → `booking.rejected`; ad/telefon/e-posta zorunlu; KVKK kuralları
        (`consent.noticeRequired`, `consent.complaintRequiresConsent`, `consent.aiRequiresExplicitConsent`); gösterilen metin güncel
        değilse 409 `consent.textChanged`; `booking.tooSoon/tooFar`; `booking.slotUnavailable`; hastanın gelecek Pending/Confirmed
        online randevusu ≥3 → 409 `booking.limitReached`. Durum otomatik onay ayarına göre; kaynak Online; geçmiş satırı kullanıcısız;
        ConsentRecords Online kanal + IP; audit `appointment.online.create` (şikâyet metni değil, yalnızca `hasComplaint`).
        Eşleşen hastanın telefonu ve dili güncellenir (e-posta kodla doğrulandı); değişen alanın **eski değeri** audit'e yazılır
        (`patient.online.update`: `oldPhone`/`oldLanguage`).
        **Yönetim bağlantısı:** `AppointmentAccessTokens` (Manage, hash'li, randevu bitişine kadar geçerli; taşımada uzar), web adresi
        `{PublicWebUrl}/randevu#t={token}` (3.8; eski `/randevu/{token}` de çalışır); API'ye token **`X-Appointment-Token` başlığıyla** gider (URL/log'a girmez); geçersiz → 404
        `booking.linkInvalid`. Hasta görüntüler, aynı tedavi için slot alır, taşır, iptal eder; değişiklik süresi geçtiyse
        `booking.changeDeadlinePassed`, Pending/Confirmed dışı `booking.notChangeable`. Hastaya dönen özet: şikâyet, not, ünite yok.
        **E-postalar** (`Emails/BookingEmails`): kod (konu satırında kod **yok**: "Randevu doğrulama kodunuz"; kod yalnızca gövdede),
        onaylandı/talep alındı, değiştirildi, iptal; hastanın dilinde, klinik saat diliminde,
        şikâyet içermez; onay/değişiklik/iptal şimdilik istekte gönderilir (hata loglanır, randevu geri alınmaz). **4.1'den beri** kuyruk üzerinden (yeniden denemeli).
        **Rate limit:** `Otp` (IP başına saatte 10) ve `Booking` (saatte 20), `RateLimits__OtpPerHour/BookingPerHour`.
  - [x] 3.5 hasta randevu ekranları (mobil öncelikli, ayrı tembel paket, `features/booking`). **Akış** `/klinik/{slug}/randevu`:
        1 tedavi → 2 hekim veya "Fark etmez" → 3 gün şeridi (14 günlük sayfalar, pencere dışı/geçmiş gün pasif) + sabah/öğleden sonra/
        akşam saatleri ("fark etmez"de saatin altında hekim adı) → 4 bilgiler + KVKK + e-posta kodu → sonuç. `?tedavi=` tedaviyi seçip 2. adımdan
        başlatır (bilinmeyen id uyarıyla 1. adıma). Üstte ilerleme çubuğu; seçim özetinde her satır "Değiştir" ile ilgili adıma döner.
        **Saatler her zaman klinik saat diliminde** gösterilir; hastaya teknik ad (`Europe/Istanbul`) **gösterilmez**, yalnızca
        "Saatler klinik saatine göredir" / "Times are shown in the clinic's local time". Tarih TR `GG.AA.YYYY`, EN `DD/MM/YYYY`, 24 saat.
        **İptal süresi uyarısı (onaylı):** seçilen saat hastanın değişiklik/iptal süresinin içindeyse (klinik ayarı
        `PatientChangeDeadlineHours`, `options.changeDeadlineHours`) onaydan önce "Bu randevuya {X} saatten az kaldığı için online iptal veya
        değişiklik yapamayacaksınız. Gerekirse kliniği arayın." + telefon (`DeadlineNotice`); yeni randevuda özetin altında, taşımada yeni saatin
        altında (süre `startUtc − changeDeadlineUtc`'den türetilir). Kod alanı `inputmode=numeric` + `autocomplete=one-time-code`.
        **KVKK adımı:** aydınlatma onayı zorunlu, açık rıza isteğe bağlı, rıza yoksa şikâyet alanı kapalı (kilit notu); metinler sayfada
        açılır ("… metnini oku", yürürlükteki sürüm). Açık rıza + şikâyet 1. adımdaki yardım paneliyle ortaktır (3.6); AI aktarım kutusu yalnızca 1. adımda.
        Bilgiler (ad/telefon/e-posta) sekme oturumunda (`sessionStorage`) taslak olarak kalır, randevu oluşunca silinir; gizli honeypot alanı.
        Kod adımı: `autocomplete=one-time-code`, 60 sn yeniden gönderim sayacı, "E-postayı değiştir". 4. adım geri dönüldüğünde de açık kalır
        (kod ve bilgiler kaybolmaz). **Hata durumları** (anlaşılır metin, `booking.err.*`): kod hatalı (+kalan hak), süresi doldu, çok deneme,
        çok kod (+bekleme), e-posta gönderilemedi, seçilen saat bu arada doldu / artık pencere dışında (3. adıma döner, saatler yenilenir,
        bilgiler ve kod korunur), hasta başına randevu sınırı (klinik telefonuyla), yeni KVKK sürümü (onaylar sıfırlanır, yeni metin yüklenir),
        istek limiti, bağlantı hatası. **Sonuç:** onaylı / "talebiniz alındı" (otomatik onay kapalıysa), özet, "Randevumu yönet".
        **Yönetim** `/randevu#t={token}` (eski `/randevu/{token}` de): token `sessionStorage`'a alınır ve adres çubuğundan **silinir** (`/randevu`'ya replace; geçmiş/paylaşım/
        Referer'a girmez, `referrer=no-referrer`); dil `?lang` yoksa randevunun dili. Durum rozeti, son değişiklik zamanı, saat değiştir
        (mevcut/diğer hekim/fark etmez + aynı gün şeridi) ve iptal (isteğe bağlı gerekçe); süre geçtiyse kilit + klinik telefonu, geçersiz
        bağlantıda açıklama. Yayında olmayan sayfanın önizlemesinde akış 404 verir (yayında olmayan klinik online randevu almaz).
        Herkese açık istekler personel oturumu taşımaz (`credentials: 'omit'`, Authorization yok). E2E `booking.e2e.js` (Tasarım ve README).
  - [x] 3.6 AI altyapısı + tedavi önerisi. **Sağlayıcı** `Ai__Provider` = `None` (varsayılan, AI kapalı) | `Fake` (yalnızca
        Development/Testing; başka ortamda API açılmaz) | `Groq` | `Gemini`. Groq seçilip `Ai__Gemini__ApiKey` de verilirse Groq hatasında
        otomatik Gemini (`FallbackAiProvider`). `AiOptionsValidator` eksik anahtar/model, bilinmeyen sağlayıcı, `Ai__TimeoutSeconds`
        (2–60, varsayılan 10) hatasında API'yi veritabanına dokunmadan durdurur. Sağlayıcılar `temperature 0` + JSON modu; Gemini anahtarı
        URL'de değil `x-goog-api-key` başlığında; ağ/zaman aşımı/HTTP hatası → `AiUnavailableException`, yanıt gövdesi loglanmaz.
        **Modeller (31.12.2026):** varsayılanlar `AiOptions`'ta; boş ayar varsayılana döner (`ApplyDefaults`). Groq modeli düşünen modeldir: düşünme
        jetonları `max_tokens`'a sayılır, bu yüzden sınırlar geniştir (`TreatmentSuggester.MaxOutputTokens` 1024, `ContentAssistant.ReasoningTokens`
        +1000) ve `Ai__Groq__ReasoningEffort` (`low`; düşünmeyen modelde `none`) gönderilir. Kapatılmış model (404 veya `model_decommissioned`)
        ayrı log uyarısı verir: `AI model not found`. 429'da Gemini'ye geçilir.
        **Uç nokta** `POST /public/clinics/{slug}/booking/complaint-check` (Public limit): honeypot, açık rıza zorunlu
        (`consent.complaintRequiresConsent`), şikâyet ≤2000, metin sürümü güncel değilse 409 `consent.textChanged`. Yanıt yalnızca
        `{emergency, aiStatus (NotRequested|Suggested|NoMatch|Unavailable), suggestedTreatmentTypeId}`; metin geri dönmez, saklanmaz.
        **Acil belirti kontrolü AI'dan bağımsız (onaylı):** `Ai/EmergencyDetector` sunucuda TR/EN anahtar kelime (şişlik, kanama,
        ateş, travma/darbe/kaza, diş kırıldı/çatladı/düştü, dayanılmaz/şiddetli ağrı, nefes/yutkunma/ağız açamama, apse/irin) arar.
        **Kelime listesi tek yerde ve okunur:** `Ai/EmergencyKeywords.cs` (diş hekimi gözden geçirmesi için; mantık detector'da).
        31.12.2026'da eklenenler: "davul/balon gibi", nefes/yutma güçlüğü, akan iltihap, düşme sonrası (çocuk dahil) ve gömülen/oynayan diş, ağrı
        kesicinin işe yaramaması; ayrıca **hekim onayı bekleyen** uyuşukluk (`numbness`) ve "chipped". Acil sayılmayan iki dar istisna: "kırık bir
        dolgum", "eski kazadan kalan". "Acelesi yok" belirtiyi düşürmez.
        Türkçe karakter ve ek farkları normalize edilir ("dolgum düştü", "my filling fell out" acil değildir).
        **Kanama (onaylı):** tek başına acil değil; aynı cümlede "durmuyor/geçmiyor/sürekli/hâlâ", "çekimden/ameliyattan sonra" veya
        "çok/fazla/aşırı" varsa acil. Fırçalarken/diş ipi kullanırken diş eti kanaması acil değil; yalnızca "durmuyor/geçmiyor" bunu aşar
        ("fırçalarken çok kanıyor" yetmez). **Basit olumsuzluk (onaylı):** belirtinin hemen ardından (TR "ateşim yok", "ateşim de yok",
        "şişlik ya da ateş yok") veya önünden (EN "no fever", "not swollen", "don't have a fever", "no fever or swelling") gelen olumsuzluk
        yalnızca o belirtiyi düşürür ("ateşim yok ama yüzüm şişti" acil; "şişti ve ağrı yok" da acil). Diğer belirsiz durumlarda temkinli. AI onayı yoksa,
        AI hata verirse veya kota dolduysa da çalışır; AI'ın `emergency=true`'su yalnızca ek uyarıdır (tek güvence değil).
        Randevu oluşturma yanıtı da `emergencySigns` döner (sonuç ekranında uyarı). Arayüzde acil uyarısı + "Kliniği ara" (tel:).
        **AI çıktısı doğrulanır (`Ai/TreatmentSuggester`):** tedaviler AI'a `T1..Tn` anahtarlarıyla gider (kimlik/fiyat yok); yanıt tek
        JSON nesnesi `{"treatment": "Tk"|null, "emergency": bool}` olmalı (```json çiti kabul), başka her şey → `NoMatch`; listede
        olmayan anahtar → öneri yok. Şikâyet `PersonalDataScrubber`'dan geçer, `<complaint>` içinde gider (`<`/`>` etkisizleştirilir),
        sistem prompt'u içerideki talimatları yok saymasını söyler; yönlendirme girişimi en fazla listedeki başka bir tedaviyi seçtirebilir
        (testli). 12 sn üst sınır. **Kota:** `IAiQuota` IP başına saatte `RateLimits__AiPerHour` (varsayılan 20) dış AI çağrısı; kota
        dolunca acil kontrolü yine çalışır, durum `Unavailable`. Her AI çağrısı audit `ai.treatmentSuggestion` (açık rıza metni sürümü +
        durum, şikâyet metni yok). **Arayüz (1. adım):** "Şikâyetinizi yazın" paneli: açık rıza kutusu (4. adımla ortak) → şikâyet alanı →
        AI aktarım kutusu (varsayılan işaretsiz, birebir metin) + "Bu bir tanı değildir…" uyarısı → "Uygun randevu türünü öner"
        (AI işaretsizse "Devam et": yalnızca acil kontrolü). Öneri kartı ("Önerilen" rozeti, "Bu tedaviyle devam et") veya
        "eşleşme yok / öneri alınamadı" notu; liste her zaman açık, hasta elle seçebilir. Şikâyet kontrol edilmeden tedavi kartına
        tıklanırsa kontrol otomatik yapılır; acilse adımda kalınır (tekrar tıklayınca devam). Randevu isteğinde `aiTransfer` yalnızca
        öneri gerçekten istendiyse true; 4. adımda "Şikâyetiniz öneri için AI hizmetine gönderildi" notu.
        **Bilinen sınırlar:** 1. adımda hastanın adı henüz bilinmediği için şikâyete yazılan ad temizlenmez (telefon/e-posta/tarih/numara
        temizlenir) — kabul edildi (onaylı). Anahtar kelime kontrolü belirsiz durumlarda tutucudur (ör. "diş etim çok kanıyor" acil sayılır).
        **Şikâyet paneli 1. adımda (onaylı)**; açık rıza orada istendiği için aydınlatma ve açık rıza metinleri rıza kutusundan **önce**
        okunabilir (`bk-assist-read-notice/consent`).
        Testler: `EmergencyDetectorTests`, `TreatmentSuggesterTests`, `AiProviderTests` (HTTP sözleşmesi, yedek, doğrulayıcı) + entegrasyon
        (rıza, AI'a gitmeme, temizlenmiş metin, yönlendirme girişimi, kesinti, `emergencySigns`); E2E `booking.e2e.js` AI senaryoları.
  - [x] 3.7 AI içerik asistanı (`Application/Pages/ContentDraftService`, `ClinicContentController` → `/api/v1/clinic/content`).
        **Hedefler:** kısa tanıtım cümlesi, Hakkımızda, SEO başlığı (≤70) ve açıklaması (≤160), SSS (soru ≤300 + cevap), tedavi açıklaması,
        hekim özgeçmişi; TR veya EN. Tedavi/hekim için kayıtlı öğe gerekir (yeni formda "önce kaydedin" notu).
        **Taslak asla kendiliğinden yayına girmez (onaylı):** `POST drafts` taslağı ayrı tabloya (AiContentDrafts: hedef, dil, metin, durum
        Pending/Applied/Discarded, sağlayıcı, oluşturan, karar veren/zamanı, `EditedBeforeApply`) yazar; sayfaya/forma dokunmaz. Yönetici panelde
        düzenler, "Uygula" (`POST drafts/{id}/apply`, düzenlenmiş metinle) yalnızca durumu değiştirir ve metni **forma** aktarır; sayfa ancak formun
        normal "Kaydet"iyle değişir. "Vazgeç" → Discarded; çözülmüş taslak 409 `content.draftResolved`. Yalnızca yönetici üretir/uygular
        (sekreter/hekim 403); süper admin salt okunur oturumu yazamaz.
        **AI'a giden bilgi (onaylı):** yalnızca klinik adı, ilçe/şehir, aktif tedavi adları, sayfada görünen aktif hekimlerin unvan/ad/uzmanlığı;
        konu tedavi (ad, süre) veya hekim (unvan/ad, uzmanlık, eğitim, deneyim yılı). Klinik telefonu/e-postası/açık adresi, fiyat ve **hasta verisi
        asla** gitmez. Yöneticinin isteğe bağlı notu (≤500) `PersonalDataScrubber`'dan geçer; bilgi `<facts>`, not `<notes>` içinde (`<`/`>` etkisiz).
        Sistem prompt'u sağlık tanıtım kurallarını sayar; çıktı tek JSON nesnesi (`{"text"}` / SSS `{"question","answer"}`), bozuksa 503
        `ai.invalidOutput` ve kayıt yok; uzun çıktı kelime sınırında kısaltılır. 30 sn üst sınır; kesinti 503 `ai.unavailable`; AI kapalı
        (`Ai__Provider=None`) → 503 `ai.disabled` ve panelde "AI kapalı" notu. **Kota:** klinik başına saatte `RateLimits__AiContentPerHour`
        (varsayılan 30) → 429 `ai.quotaExceeded`. Audit `ai.contentDraft.create/apply/discard` (metin yok; hedef, dil, sağlayıcı, düzenlendi mi).
        **Yasak ifade denetimi (onaylı: uyarır, engellemez):** tek liste `Application/Ai/ProhibitedPhrases.cs` (kategoriler: garanti/kesin sonuç/%100,
        üstünlük/karşılaştırma, fiyat/indirim/kampanya/ücretsiz, ağrısız, teşekkür/memnuniyet/hasta yorumu, öncesi-sonrası; TR + EN, Türkçe karakter
        ve ek farkları normalize), mantık `ContentChecker`. Hem AI taslağında hem yöneticinin elle yazdığı metinde canlı (500 ms gecikmeli
        `POST content/check`, en fazla 20 alan × 5000) uyarı kutusu: hangi dil, asıl ifade, kategori. Kayıt **engellenmez**.
        Uyarı kutuları: sayfa metinleri, SEO, SSS, tedavi açıklaması, hekim özgeçmişi. Sahte sağlayıcı (`FakeContent`) yalnızca istemdeki bilgilerden
        şablon metin üretir, notu metne ekler (uyarılar geliştirmede/E2E'de denenebilir).
        **31.12.2026:** kalıcılık ("kalıcı/permanent"; "kalıcı diş" hariç) ve "ağrı yapmaz / should not hurt" ifadeleri de listede. Ek kategori `title`:
        kayıtlı unvanında "Dr." olmayan hekim metinde "Dr./Doktor" diye geçerse uyarır (`ContentChecker.FindTitleMismatches`; aynı adlı "Dr." varsa
        belirsiz sayılır). Sistem prompt'u: unvan aynen, "uzman" yalnızca olguda uzmanlık varsa; ekipman/standart/hasta grubu uydurma, ilaç, sıklık,
        ağrı ve kalıcılık iddiası yok; hangi hekimin hangi tedaviyi yaptığı yazılmaz.
        **Bilinen sınırlar:** yasak ifade denetimi kelime listesine dayanır; bağlamı anlamaz (ör. "ücretsiz otopark" da uyarı verir — engellemediği
        için kabul edilebilir). Yayındaki sayfada "Kaydet" hemen yayına girer (3.1 kuralı); taslak/Uygula adımı bu yüzden ayrı tutuldu.
        Testler: `ContentCheckerTests`, `ContentAssistantTests` + entegrasyon `ContentDraftTests`; E2E `content.e2e.js`.
  - [x] 3.8 demo, uçtan uca hasta yolculuğu, erişilebilirlik, güvenlik, vitrin README.
        **Demo verisi:** `dotnet run --project backend/src/PlanMi.Api -- seed-demo` (`Infrastructure/Demo/DemoSeeder` + `DemoContent`).
        Development'ta; başka ortamda yalnızca `Demo__AllowSeed=true` + `Demo__Password` ile (4.4; aksi halde hiçbir şeye dokunmadan
        çıkış kodu 1, seeder da ayrıca reddeder). Slug `demo`, "Papatya Diş
        Kliniği"; tekrar çalıştırınca yalnızca bu klinik (tüm tablolar, depodaki dosyalar) silinip yeniden kurulur (`ResetCoveredTypes`; modele
        tablo eklenince test düşer). İçerik: 3 hekim (biri Salı/Perşembe/Cumartesi), 2 ünite, mesai + mola, gelecek hafta bir hekim izni,
        14 gün acil blok, bugün −21…+21 gün ~430 randevu (geçmiş: geldi/gelmedi/iptal; gelecek: onaylı/bekleyen/iptal; kaynak online/telefon/
        personel; şikâyet yalnızca açık rızayla), çok seanslı kanal serisi, yayında TR/EN sayfa + SSS + görseller ("temsili görsel"), demo
        hesapları (yönetici/hekim/sekreter, şifre geliştirmede `Demo-Sifre-2026`, canlıda `Demo__Password`). Randevular servisler yerine doğrudan yazılır (geçmiş tarih) ama aynı
        kurallar testle denetlenir (`DemoSeedTests`: çakışma, mesai/mola/izin, hekim–tedavi, yasak ifade). Metinlerde "kurgusal" notu.
        **Hasta yolculuğu E2E:** `booking.e2e.js` tanıtım sayfası → randevu → e-posta kodu → yönet → taşı → iptal; mobil TR/EN dahil;
        sonunda yönetici takviminde iptal ("İptalleri göster") ve geçmişi ("Hasta / sistem") denetlenir.
        **Erişilebilirlik:** `a11y.e2e.js` (axe-core, WCAG 2.2 AA; ciddi/kritik bulgu testi düşürür) + klavye testi. Düzeltmeler: "İçeriğe geç"
        bağlantısı (`components/SkipLink`), adım geçişinde odak yeni adım başlığına, kod adımında odak kod alanına, gün düğmelerinde görünür
        metinle çelişen `aria-label` yerine `.sr-only`, kaydırılabilir KVKK metni klavyeyle odaklanabilir, bugün satırında kontrast.
        **Güvenlik gözden geçirmesi (onaylı kapsam):** web CSP + güvenlik başlıkları build'de `staticwebapp.config.json`'a yazılır
        (`frontend/security-headers.ts`; ek görsel kökeni `VITE_CSP_IMG_SOURCES`); API güvenlik başlıkları + `/api` varsayılan `no-store` +
        `Server` başlığı yok + Development dışında HSTS (`SecurityHeadersMiddleware`); model doğrulama hatası yalnızca alan adı +
        `validation.invalid` döner (iç tip adı/konum sızmaz); e-posta hatalarında yalnızca hata türü loglanır (`SafeLog`), ilk süper admin
        logunda e-posta yok; yönetim bağlantısı `#t=` parçasıyla (barındırma/ara sunucu loglarına girmez). Rate limit: tüm herkese açık uçlar
        limitli; oturumlu personel uçlarında ayrı limit yok (bilinçli). Bilinen sınır: beklenmeyen hatalarda istisna ayrıntısı sunucu loguna
        yazılır (hata ayıklama için; kullanıcıya gitmez).
        **Vitrin README:** tanıtım, özellikler, `docs/screenshots/` (demo kliniğinden), Mermaid mimari şema, uygunluk özeti, demo komutları.
- [ ] 4. aşama: bildirimler, anket, KVKK işleri, Azure deploy (4.1–4.3 tamam; 4.4 hazırlık tamam, uygulama askıda)
  - [x] 4.1 bildirimler. **Kuyruk (outbox):** her hasta e-postası `Notifications` satırıdır (`Domain/Entities/Notification`; Kind, DedupKey
        benzersiz, Recipient, Language, DueAtUtc, Status, Attempts, NextAttemptAtUtc, LockedUntilUtc, LastError). Randevu değişikliğiyle **aynı
        işlemde** yazılır (`Application/Notifications/NotificationOutbox`), commit sonrası hemen gönderilir (`FlushAsync`); gönderim hatası
        randevuyu asla etkilemez. İçerik gönderim anında güncel veriden üretilir (`PlanMi.Jobs/Notifications/NotificationComposer`); durum değiştiyse
        Skipped + neden (`appointment.changed`, `appointment.notConfirmed`, `reminder.late`, `session.booked`, `checkup.hasAppointment`…).
        E-postası olmayan veya anonimleştirilmiş hastaya satır yazılmaz. **Olaylar:** oluşturuldu (online + personel; geçmiş randevuya yok),
        onaylandı (Pending→Confirmed), taşındı, hasta iptali, klinik iptali (seri iptali dahil). **Personelin işlemleri de hastaya e-posta
        gönderir** (4.1 ile yeni). **Yönetim bağlantısı:** her e-posta kendi yeni token'ını üretir (hash'li; gönderilemezse silinir); randevu
        taşınınca tüm açık token'ların süresi yeni bitişe uzar (`ExtendManageLinksAsync`).
        **Gönderim** (`Jobs/Notifications/NotificationDispatcher`): 100'lük parti, `ExecuteUpdate` ile atomik sahiplenme (Processing, 5 dk kilit;
        kilit dolunca yeniden alınır → birden fazla çalıştırıcıda çift gönderim yok). Geçici hata (bağlantı, kimlik doğrulama, SMTP 4xx):
        deneme sayılmaz, 30 dk sonra; 48 saatte Failed. Kalıcı hata (SMTP 5xx): en fazla 3 deneme (15 dk, 2 sa), sonra Failed. Hata kodu
        `smtp.{kod}`/`smtp.auth`; adres loglanmaz. **Günlük sınır:** `Email__DailyLimit` (0 = sınırsız; Brevo ücretsiz 300), `EmailDailyUsage`
        sayacı (UTC günü; kod ve şifre sıfırlama da sayılır, `IEmailUsage`). Kuyruk `DailyLimit − Email__ImmediateReserve` (varsayılan 20)
        sınırında durur, kalanlar ertesi UTC günü 00:05'e ertelenir (`quota.daily`).
        **Zamanlayıcı** (`NotificationScheduler`, yalnızca aktif klinikler): 24 sa hatırlatma (Confirmed, başlangıca 2–24 sa; saat en az 24 sa
        önce belirlenmişse — son Created/Rescheduled geçmişine göre), 2 sa (`Reminder2hEnabled`, 0–2 sa; saat en az 2 sa önce belirlenmişse),
        sonraki seans (aktif seride randevusuz seans, planlanan gün 7 gün içinde, klinik saatiyle 10:00–20:00; e-postada "yanıtlayın"
        notu), 6 ay kontrol (`Clinic.CheckupReminderEnabled`, **varsayılan kapalı**, ayarlar ekranında; yalnızca **onayı yürürlükte**
        hastalar — `Application/Consent/CheckupConsent`: en son `CheckupReminder` satırı Granted; son Completed ziyaret 6–7 ay önce, gelecek
        aktif randevu yok, 10:00–20:00). Hatırlatmalar yalnızca Confirmed randevulara.
        **Kontrol onayı:** online formda (`checkupReminderOffered` ise) ve personel formunda (`checkupReminderConsent`) isteğe bağlı,
        işaretsiz kutu; işaretlenince ayrı satır (Granted=true, kanal Online/Staff, metin = yürürlükteki aydınlatma sürümü). İşaretsiz kutu
        satır yazmaz (tercihi değiştirmez). **Tek tıkla vazgeçme:** kontrol e-postasında `{web}/hatirlatma-iptal#t=…`; belirteç ayrı amaçlı
        (`AccessTokenPurpose.Unsubscribe`, son ziyaret randevusuna bağlı, 1 yıl, randevuyu yönetemez). Sayfa açılınca bir kez
        `POST /api/v1/public/reminders/unsubscribe` (başlıkta belirteç, `Booking` limiti; `Booking/PatientLinkService`): Granted=false satırı +
        audit `patient.checkupReminder.optOut`; tekrar tıklamak güvenli. Kuyruktaki kontrol bildirimi gönderim anında `checkup.noConsent`
        ile atlanır. Migration `CheckupReminderConsent` tüm klinikleri kapalıya alır.
        **Özet uyarısı:** `DashboardDto.StalePending` (yalnızca yönetici): 24 saatten uzun süredir Pending, başlangıcı gelmemiş randevular
        (en eski önce, en fazla 20; `PendingDays`), her satır o günün takvimine gider.
        DedupKey'ler: `r24:{id}:{başlangıç}`, `r2:…` (taşınan randevuya yeni hatırlatma), `ns:{seans}:{gün}`, `cu:{hasta}:{son ziyaret}`.
        **Gönderici:** `SmtpEmailSender.Compose`: From adı `{Klinik} · {Email__FromName}` (satır sonu temizlenir), adres `Email__FromAddress`,
        Reply-To kliniğin e-postası (geçersiz/boşsa yok). **Çalıştırıcılar:** `PlanMi.Functions` (isolated, Timer `0 */15 * * * *` →
        `NotificationJob`) ve API içi `InProcessJobRunner` (`Jobs__InProcessIntervalSeconds`; Development 60 sn, varsayılan kapalı).
        Testler: `NotificationTests` (entegrasyon, 8), `NotificationEmailTests` (birim), `OnlineBookingTests` (kontrol onayı),
        `AppointmentTests` (özet uyarısı); E2E `booking.e2e.js` Mailpit'te gönderen adı, Reply-To ve e-postadaki bağlantıyı denetler,
        `reminders.e2e.js` ayar varsayılanı, personel onay kutusu, özet uyarısı ve vazgeçme sayfası.
        Toplam: 280 birim + 113 entegrasyon + 22 Vitest + 10 E2E betiği.
  - [x] 4.2 iç memnuniyet anketi. **Tablo:** `SatisfactionSurveys` (`Domain/Entities/SatisfactionSurvey`; ClinicId, AppointmentId benzersiz,
        PatientId, DentistId, Score 1–5 check constraint, Comment ≤ 500). **Zamanlama:** randevu "Geldi" yapılınca aynı işlemde
        `NotificationKind.SatisfactionSurvey` kuyruğa girer (DedupKey `survey:{randevu}` → randevu başına bir kez; "Geldi" geri alınıp yeniden
        verilse de ikinci anket yok). Gönderim anı `SurveySchedule.DueAtUtc`: +3 saat; klinik saatiyle ≥ 21:00 → ertesi gün 10:00; < 10:00 →
        aynı gün 10:00 (yorum: gece yarısından sonraki saatler de sessiz sayıldı). Randevu başlangıcı 7 günden eskiyse (geç işaretlenen eski
        ziyaret) anket gönderilmez. Gönderim anında `Composer.SurveyAsync`: randevu artık Completed değilse `appointment.notCompleted`,
        yanıtlanmışsa `survey.answered` ile atlanır. **Bağlantı:** `AccessTokenPurpose.Survey`,
        7 gün, `{web}/anket[?lang=en]#t=`; yanıtla birlikte belirteç iptal edilir (tek kullanım), benzersiz index ikinci yanıtı da engeller (409).
        **Uçlar:** `GET/POST /api/v1/public/surveys` (`X-Appointment-Token`; GET Public, POST Booking limiti). Hatalar: `link.invalid`,
        `survey.expired`, `survey.alreadyAnswered`, `survey.scoreRequired`, `validation.tooLong`. Audit `survey.respond` (yalnızca puan ve
        `hasComment`; yorum metni audit'e girmez). **Sayfa:** `features/booking/SurveyPage.tsx` (`/anket`), 1–5 radyo grubu (dar ekranda alt
        alta), "sağlık bilgisi yazmayın" uyarısı, karakter sayacı, yayınlanmaz notu. **Rapor:** `ReportDto.Survey` (gönderilen = dönemdeki
        randevular için Sent anket bildirimi, yanıt, ortalama, yanıt oranı, 5→1 dağılım, son 20 yorum); hekim filtresine ve hekim rolüne uyar
        (hekim yalnızca kendi randevularının yanıtlarını görür). Hiçbir public uçta dönmez. Klinik bazında açma/kapama ayarı yok.
        **İsimsiz yorum (4.2 ek karar, onaylı):** `ReportSurveyComment` yalnızca `WeekStart` (randevunun klinik saatiyle haftasının
        pazartesisi, `ReportService.WeekStartOf`; gün ve saat yok; arayüzde `formatWeek`: TR "Aralık 2026, 3. hafta" = haftanın perşembesinin
        ayı ve o aydaki sırası, EN "Week of 14 Dec"), `DentistName`, `Score`, `Comment` taşır; hasta adı/telefonu/e-postası, hasta ve randevu kimliği, randevu saati, yanıt zamanı hiçbir anket
        ekranında ve anket API yanıtında dönmez (veri minimizasyonu + dürüst geri bildirim). Anket sayfasında "Yorumunuz ve puanınız kliniğe
        isminiz olmadan iletilir." bilgisi. Test: `NotificationTests` rapor ve anket başlığı ham JSON'unda ad/telefon/e-posta/kimlik yok;
        `survey.e2e.js` yorum satırı yalnızca "hafta · hekim"; `time.test.ts` hafta etiketi (ay/yıl geçişleri). Demo verisi geçmiş ziyaretlerin ~%70'ine anket, bunların ~%55'ine yanıt üretir (nötr yorumlar).
        **Saklama:** yorum şikâyet metniyle aynı süreye tabi; gece işi temizler (4.3).
        Testler: `SurveyScheduleTests` (birim), `NotificationTests` (anket zamanlaması, tek kullanım, atlama durumları, süre dolumu),
        `DemoSeedTests`; E2E `survey.e2e.js` (mobil TR + masaüstü EN, durumlar, rapor kartı), `a11y.e2e.js` anket sayfası taraması.
        Toplam: 287 birim + 115 entegrasyon + 22 Vitest + 11 E2E betiği.
  - [x] 4.3 KVKK işleri (kararlar: "4.3 kararları", kapsam: "Kişisel veri envanteri"). **Anonimleştirici**
        (`Application/Privacy/PatientAnonymizer`): envanterin 1–11. maddeleri tek işlemde, randevu satırları/durumlar/anket puanları kalır;
        audit `patient.anonymize` (neden + sayılar). Süreler tek yerde: `Privacy/DataRetention` (yedek 7, ön bildirim 30, alıcı 30, kod 1,
        bağlantı 30, hatırlatma 7/20, silme bağlantısı 365 gün).
        **Silme talebi** (`Privacy/DataRequestService`, `DataSubjectRequests`: durum, dil, karar veren/zamanı, red gerekçesi 10–1000,
        tamamlanma, iptal edilen randevu sayısı, hatırlatma zamanları, `Version`): her hasta e-postasının altında (Layout'taki
        `<!--planmi-footer-->` işareti; talep sonucu e-postaları hariç) "Verilerimin silinmesini istiyorum" → `/veri-silme[?lang=en]#t=`
        (`AccessTokenPurpose.DataRequest`, 365 gün, e-postanın randevusuna veya hastanın son randevusuna bağlı, randevuyu yönetemez; gönderim
        başarısızsa belirteç silinir). Sayfa açılınca yalnızca durum okunur; talep onay kutusu + "Talebi gönder" ile oluşur (bağlantıya
        tıklamak tek başına talep açmaz). Açık talep varsa yenisi açılmaz. Askıdaki klinikte de çalışır. E-postası olmayan hasta klinikle
        iletişime geçer. "Talebiniz alındı" e-postası. **Panel** `/panel/data-requests` (menü "Veri talepleri", yalnızca yönetici; API
        `ClinicAdmin` politikası): talepler (açıklar önce, kaç gündür beklediği; 7+ amber, 20+ kırmızı), onay penceresi ("Bu işlem geri
        alınamaz", silinecekler, gelecek randevular saat/hekim/tedaviyle), gerekçeli red penceresi; onay sonrası "Anonim hasta". Hatalar:
        `dataRequest.notFound/decided/stale/reasonTooShort`. Onay tek işlemde: gelecek Pending/Confirmed randevular `dataRequest.approved`
        ile iptal (e-posta yok) → "tamamlandı" e-postası kuyruğa (alıcı önce yazılır) → anonimleştirme → Completed. Audit
        `dataRequest.create/approve/reject`. **Özet:** yöneticiye bekleyen talep ve 30 gün içinde saklama süresi dolacak hasta sayısı.
        **Saklama süresi uyarısı** (aynı sayfa): "Önümüzdeki 30 gün içinde X hastanın verisi saklama süresi dolduğu için anonimleştirilecek" +
        liste (son randevu, en erken anonimleştirme günü). Son etkinlik = hastanın en son randevusunun başlangıcı (her durum), yoksa kayıt zamanı.
        **Gece işi** (`PlanMi.Jobs/Privacy/KvkkJob`; Functions `KvkkNightly` `0 0 0 * * *` UTC = 03:00 İstanbul, Türkiye sabit UTC+3):
        klinik başına adımlar (biri hata verirse diğerleri sürer; hata yalnızca adım + tür olarak yazılır): saklama ön bildirimi
        (`Patient.RetentionNoticeAtUtc`; yeni randevu gelince kalkar), süresi dolmuş **ve** bildirimi 30 gün önce yapılmış hastayı
        anonimleştirme (açık talebi tamamlanır, hastaya sonuç e-postası), şikâyet ve anket yorumu temizliği, alıcı adresi (30 gün), kod
        (1 gün), bağlantı (30 gün), 7. gün yöneticilere / 20. gün süper adminlere e-posta (talep başına bir kez; hasta bilgisi yok).
        **Kuru çalıştırma** aynı sorgularla sayar, hiçbir şey yazmaz/göndermez. Her çalıştırma `JobRuns` (tür, tetikleyici, kalem sayıları
        JSON, hata sayısı/özeti). **Süper admin** `/panel/admin/jobs` ("Zamanlanmış işler"): son 30 çalıştırma, "Kuru çalıştır"; "Şimdi
        çalıştır" yalnızca Development veya `Jobs__AllowManualKvkkRun=true` (aksi 403 `jobs.manualRunDisabled`); audit
        `admin.kvkkJob.dryRun/run`. CLI: `dotnet run --project backend/src/PlanMi.Api -- kvkk-job [--dry-run]` (gerçek çalıştırma aynı koşulla).
        **İstatistik:** randevu satırları ve puanlar kaldığı için rapor sayıları değişmez (testli); D kararı gereği onayda iptal edilen
        **gelecek** randevular ileri tarihli raporlarda iptal olarak görünür (bilinçli).
        Testler: `KvkkTests` (entegrasyon, 7: talep akışı, red, envanter + rapor önce/sonra, saklama 30 gün kuralı, 7./20. gün, temizlik + kuru
        çalıştırma, süper admin uçları), `PrivacyEmailTests` (birim); E2E `kvkk.e2e.js` (panel ekranlarında axe dahil), `a11y.e2e.js` silme
        talebi sayfası. Toplam: 290 birim + 122 entegrasyon + 24 Vitest + 12 E2E betiği.
        **Ek (onaylı):** veri silme iptalleri raporda ayrı satır, iptal oranına katılmaz (`KvkkTests`, `kvkk.e2e.js`).
  - [ ] 4.4 Azure deploy. **Hazırlık tamam (Claude):** `docs/azure-deploy.md` (ekran ekran rehber, ortam değişkeni tablosu, doğrulama:
        gerçek Brevo ve Groq/Gemini testi, yedek saklama süresi doğrulaması), `deploy.yml` (OIDC, anahtar kapalıyken atlanır),
        `ProductionSettings`, `DemoSeedPolicy`, `NotificationsSchedule`. Testler: `ProductionSettingsTests` (birim), `ProductionStartupTests` (entegrasyon), gece kuralı (`SurveyScheduleTests`,
        `NotificationTests`: 24 sa hatırlatması geceye düşüp 10:00'a ertelenir, 2 sa, anket, anlık e-posta etkilenmez); E2E `onboarding.e2e.js` şifre değiştirme.
        Toplam: 326 birim + 127 entegrasyon + 24 Vitest + 12 E2E betiği.
        **Askıda (Aralık 2026):** Azure kurulumu iptal edildi; sunum öncesi 30 günlük ücretsiz denemeyle uygulanacak (Devir notu).

## Yapılacaklar (canlıya geçiş öncesi)
- [x] İki sekmede farklı hesap: diğer sekmeler kendiliğinden kapanır ve yenilenir (28.12.2026; Mimari kurallar → "Sekmeler arası oturum").
- [x] Oturum değişince istemci önbelleği temizlenir (28.12.2026; Mimari kurallar → "İstemci oturumu").
- [x] Demo incelemesi önerilerinin tamamı uygulandı (28.12.2026; Devir notu → "Demo önerileri").
- [ ] **Sunum öncesi:** Azure ücretsiz denemesi (30 gün, abonelik yükseltilmeden) ile `docs/azure-deploy.md`'yi uygula; Dilara uygular,
      Claude kontrol eder. Bitince kaynakları sil.
- [ ] **Gerçek Brevo gönderim testi** (Dilara; yerelde `.env` ile veya Azure denemesinde; README → "E-posta (Brevo)").
- [ ] **CANLIYA GEÇİŞ ÖNCESİ ZORUNLU — gerçek hasta verisi girilmeden önce:** aşağıdaki tüm hukukçu teyitleri alınacak (demo için gerekmez).
- [ ] **Alan adı alınacak ve e-posta göndericisi o alan adına taşınacak** (SPF, DKIM, DMARC; README → "Alan adı alınınca"). Demo göndericisi
      Gmail adresidir; gerçek kliniklerde kullanılmaz.
- [ ] Satış olursa (müşterinin ücretli aboneliğinde) App Service **B1**; veritabanını ücretli plana al ve `NotificationsSchedule`'ı `0 */15 * * * *` yap
      (yedek süresi değişirse KVKK metni + `DataRetention.BackupRetentionDays`; LTR kapalı).
- [ ] **Gerçek kliniklere geçişte:** refresh token'ı localStorage'dan **httpOnly + Secure + SameSite cookie**'ye taşı (API ve web aynı üst
      alan adına alındığında; mobil istemci için body tabanlı akış korunur). MVP'de localStorage onaylı
      (onaylı karar: canlıya geçişte httpOnly cookie'ye geçilecek).
- [ ] **Gerçek kliniklere geçişte:** oturuma **90 günlük mutlak üst sınır** (web + mobil); bugün refresh token her yenilemede 14 gün uzuyor.
- [ ] Hedef tarihleri kilometre taşlarına işle (Dilara sonra verecek; iş bunun için **beklemez**).
- [ ] Hukukçu teyidi (canlıya geçiş öncesi zorunlu): KVKK saklama süreleri.
- [ ] Hukukçu teyidi (canlıya geçiş öncesi zorunlu): Devora (veri işleyen) ile klinik (veri sorumlusu) arasında **veri işleme sözleşmesi**;
      Devora'nın varsayılan KVKK aydınlatma / açık rıza şablon metinleri.
- [ ] Hukukçu teyidi (canlıya geçiş öncesi zorunlu): **AI sağlayıcılarının (Groq, Gemini) veri saklama ve işleme koşulları, sağlık verisinin yurt dışına
      aktarımı** (AI aktarım onayı ve şablondaki madde dahil).
- [ ] Hukukçu teyidi (canlıya geçiş öncesi zorunlu): **"uzman / specialist" ifadesinin kullanımı** (yalnızca kayıtlı uzmanlık alanı olan hekimde; AI
      taslakları ve elle yazılan metin).
- [ ] **Canlıda AI için ücretli katman** (canlıya geçiş öncesi zorunlu, hukukçu teyidiyle): Gemini'nin ücretsiz katmanı içeriği ürün geliştirmede
      kullanır; gerçek hastanın şikâyeti ücretsiz katmana **gitmez** (yedek Gemini anahtarı dahil). Groq'un katman koşulları da teyit edilir.
- [ ] **Web ana paketi 496 kB, uyarı sınırı 500 kB** (acil değil; sınır aşılmadan ele alınır): ilk aday TR/EN dil dosyalarını ayrı paketlere ayırmak.
- [ ] **AI model kapanış tarihlerini dönemsel kontrol** (3 ayda bir ve her sunum/canlı öncesi; sonraki: Mart 2027):
      console.groq.com/docs/deprecations ve ai.google.dev/gemini-api/docs/deprecations; varsayılanlar `AiOptions.Default*Model`.
- [ ] Hukukçu teyidi (mobil uygulama gerçek hasta verisiyle kullanılmadan önce zorunlu): personelin **kişisel telefonundan** hasta verisine erişmesi, klinik içi
      kullanım kuralı ve telefon kaybında ihlal değerlendirmesi.
- [ ] Hukukçu teyidi (canlıya geçiş öncesi zorunlu): şablondaki yurt dışına aktarım paragrafı (Brevo, Azure).
- [ ] Hukukçu teyidi (canlıya geçiş öncesi zorunlu): silinen/anonimleştirilen verinin **yedeklerde 7 gün kalması** ve KVKK metnindeki
      "yedeklerden en geç 7 gün içinde kalkar" ifadesi; saklama süresi dolan hastanın 30 gün ön bildirimle otomatik anonimleştirilmesi.
- [x] Gerçek AI testi: Groq + Gemini ile tedavi önerisi, acil, yönlendirme, hata/yedek ve içerik asistanı (yerelde, 31.12.2026). Geliştirme/CI sahte
      sağlayıcıyla kalır.
- [ ] Acil belirti anahtar kelime listesini (`Ai/EmergencyKeywords.cs`) bir diş hekimine gözden geçirt; özellikle uyuşukluk ("uyuşukluk", "numb") ve
      "chipped" (küçük kırık) acil mi, "Dişim sallanıyor" (şu an acil **değil**) acil sayılmalı mı, yutkunurken ağrı ve düşme sonrası ifadeler.
- [x] 4. aşama anonimleştirme: `patient.online.update` audit kaydındaki **eski telefon** anonimleştirmede silinir (4.3, envanter 7).
- [ ] Hukukçu teyidi (canlıya geçiş öncesi zorunlu): 6 aylık kontrol hatırlatmasının ticari elektronik ileti (İYS) kapsamı; önceden onay
      kutusunun metni ve kaydı (ConsentRecords `CheckupReminder`, aydınlatma sürümüne bağlı), aydınlatma metnine ayrıca madde gerekip gerekmediği,
      İYS'ye kayıt yükümlülüğü.
- [x] 4.3: anket yorumları (`SatisfactionSurveys.Comment`) şikâyet metniyle aynı saklama süresinde temizlenir.
- [x] 4.3: `Notifications` tablosunda gönderilmiş/başarısız/atlanmış satırların alıcı e-postası 30 gün sonra temizlenir.
- [ ] **xunit.v3 geçişi** (canlıdan bağımsız, acil değil): şimdilik yapılmaz; .NET 11'e veya yeni test platformuna (Microsoft.Testing.Platform)
      geçerken tek seferde ele alınacak. Denenmiş plan: Devir notu → "xunit.v3 geçişi".
- [ ] CAPTCHA (canlıya geçişten sonra değerlendirilecek; şimdilik honeypot + IP limitleri).
- [ ] Canlıya geçişte **ticari kullanıma uygun harita karo sağlayıcısı** seçilecek (OSM'nin kendi karo sunucuları
      ticari/yoğun kullanıma uygun değil); `VITE_MAP_TILE_*` repo değişkenlerine yazılacak, anahtar alan adına kısıtlanacak.
