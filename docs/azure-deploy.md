# PlanMi'yi Azure'a kurma rehberi (4.4)

> **⏸ ASKIDA (Aralık 2026).** Bu rehber şimdilik uygulanmıyor. Sunum/satış yaklaşınca **Azure ücretsiz denemesi** açılıp
> **30 gün demo** olarak kullanılacak; abonelik **yükseltilmeyecek** ("Upgrade" / kullandıkça öde seçilmez), hiçbir ücret ödenmeyecek,
> kayıtta istenen kart dışında ödeme bilgisi girilmeyecek. Deneme bitince kaynaklar silinir. Satış olursa kurulum **müşterinin ücretli
> aboneliğine** bu rehberle yapılır. `deploy.yml` repo değişkeni `AZURE_DEPLOY_ENABLED=true` girilmedikçe çalışmaz.
> Uygulamaya başlamadan önce portal adımlarını (deneme koşulları, ücretsiz teklifler) yeniden doğrulayın.

Bu rehber PlanMi'yi Azure'da ilk kez kurmak içindir ve Azure'u hiç kullanmamış biri düşünülerek yazıldı. Adımları sırayla izleyin;
her adımın sonunda **"Not defterine yazın"** kutusunda o adımdan çıkan değerler var. Bu değerleri bilgisayarınızdaki bir dosyada
toplayın; çoğunu sonradan ayarlara gireceksiniz.

> **Gizli değerler hakkında.** Şifreler, anahtarlar ve bağlantı dizeleri yalnızca **Azure Portal'daki ayar ekranlarına** ve
> **GitHub Secrets**'a girilir. Repoya, sohbete, ekran görüntüsüne, e-postaya yazılmaz. Bu rehberdeki `<…>` ile gösterilen
> her şey yer tutucudur; gerçek değeri siz üretir veya portaldan kopyalarsınız.

> **Portal ekranları değişebilir.** Microsoft menü adlarını zaman zaman değiştirir. Bir düğmeyi bulamazsanız portalın üstündeki
> arama çubuğuna adını yazın (ör. "Budgets", "Federated credentials").

## İçindekiler
0. [Ne kuracağız, ne kadar tutar?](#0-ne-kuracağız-ne-kadar-tutar)
1. [Azure hesabı](#1-azure-hesabı)
2. [Bütçe uyarısı (1 $)](#2-bütçe-uyarısı-1-)
3. [Kaynak grubu](#3-kaynak-grubu)
4. [Azure SQL veritabanı (ücretsiz teklif)](#4-azure-sql-veritabanı-ücretsiz-teklif)
5. [Storage (görseller)](#5-storage-görseller)
6. [App Service F1 (API)](#6-app-service-f1-api)
7. [Azure Functions (zamanlanmış işler)](#7-azure-functions-zamanlanmış-işler)
8. [Static Web Apps (web arayüzü)](#8-static-web-apps-web-arayüzü)
9. [Brevo SMTP (e-posta)](#9-brevo-smtp-e-posta)
10. [Ortam değişkenleri](#10-ortam-değişkenleri)
11. [GitHub ile güvenli dağıtım (OIDC)](#11-github-ile-güvenli-dağıtım-oidc)
12. [İlk deploy](#12-ilk-deploy)
13. [Doğrulama](#13-doğrulama)
14. [Demo verisi (isteğe bağlı)](#14-demo-verisi-isteğe-bağlı)
15. [Sorun giderme](#15-sorun-giderme)
16. [Gerçek kliniğe geçerken](#16-gerçek-kliniğe-geçerken)

---

## 0. Ne kuracağız, ne kadar tutar?

| Parça | Azure hizmeti | Plan | Ücret |
|---|---|---|---|
| Veritabanı | Azure SQL Database | Ücretsiz teklif (ayda 100.000 vCore saniyesi, 32 GB) | 0 $ (limit dolunca **duraklar**, ücret yazmaz) |
| Görseller (logo, galeri, hekim fotoğrafı) | Storage account (Blob) | Standard LRS | Birkaç MB için kuruşlar |
| API | App Service | **F1 (Free)**, Linux | 0 $ |
| Zamanlanmış işler (hatırlatma, KVKK gece işi) | Azure Functions | **Flex Consumption** | Aylık ücretsiz kota içinde 0 $ |
| Web arayüzü | Static Web Apps | Free | 0 $ |
| E-posta | Brevo (Azure dışı) | Ücretsiz (günde 300) | 0 $ |
| İzleme (isteğe bağlı) | Application Insights | Aylık 5 GB ücretsiz | 0 $ |

**Örnek adlar.** Rehber boyunca bu adları kullanıyoruz. Bazı adlar tüm Azure'da benzersiz olmalı; alınmışsa sonuna birkaç harf ekleyin
(ör. `planmi-api-dk`). Kullandığınız gerçek adları not defterine yazın.

| Kaynak | Örnek ad |
|---|---|
| Kaynak grubu | `rg-planmi-prod` |
| SQL sunucusu / veritabanı | `planmi-sql` / `planmi-db` |
| Storage account (yalnızca küçük harf ve rakam) | `planmistorage` |
| App Service (API) | `planmi-api` |
| Function App | `planmi-jobs` |
| Static Web App | `planmi-web` |
| GitHub için kimlik | `id-planmi-github` |

**Bölge:** her kaynakta **West Europe**.

### Neden Functions için Flex Consumption?
Microsoft'un güncel dokümanına göre (Aralık 2026):
- **Flex Consumption**, Azure Functions için önerilen sunucusuz (serverless) plandır. Linux'ta çalışır ve
  **.NET 8/9/10/11 isolated worker** modelini destekler; PlanMi.Functions .NET 10 isolated ile yazıldı.
- Eski **Consumption** planı artık "legacy" (eski) olarak işaretli. Linux Consumption **30 Eylül 2028**'de kapanacak ve şimdiden yeni
  dil sürümü almıyor; .NET 10 için zaten Flex'e geçmek gerekiyor. Windows Consumption hâlâ çalışıyor, ama yeni proje için önerilmiyor.
- Flex'in **"on demand"** (istek üzerine) modunda yalnızca kodun çalıştığı süre ücretlendirilir ve **aylık ücretsiz kota** vardır.
  PlanMi'nin işleri günde birkaç kez, birkaç saniye çalışır; bu kotanın çok altında kalır. **"Always ready" (her zaman hazır) örnek
  sayısı 0 kalmalı**: Always ready için ücretsiz kota yoktur, boşta da ücret yazar.
- Premium ve App Service (Dedicated) planları sürekli çalışan makine demektir, yani sürekli ücret; bu iş için gereksiz.

Kaynaklar: Microsoft Learn → *Azure Functions Flex Consumption plan hosting*, *Azure Functions Consumption plan hosting (legacy)*.
Güncel ücretsiz kota rakamları için *Azure Functions pricing* sayfasına bakın.

### Veritabanının ücretsiz kotası hakkında (önemli)
Ücretsiz Azure SQL veritabanı **15 dakika boyunca kimse bağlanmazsa kendiliğinden duraklar**. Bu süre sabittir, değiştirilemez.
Duraklamış veritabanı ücretsiz kotayı harcamaz. Kota ayda **100.000 vCore saniyesi**: veritabanı en küçük boyutunda açık kalırsa
bu aşağı yukarı **50–55 saat** eder.

Bu yüzden zamanlanmış işler sık çalışmamalı. Bildirim işi 15 dakikada bir çalışırsa veritabanı hiç duraklamaz ve kota **2–3 günde**
biter; sonra veritabanı ayın sonuna kadar kapalı kalır. Demo için ayar şöyle (adım 10'da girilecek):
- KVKK gece işi: her gece 03:00 (sabit).
- Bildirim işi: günde iki kez, **10:05 ve 18:05** (İstanbul). Ayar: `NotificationsSchedule = 0 5 7,15 * * *` (UTC 07:05 ve 15:05).
- Kod, onay, değişiklik, iptal ve silme talebi e-postaları bu işi **beklemez**, API'den anında gider. Zamanlanan işe bağlı olan
  yalnızca hatırlatmalar, anket ve yeniden denemelerdir.
- Veritabanı günde üç kez uyanır (03:00, 10:05, 18:05); her uyanış en az 15 dakika sürer. Kalan kota demo kullanımına kalır.

Demoda **2 saat hatırlatması** bu düzende çoğunlukla gitmez. Demo kliniğinin ayarlarından kapatabilirsiniz.

> ⚠️ **Dışarıdan izleme (uptime) servisi kurmayın.** UptimeRobot, Pingdom, Application Insights "Availability test"
> (Standard/URL ping test) veya App Service **Health check** gibi API'ye ya da siteye düzenli istek atan hiçbir şey eklemeyin.
> - `/health` adresi **veritabanına gitmez** (yalnızca uygulamanın ayakta olduğunu söyler). Yine de zararsız değildir: F1'de
>   uygulama ~20 dakika boşta kalınca durur; her yeniden açılışta API başlangıçta veritabanına bağlanır (migration ve süper admin
>   kontrolü). Düzenli istek ya uygulamayı sürekli açık tutup F1'in günlük CPU kotasını harcar ya da her uyanışta veritabanını uyandırır.
> - Ana sayfa, klinik sayfası (`/klinik/...`) ve panel gibi diğer adresler **her istekte veritabanına gider**. Bunlara 15 dakikadan
>   sık istek atan bir izleme, ücretsiz veritabanını hiç duraklatmaz ve aylık kotayı birkaç günde bitirir.
> - Durumu görmek istediğinizde `API_BASE_URL/health` adresini kendiniz açın (13a).

### Bilinen sınırlar (demo zamanlaması)
**Gece kuralı (her ortamda):** zamanlanmış hasta e-postaları (24 saat ve 2 saat hatırlatması, sonraki seans daveti, kontrol hatırlatması,
anket) klinik saatiyle **21:00–10:00 arasında gönderilmez**. Gönderim anında denetlenir; gece denk gelirse deneme sayılmadan 10:00'a
ertelenir. Kod, onay, değişiklik, iptal ve silme talebi e-postaları anında gider.

Demoda bildirim işi yalnızca **10:05** ve **18:05**'te (İstanbul) çalıştığı için zamanlanan e-postalar o çalıştırmaya kadar bekler:

| E-posta | Normalde (15 dakikada bir) | Demoda (10:05 ve 18:05) |
|---|---|---|
| **24 saat hatırlatması** | Randevudan ~24 saat önce (gece denk gelirse 10:00'da) | Randevu saati **10:05'e kadar** (ör. 09:30): önceki gün 10:05'te, ~19–24 saat önce. **10:05–18:05 arası** (ör. 14:00): önceki gün 18:05'te, ~16–24 saat önce. **18:05'ten sonra** (ör. 19:00): randevu günü 10:05'te, ~8–14 saat önce. En fazla ~16 saat kayar; hiçbiri gece gitmez. |
| **2 saat hatırlatması** | Randevudan ~2 saat önce (gece denk gelirse 10:00'da; 10:00'dan önceki randevulara gitmez) | Yalnızca saati 10:05–12:05 ve 18:05–20:05 arasındaki randevulara gider; diğerlerine **hiç gitmez** (demo kliniğinde kapatın, 14). |
| **Memnuniyet anketi** | "Geldi"den 3 saat sonra (gece denk gelirse ertesi gün 10:00) | "Geldi" ~15:00'ten önce işaretlenirse **aynı gün 18:05**'te (3–8 saat sonra); sonra işaretlenirse **ertesi gün 10:05**'te (~16–19 saat sonra). Bağlantı gönderimden itibaren 7 gün geçerli. |
| Sonraki seans daveti, 6 ay kontrolü | Gün içinde (10:00–20:00) ilk çalıştırmada | 10:05 veya 18:05'te (günde en fazla bir kez) |
| Gönderilemeyen e-postanın yeniden denenmesi | 15–30 dakika sonra | Bir sonraki çalıştırmada (8–16 saat sonra). Geçici hatada 48 saat boyunca, yani ~4 kez denenir. |
| Günlük gönderim sınırı (Brevo 300) dolunca | Ertesi gün 03:05'ten sonra (zamanlanmışlar 10:00'da) | Ertesi gün 10:05'te |

Gerçek klinikte veritabanı ücretli plana alınıp `NotificationsSchedule` `0 */15 * * * *` yapılınca bu kaymalar kalkar.

---

## 1. Azure hesabı

1. <https://azure.microsoft.com/free> adresine gidin ve **Start free** / **Ücretsiz başlayın**'a tıklayın.
2. Microsoft hesabınızla giriş yapın (yoksa oluşturun). Mümkünse Devora için ayrı bir hesap kullanın.
3. Telefon doğrulamasını ve kart bilgilerini girin. Kart kimlik doğrulaması içindir; ücretsiz hesapta sizden izinsiz ücret çekilmez.
4. Kurulum bitince <https://portal.azure.com> açılır. Bu ekran **Azure Portal**'dır; rehberin geri kalanı burada geçer.
5. Sağ üstteki profil simgesi → **Switch directory** altında tek bir dizin (tenant) görünmeli.

> **Not defterine yazın:** —

## 2. Bütçe uyarısı (1 $)

Bir şey yanlışlıkla ücretli plana geçerse hemen haberiniz olsun.

1. Üstteki arama çubuğuna **Cost Management** yazın → **Cost Management**.
2. Soldaki menüden **Budgets** → **+ Add**.
3. **Scope**: aboneliğiniz (ör. "Azure subscription 1").
4. **Name**: `planmi-1-dolar`. **Reset period**: Monthly. **Amount**: `1`. → **Next**.
5. **Alert conditions**:
   - Type **Actual**, % of budget **50** (0,5 $ harcanınca);
   - ikinci satır Type **Forecasted**, % **100** (ay sonunda 1 $'ı geçecek görünürse).
6. **Alert recipients (email)**: kendi e-posta adresiniz. → **Create**.

> Bütçe harcamayı **durdurmaz**, yalnızca e-posta gönderir. Ücret yazabilecek ayarları rehber ayrıca uyarır.

## 3. Kaynak grubu

Kaynak grubu, PlanMi'nin tüm parçalarını bir arada tutan klasördür. Silince içindeki her şey silinir.

1. Arama çubuğu → **Resource groups** → **+ Create**.
2. **Subscription**: aboneliğiniz. **Resource group**: `rg-planmi-prod`. **Region**: **West Europe**.
3. **Review + create** → **Create**.

> **Not defterine yazın:** kaynak grubu adı → GitHub değişkeni `AZURE_RESOURCE_GROUP`.

## 4. Azure SQL veritabanı (ücretsiz teklif)

1. Arama çubuğu → **Azure SQL** → **+ Create** → **SQL databases** kutusunda **Single database** → **Create**.
2. Sayfanın üstünde **"Want to try Azure SQL Database for free?"** bandını görürseniz **Apply offer**'a tıklayın.
   Bant yoksa ücretsiz teklif bu abonelikte zaten kullanılıyor olabilir (aboneliğe en fazla 10 ücretsiz veritabanı); durup bana yazın.
3. **Basics** sekmesi:
   - **Resource group**: `rg-planmi-prod`.
   - **Database name**: `planmi-db`.
   - **Server** → **Create new**:
     - **Server name**: `planmi-sql`;
     - **Location**: West Europe;
     - **Authentication method**: *Use SQL authentication*;
     - **Server admin login**: bir kullanıcı adı uydurun (ör. `planmiadmin`). `admin` ve `sa` kabul edilmez;
     - **Password**: uzun, rastgele bir şifre. Bir şifre yöneticisine kaydedin. → **OK**.
   - **Free database offer** bölümünde **"Behavior when free limit reached"**:
     **Auto-pause the database until next month** seçin.
     > ⚠️ **"Continue using database for additional charges"** seçmeyin. Bu seçenek kota dolunca ücret yazar ve sonradan geri
     > alınamaz.
4. **Networking** sekmesi:
   - **Connectivity method**: *Public endpoint*.
   - **Allow Azure services and resources to access this server**: **Yes** (App Service ve Functions bağlanabilsin).
   - **Add current client IP address**: No. Bilgisayarınızdan bağlanmanız gerekmiyor.
5. **Security** ve **Additional settings** sekmelerinde varsayılanlar kalsın (**Use existing data: None**).
6. **Review + create**: özette **"Free"** / **"Free amount"** ifadesini görün → **Create**. Birkaç dakika sürer.
7. Bitince **Go to resource** → soldan **Settings → Connection strings** → **ADO.NET (SQL authentication)** sekmesindeki metni
   kopyalayın. Metindeki `{your_password}` yerine 3. adımdaki şifreyi koyun ve sonundaki `Connection Timeout=30` değerini `60` yapın
   (duraklamış veritabanının uyanması birkaç saniye ile bir dakika arası sürer).

   Biçim (gerçek değer yazmayın):
   `Server=tcp:<sunucu>.database.windows.net,1433;Initial Catalog=planmi-db;Persist Security Info=False;User ID=<kullanıcı>;Password=<şifre>;MultipleActiveResultSets=False;Encrypt=True;TrustServerCertificate=False;Connection Timeout=60;`

### 4a. Yedek saklama süresini doğrulayın (KVKK)
KVKK metni (şablon 2026.3), silinen verinin **yedeklerden en geç 7 gün içinde** kalktığını söyler. Bu cümle Azure SQL'in yedek saklama
süresine bağlıdır. Doğrulamak için:

1. **SQL server** sayfası (`planmi-sql`, veritabanı değil) → soldan **Data management → Backups** → **Retention policies** sekmesi.
2. `planmi-db` satırında **PITR** (point-in-time restore) **7 days** olmalı. **LTR** (long-term retention) sütunları
   (weekly/monthly/yearly) **boş / "Not configured"** olmalı.
3. Ücretsiz teklifte (**Auto-pause until next month** seçiliyken) PITR 7 güne sabittir ve LTR hiç sunulmaz; ekranda başka bir değer
   görmemeniz gerekir.
4. **Farklı bir değer görürseniz** (ör. PITR 14 gün veya LTR açık) hiçbir şeyi değiştirmeden bana yazın. KVKK metnindeki süre
   (`DataRetention.BackupRetentionDays`, şu an 7) ve envanter tablosu birlikte güncellenmeli, yeni şablon sürümü çıkmalı ve
   hukukçu teyidi listesine eklenmeli.
5. **LTR'yi hiçbir zaman açmayın.** Açılırsa anonimleştirilen veri yıllarca yedekte kalır ve KVKK metni yanlış olur.

### 4b. Kota uyarısı (önerilir)
1. Veritabanı (`planmi-db`) → **Overview** → **Free amount remaining** grafiği. Kalan vCore saniyesini burada görürsünüz.
2. Soldan **Monitoring → Alerts** → **+ Create → Alert rule**.
   - **Signal**: *Free amount remaining*;
   - **Threshold**: Static, *Less than* `10000`.
   - **Actions**: e-postanızla bir action group oluşturun. → **Create**.

> **Not defterine yazın:**
> - SQL sunucu adı;
> - bağlantı dizesi (**GİZLİ**; yalnızca adım 10'da portala girilecek).

## 5. Storage (görseller)

Klinik logosu, kapak, galeri ve hekim fotoğrafları burada durur ve herkese açık bağlantıyla sunulur. Bunlar hasta verisi değildir;
galeriye hasta görseli yüklemek zaten yasaktır.

1. Arama çubuğu → **Storage accounts** → **+ Create**.
2. **Basics**:
   - **Resource group**: `rg-planmi-prod`.
   - **Storage account name**: `planmistorage` (benzersiz olmalı).
   - **Region**: West Europe.
   - **Primary service**: *Azure Blob Storage or Azure Data Lake Storage Gen 2*.
   - **Performance**: Standard.
   - **Redundancy**: **LRS**.
3. **Advanced**:
   - **Require secure transfer**: açık.
   - **Allow enabling anonymous access on individual containers**: **açık** (görseller tarayıcıda açılabilsin).
   - **Minimum TLS version**: 1.2.
4. **Review + create** → **Create** → **Go to resource**.
5. Soldan **Data storage → Containers** → **+ Container**:
   - **Name**: `planmi-public`;
   - **Anonymous access level**: **Blob (anonymous read access for blobs only)**. → **Create**.
   (Kapsayıcı oluşturulmazsa API ilk yüklemede kendisi aynı ayarla oluşturur.)
6. Soldan **Security + networking → Access keys** → **key1** → **Connection string** → **Show** → kopyalayın.

> **Not defterine yazın:**
> - Blob adresi `https://<storage-adı>.blob.core.windows.net` → GitHub değişkeni `CSP_IMG_SOURCES`;
> - bağlantı dizesi (**GİZLİ**).

## 6. App Service F1 (API)

1. Arama çubuğu → **App Services** → **+ Create** → **Web App**.
2. **Basics**:
   - **Resource group**: `rg-planmi-prod`.
   - **Name**: `planmi-api`.
   - **Secure unique default hostname**: açık kalabilir (adres `planmi-api-xxxx.westeurope-01.azurewebsites.net` gibi olur).
   - **Publish**: *Code*.
   - **Runtime stack**: **.NET 10 (LTS)**.
   - **Operating System**: **Linux**.
   - **Region**: West Europe.
   - **Pricing plan** → **Create new** (`asp-planmi`) → **Explore pricing plans** → **Dev/Test** → **Free F1** → **Select**.
3. **Deployment** sekmesi: **Continuous deployment**: *Disable*. Dağıtımı GitHub Actions yapacak (adım 11).
4. **Monitoring** sekmesi: **Enable Application Insights**: *No* (F1'de gereksiz; loglar için Log stream yeterli).
5. **Review + create** → **Create** → **Go to resource**.
6. **Overview** → **Default domain** değerini kopyalayın.
7. Soldan **Settings → Configuration** (bazı portallarda **Settings → Configuration → General settings**):
   - **HTTPS Only**: On.
   - **Minimum TLS version**: 1.2.
   - **FTP state**: *FTPS only* veya *Disabled*.
   - **Startup Command**: `dotnet PlanMi.Api.dll`.
   - **Save**.
8. **Health check** (soldan **Monitoring → Health check**) **kapalı kalsın**: F1'in günlük CPU kotasını harcar.

> **Not defterine yazın:**
> - `https://<Default domain>` → GitHub değişkeni `API_BASE_URL` (sonunda `/` olmadan);
> - App Service adı → `AZURE_API_APP_NAME`.

## 7. Azure Functions (zamanlanmış işler)

1. Arama çubuğu → **Function App** → **+ Create** → **Flex Consumption** → **Select**.
2. **Basics**:
   - **Resource group**: `rg-planmi-prod`.
   - **Function App name**: `planmi-jobs`.
   - **Region**: West Europe. Listede yoksa Flex bu bölgede o an sunulmuyor demektir; *North Europe* seçin ve bana yazın.
   - **Runtime stack**: **.NET**, **Version**: **10 (LTS), isolated worker model**.
   - **Instance size**: **512 MB** (en küçüğü yeterli).
3. **Storage** sekmesi: **Storage account** olarak 5. adımdaki `planmistorage`'ı seçin (Functions kendi iç verisini ve dağıtım
   paketini burada ayrı kapsayıcılarda tutar).
4. **Networking**: varsayılan (public access açık).
5. **Monitoring**: **Enable Application Insights**: *Yes*, yeni bir kaynak (ücretsiz 5 GB/ay). Functions loglarını ve hatalarını burada
   görürsünüz.
6. **Deployment**: **Continuous deployment**: *Disable*.
7. **Review + create** → **Create** → **Go to resource**.
8. Soldan **Settings → Scale and concurrency**:
   - **Always ready instances**: **0** olmalı (0 değilse 0 yapın; boşta da ücret yazar).
   - **Maximum instance count**: izin verilen en küçük değer.
   - **Save**.

> **Not defterine yazın:** Function App adı → GitHub değişkeni `AZURE_FUNCTIONS_APP_NAME`.

## 8. Static Web Apps (web arayüzü)

1. Arama çubuğu → **Static Web Apps** → **+ Create**.
2. **Basics**:
   - **Resource group**: `rg-planmi-prod`.
   - **Name**: `planmi-web`.
   - **Plan type**: **Free**.
   - **Region** (Azure Functions API and staging details): West Europe.
   - **Deployment details → Source**: **Other**. *GitHub* seçmeyin; o seçenek repoya kendi iş akışını ekler.
3. **Review + create** → **Create** → **Go to resource**.
4. **Overview** → **URL** değerini kopyalayın (ör. `https://kelime-kelime-1234.azurestaticapps.net`).

> PlanMi kendi girişini (JWT) kullanır; Static Web Apps'in yerleşik oturum açması **kullanılmaz**. Ayar gerekmez.

> **Not defterine yazın:**
> - URL → GitHub değişkeni `WEB_URL`, App Service'te `Cors__AllowedOrigins` ve `App__PublicWebUrl` (sonunda `/` olmadan);
> - Static Web App adı → `AZURE_STATIC_WEB_APP_NAME`.

## 9. Brevo SMTP (e-posta)

Ayrıntılı DNS ve alan adı notları README → "5) E-posta (Brevo)" bölümünde.

1. <https://www.brevo.com> → ücretsiz hesap açın.
2. **Senders, Domains & Dedicated IPs → Senders → Add a sender**:
   - görünen ad `PlanMi`;
   - e-posta: Devora'nın demo Gmail adresi.
   Brevo'nun gönderdiği doğrulama e-postasındaki bağlantıya tıklayın. Gmail ile gönderilen e-postalar spam'e düşebilir; demoda
   kabul edildi. Alan adı alınınca gönderici o alan adına taşınacak (Yapılacaklar).
3. **SMTP & API → SMTP** sekmesi:
   - **SMTP server** `smtp-relay.brevo.com`, **Port** `587`;
   - **Login** (ör. `xxxx@smtp-brevo.com`);
   - **Generate a new SMTP key** → anahtarı kopyalayın (bir kez gösterilir).
4. Ücretsiz plan **günde 300 e-posta** gönderir; PlanMi bu sınırı `Email__DailyLimit=300` ile bilir.

> **Not defterine yazın:**
> - SMTP login;
> - SMTP anahtarı (**GİZLİ**);
> - gönderici adresi (yalnızca ortam değişkenine girilir, repoya yazılmaz).

## 10. Ortam değişkenleri

Değerler **Azure Portal**'da girilir:
- App Service veya Function App → soldan **Settings → Environment variables** → **App settings** sekmesi → **+ Add**.
- Her satır için **Name** ve **Value** yazın. Hepsi bitince sayfanın altındaki **Apply** → **Confirm**. Uygulama yeniden başlar.
- **Deployment slot setting** kutusunu işaretlemeyin.

Rastgele bir JWT anahtarı üretmek için (Windows PowerShell):
```powershell
[Convert]::ToBase64String((1..48 | ForEach-Object { Get-Random -Max 256 }))
```

### 10a. App Service (`planmi-api`)

| Ad | Örnek biçim (gerçek değer değil) | Not |
|---|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Production` | **Zorunlu.** Canlı ortam denetimleri bununla açılır |
| `ConnectionStrings__Default` | `Server=tcp:<sunucu>.database.windows.net,1433;Initial Catalog=planmi-db;…;Connection Timeout=60;` | **Gizli.** Adım 4 |
| `Jwt__SigningKey` | 64 karakterlik rastgele metin | **Gizli.** En az 32 karakter; örnek değer (`CHANGE_ME…`) reddedilir |
| `Cors__AllowedOrigins` | `https://<web-adresi>.azurestaticapps.net` | **Zorunlu.** Yalnızca https, localhost yok, sonda `/` yok. Birden fazlaysa virgülle |
| `App__PublicWebUrl` | `https://<web-adresi>.azurestaticapps.net` | **Zorunlu.** E-posta bağlantıları buraya gider; CORS listesinde olmalı |
| `Seed__SuperAdminEmail` | `<sizin e-postanız>` | **Zorunlu (ilk açılış).** Varsayılan süper admin yoktur |
| `Seed__SuperAdminPassword` | en az 10 karakter, harf + rakam | **Gizli.** İlk girişten sonra **bu satırı silin** (aşağıya bakın) |
| `Seed__SuperAdminName` | `Devora Admin` | |
| `Email__Provider` | `Smtp` | |
| `Email__Smtp__Host` | `smtp-relay.brevo.com` | |
| `Email__Smtp__Port` | `587` | |
| `Email__Smtp__UseStartTls` | `true` | |
| `Email__Smtp__Username` | `<brevo-smtp-login>` | |
| `Email__Smtp__Password` | `<brevo-smtp-anahtarı>` | **Gizli** |
| `Email__FromAddress` | `<brevo'da doğrulanan gönderici>` | Repoya yazılmaz |
| `Email__FromName` | `PlanMi` | |
| `Email__DailyLimit` | `300` | Brevo ücretsiz |
| `Email__ImmediateReserve` | `20` | |
| `Storage__Provider` | `AzureBlob` | |
| `Storage__AzureBlob__ConnectionString` | `DefaultEndpointsProtocol=https;AccountName=<ad>;AccountKey=<anahtar>;EndpointSuffix=core.windows.net` | **Gizli.** Adım 5 |
| `Storage__AzureBlob__Container` | `planmi-public` | |
| `Ai__Provider` | `None` | Önce kapalı; gerçek AI testi adım 13'te `Groq` |
| `Ai__Groq__ApiKey` | `<groq-anahtarı>` | **Gizli.** Yalnızca AI testinde |
| `Ai__Gemini__ApiKey` | `<gemini-anahtarı>` | **Gizli.** Groq'un yedeği. Ücretsiz katman yalnızca uydurma verilerle (aşağıda 13c) |
| `ForwardedHeaders__Enabled` | `true` | **Zorunlu.** Rate limit ve audit gerçek IP'yi görsün |
| `Jobs__InProcessIntervalSeconds` | `0` | İşleri Functions çalıştırır |
| `Jobs__AllowManualKvkkRun` | `false` | **Zorunlu.** `true` ise API açılmaz |
| `Database__MigrateOnStartup` | `true` | İlk açılışta tablolar oluşur |
| `Demo__AllowSeed` | *(yok)* | **Yalnızca** demo verisi kurulurken geçici olarak `true`; sonra silinir (adım 14) |
| `Demo__Password` | en az 10 karakter, harf + rakam | **Gizli.** Demo hesaplarının şifresi; repodaki geliştirme şifresi reddedilir |

Canlı ortamda (`Production`) API açılırken şunları denetler; biri hatalıysa veritabanına dokunmadan durur ve Log stream'de hangi
değişkenin yanlış olduğunu yazar:
- CORS ve web adresi https olmalı, localhost veya joker (`*`) olmamalı;
- JWT anahtarı örnek değer olmamalı;
- `Jobs__AllowManualKvkkRun` false olmalı;
- SMTP kullanıcı adı varken şifre olmalı;
- seçilen AI sağlayıcısının anahtarı olmalı;
- `Ai__Provider=Fake` olmamalı;
- veritabanında süper admin yoksa `Seed__*` dolu olmalı.

**İlk girişten sonra (sırayla):**
1. `WEB_URL/login`'de `Seed__SuperAdminEmail` ve `Seed__SuperAdminPassword` ile giriş yapın.
2. Sol menünün en altındaki **Hesabım**'a girin. **Mevcut şifre**: Seed'e girdiğiniz şifre; **Yeni şifre** ve tekrarı: yeni,
   başka hiçbir yerde kullanmadığınız bir şifre (en az 10 karakter, harf + rakam). **Şifreyi değiştir**'e basın.
3. "Şifreniz değiştirildi" mesajı çıkar ve tüm oturumlar kapanır. **Yeniden giriş yap** → **yeni** şifreyle girin.
4. App Service → **Environment variables** → `Seed__SuperAdminPassword` satırını silin (**Delete** → **Apply** → **Confirm**).
   Uygulama yeniden başlar.
5. Bir dakika sonra yeni şifreyle tekrar giriş yapın; çalışıyorsa tamam.

Süper admin artık veritabanında var; Seed değişkenleri yalnızca hiç süper admin yokken kullanılır. API bunlar olmadan sorunsuz
açılır (otomatik testle doğrulandı). `Seed__SuperAdminEmail` satırı kalabilir (gizli değil) ama isterseniz onu da silebilirsiniz.
Seed şifresi ortamda kalırsa API her açılışta loga "remove Seed__SuperAdminPassword" uyarısı yazar.

### 10b. Function App (`planmi-jobs`)

API ile **aynı değerler**; JWT, CORS, AI, Storage ve Seed gerekmez.

| Ad | Örnek biçim | Not |
|---|---|---|
| `ConnectionStrings__Default` | API'deki ile aynı | **Gizli** |
| `App__PublicWebUrl` | `https://<web-adresi>.azurestaticapps.net` | E-postalardaki bağlantılar |
| `Email__Provider`, `Email__Smtp__Host`, `Email__Smtp__Port`, `Email__Smtp__UseStartTls`, `Email__Smtp__Username`, `Email__Smtp__Password`, `Email__FromAddress`, `Email__FromName`, `Email__DailyLimit`, `Email__ImmediateReserve` | API'deki ile aynı | Şifre **gizli** |
| `NotificationsSchedule` | `0 5 7,15 * * *` | **Zorunlu.** Bildirim işinin zamanı (UTC; 10:05 ve 18:05 İstanbul). Gerçek klinikte ücretli veritabanıyla `0 */15 * * * *` |

Functions'ın kendi ayarlarına (`AzureWebJobsStorage`, `FUNCTIONS_EXTENSION_VERSION`, `APPLICATIONINSIGHTS_CONNECTION_STRING` vb.)
**dokunmayın**. KVKK gece işinin saati kodda sabittir: her gece 03:00 İstanbul.

### 10c. GitHub (adım 11'de girilecek)

| Ad | Tür | Nereye | Örnek biçim |
|---|---|---|---|
| `AZURE_DEPLOY_ENABLED` | Variable | **Repo** (Settings → Secrets and variables → Actions → *Variables*) | `true` (girilene kadar deploy işleri atlanır) |
| `AZURE_CLIENT_ID` | Secret | **production** ortamı | `00000000-0000-0000-0000-000000000000` (kimliğin Client ID'si) |
| `AZURE_TENANT_ID` | Secret | production | aynı biçim (Tenant ID) |
| `AZURE_SUBSCRIPTION_ID` | Secret | production | aynı biçim (Subscription ID) |
| `AZURE_RESOURCE_GROUP` | Variable | production | `rg-planmi-prod` |
| `AZURE_API_APP_NAME` | Variable | production | `planmi-api` |
| `AZURE_FUNCTIONS_APP_NAME` | Variable | production | `planmi-jobs` |
| `AZURE_STATIC_WEB_APP_NAME` | Variable | production | `planmi-web` |
| `API_BASE_URL` | Variable | production | `https://planmi-api-xxxx.westeurope-01.azurewebsites.net` |
| `WEB_URL` | Variable | production | `https://kelime-kelime-1234.azurestaticapps.net` |
| `CSP_IMG_SOURCES` | Variable | production | `https://planmistorage.blob.core.windows.net` |
| `MAP_TILE_URL`, `MAP_TILE_ATTRIBUTION`, `MAP_PROVIDER_NAME` | Variable | production | **Boş bırakın.** Harita yerine "Yol tarifi al" görünür. OSM'nin karo sunucusu canlıda yasak (Yapılacaklar: ticari sağlayıcı) |

Web arayüzünün güvenlik politikası (CSP) derlenirken yalnızca `API_BASE_URL`, `CSP_IMG_SOURCES` ve (varsa) harita adresinden oluşur.
Deploy iş akışı bu adreslerin https olduğunu ve localhost olmadığını denetler; değilse dağıtmaz.

## 11. GitHub ile güvenli dağıtım (OIDC)

GitHub Actions, Azure'a **şifresiz** bağlanır. Azure'da bir kimlik oluşturup ona "yalnızca `dilarasmnc/planmi` reposunun `production`
ortamından gelen işlere güven" dersiniz. Repoda uzun ömürlü parola, publish profile veya dağıtım anahtarı saklanmaz.

**Yetki kapsamı (zorunlu):**
- **Rol:** `Contributor` **yalnızca `rg-planmi-prod` kaynak grubu** kapsamında. **Abonelik kapsamında verilmez.** Böylece kimlik
  aboneliğinizdeki başka kaynak gruplarını, faturalamayı veya yetkileri göremez ve değiştiremez. Contributor rol atayamaz.
- **Güven:** federated credential **yalnızca `production` ortamına** bağlı (`repo:dilarasmnc/planmi:environment:production`).
  Dal, pull request veya etiket için credential eklenmez. `production` ortamı yalnızca `main` dalından çalışır (11b).

### 11a. Azure'da kimlik
1. Arama çubuğu → **Managed Identities** → **+ Create**.
   - **Resource group**: `rg-planmi-prod`;
   - **Region**: West Europe;
   - **Name**: `id-planmi-github`. → **Review + create** → **Create** → **Go to resource**.
2. **Overview**'dan **Client ID**'yi kopyalayın. **Tenant ID** için arama çubuğu → **Microsoft Entra ID** → **Overview** →
   **Tenant ID**. **Subscription ID** için arama çubuğu → **Subscriptions** → aboneliğiniz → **Subscription ID**.
3. Kimliğin sayfasında soldan **Settings → Federated credentials** → **+ Add credential**:
   - **Federated credential scenario**: *GitHub Actions deploying Azure resources*.
   - **Organization**: `dilarasmnc`. **Repository**: `planmi`.
   - **Entity**: **Environment**. **Environment name**: `production`. *Branch*, *Pull request* veya *Tag* **seçmeyin**.
   - **Name**: `github-production`.
   - **Subject identifier** kutusunda tam olarak `repo:dilarasmnc/planmi:environment:production` yazdığını kontrol edin → **Add**.
   - Bu kimlikte **yalnızca bu tek** federated credential olsun. Böylece Azure yalnızca bu reponun `production` ortamında çalışan
     işlere güvenir; başka dal, pull request veya başka bir repo bu kimliği kullanamaz.
4. Yetki verin. ⚠️ Rolü **abonelik (Subscriptions) sayfasından değil**, kaynak grubunun kendi sayfasından verin:
   **Resource groups** → `rg-planmi-prod` → soldan **Access control (IAM)** → **+ Add → Add role assignment**.
   - **Role** sekmesi: **Privileged administrator roles** → **Contributor** → **Next**. Kimlik yalnızca bu kaynak grubunda
     yetkili olur; aboneliğin geri kalanına erişemez.
   - **Members** sekmesi: **Assign access to**: *Managed identity* → **+ Select members** → Managed identity: *User-assigned* →
     `id-planmi-github` → **Select**.
   - **Review + assign** sekmesinde **Scope** satırı `/subscriptions/…/resourceGroups/rg-planmi-prod` ile bitmeli. Yalnızca
     `/subscriptions/…` görünüyorsa **durun**, geri dönüp kaynak grubundan yeniden başlayın. Doğruysa **Review + assign**.
   - Kontrol: `rg-planmi-prod` → **Access control (IAM)** → **Role assignments**: `id-planmi-github` → **Contributor**, **Scope**
     sütununda *This resource*. Aboneliğinizin **Access control (IAM) → Role assignments** listesinde de görünür; orada **Scope**
     `rg-planmi-prod` olmalı. Abonelik listesinde *This resource* yazıyorsa rol abonelik kapsamında verilmiştir: o atamayı
     **Remove** ile silip bu adımı kaynak grubundan tekrarlayın.

### 11b. GitHub'da ortam ve değerler
1. <https://github.com/dilarasmnc/planmi> → **Settings** → **Environments** → **New environment** → ad: `production` → **Configure**.
   - **Deployment branches and tags**: *Selected branches and tags* → **Add** → `main`. Yalnızca main dağıtılır.
   - İsteğe bağlı: **Required reviewers**'a kendinizi ekleyin. Her dağıtımda Actions'ta "Review deployments" onayı istenir.
   - **Environment secrets** → **Add environment secret**: `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID`.
   - **Environment variables** → **Add environment variable**: 10c tablosundaki production değişkenleri.
2. **Settings → Secrets and variables → Actions → Variables** sekmesi (repo düzeyi) → **New repository variable** →
   `AZURE_DEPLOY_ENABLED` = `true`. Bunu **en son** girin.

> `AZURE_DEPLOY_ENABLED` yokken **Deploy (Azure)** iş akışı her çalıştığında işleri "skipped" (atlandı) olarak görünür. Bu bir
> hata değildir; mevcut CI (Backend, Frontend, E2E, Repo hygiene) etkilenmez.

## 12. İlk deploy

1. GitHub → **Actions** → solda **Deploy (Azure)** → **Run workflow** → Branch `main` → **Run workflow**.
2. İşler sırayla çalışır:
   - **Ön kontrol**: aynı commit'in testleri yeşil mi?
   - **API (App Service)**: derler, dağıtır, `/health` yanıt verene kadar bekler. İlk açılışta tablolar oluşturulur ve süper admin
     açılır; F1'de 2–5 dakika sürebilir.
   - **Zamanlanmış işler (Functions)**.
   - **Web (Static Web Apps)**: dağıtır, sitenin açıldığını ve CSP/HSTS başlıklarını denetler.
3. Hepsi yeşilse sonraki dağıtımlar kendiliğinden olur: main'e her push'ta E2E bittikten sonra.
4. Kırmızı biterse **15. Sorun giderme**'ye bakın. İşin logunu (gizli değer içermez) bana iletebilirsiniz.

## 13. Doğrulama

Aşağıdakileri sırayla yapın, her maddeyi işaretleyin.

### 13a. Temel
- [ ] Tarayıcıda `API_BASE_URL/health` → `Healthy`.
- [ ] `WEB_URL` açılıyor; `WEB_URL/login`'de `Seed__SuperAdminEmail` ve şifreyle giriş yapılıyor.
- [ ] Tarayıcı geliştirici araçları (F12) → **Console**'da kırmızı CORS veya CSP hatası yok.
- [ ] Süper admin şifresini panelden (**Hesabım**) değiştirdiniz, sonra App Service'ten `Seed__SuperAdminPassword` satırını
      sildiniz ve yeni şifreyle yeniden giriş yaptınız (10a).
- [ ] Hiçbir dış izleme (uptime) servisi, availability test veya Health check kurulu değil (0, "Dışarıdan izleme").
- [ ] Süper admin → yeni bir klinik açın. Yönetici davet e-postası gelir (Brevo, 13b).
- [ ] Klinik ayarlarında bir hekim fotoğrafı veya logo yükleyin; görsel görünüyor (Blob + CSP).
- [ ] Tanıtım sayfasını yayınlayın; `WEB_URL/klinik/<slug>` açılıyor, harita yerine "Yol tarifi al" var.

### 13b. Brevo ile gerçek e-posta
- [ ] **Şifre sıfırlama:** giriş sayfasında "Şifremi unuttum" → kendi adresiniz → e-posta geliyor; gönderen adı ve bağlantı `WEB_URL` ile
      başlıyor.
- [ ] **Online randevu kodu:** yayındaki klinik sayfasında "Randevu Al" → kendi e-postanız → 6 haneli kod gövdede, konu satırında
      yok.
- [ ] **Randevu onayı:** gelen e-postada görünen ad "{Klinik adı} · PlanMi". Yanıtla'ya basınca kliniğin e-postası çıkıyor
      (Reply-To; klinik ayarlarında e-posta girildiyse). Altta "Verilerimin silinmesini istiyorum" bağlantısı var.
- [ ] E-posta spam'e düştüyse "spam değil" işaretleyin (Gmail göndericisiyle beklenen bir durum).
- [ ] Brevo → **Transactional → Logs**: gönderimler "Delivered".

### 13c. Gerçek Groq/Gemini testi
Anahtarları Groq (<https://console.groq.com>) ve Google AI Studio (<https://aistudio.google.com>) konsollarından alın ve
**yalnızca App Service'e** girin. Model değişkeni eklemeyin (koddaki varsayılan kullanılır).
Gemini'nin ücretsiz katmanındaki içerik Google'ın ürün geliştirmesinde kullanılır: denemede yalnızca **uydurma** şikâyet yazın, gerçek
hastayla ücretli katman gerekir.
1. App Service → Environment variables:
   - `Ai__Provider` = `Groq`;
   - `Ai__Groq__ApiKey` ve `Ai__Gemini__ApiKey` değerleri;
   - **Apply**.
2. **Tedavi önerisi (3.6):** online randevu 1. adımda:
   - açık rıza ve AI aktarım kutularını işaretleyin;
   - "Dişim sıcak soğukta sızlıyor" yazın → "Uygun tedaviyi öner" → listeden bir tedavi "Önerilen" olarak geliyor;
   - "Yüzüm şişti ve ateşim var" yazın → acil uyarısı + klinik telefonu (AI'dan bağımsız).
3. **İçerik asistanı (3.7):** panelde Tanıtım sayfası → Hakkımızda → AI taslağı.
   - Taslak forma kendiliğinden girmiyor; "Uygula" → "Kaydet" ile giriyor.
   - Metinde fiyat, "garanti" veya teşekkür ifadesi yok.
4. **Gemini yedeği:** `Ai__Groq__ApiKey` sonuna bir harf ekleyerek anahtarı geçici olarak bozun → **Apply** → 2. adımı tekrarlayın.
   Öneri yine geliyor (Gemini'den). Anahtarı düzeltin → **Apply**.
5. Hata durumunda hasta tarafında "öneri alınamadı" görünür ve elle seçim çalışır. Log stream'de yalnızca hata türü yazar; şikâyet
   metni yazmaz. `AI model not found` görürseniz sağlayıcı modeli kapatmıştır (README → "Gerçek Groq/Gemini testi").

### 13d. Zamanlanmış işler
- [ ] Ertesi sabah panel → süper admin → **Zamanlanmış işler**: 03:00 civarında "Zamanlanmış" tetikleyicili bir KVKK çalıştırması,
      hata 0.
- [ ] **Kuru çalıştır** düğmesi sayıları gösteriyor. **Şimdi çalıştır** canlıda kapalı (bilinçli).
- [ ] Function App → **Overview → Functions**: `KvkkNightly` ve `Notifications` listede. **Invocations** sekmesinde başarılı
      çalıştırmalar var.
- [ ] Veritabanı → **Overview → Free amount remaining**: ertesi gün kalan kota hâlâ yüksek (her gün birkaç bin vCore saniyesinden
      fazla düşmemeli).

### 13e. KVKK ve yedek
- [ ] 4a'daki yedek saklama ekranı: **PITR 7 gün, LTR yok**. Farklıysa bana yazın; KVKK metni güncellenmeli.
- [ ] `WEB_URL/klinik/<slug>/kvkk` metninde "yedeklerden en geç 7 gün içinde" cümlesi var.

## 14. Demo verisi (isteğe bağlı)

Demo kliniği ("Papatya Diş Kliniği", slug `demo`) yalnızca açık izinle kurulur. Demo hesap şifresi ortam değişkeninden gelir; repodaki
geliştirme şifresi canlıda reddedilir. Komut yalnızca `demo` slug'lı kliniği silip yeniden kurar; diğer kliniklere dokunmaz.

1. App Service → Environment variables:
   - `Demo__AllowSeed` = `true`;
   - `Demo__Password` = demo hesapları için güçlü bir şifre;
   - **Apply**.
2. App Service → soldan **Development Tools → SSH** → **Go**. Açılan terminalde:
   ```bash
   cd /home/site/wwwroot && dotnet PlanMi.Api.dll seed-demo
   ```
   Komut "Demo kliniği kuruldu: … randevu" yazar ve hesapları listeler.

   "bu ortamda kapalı" veya "zorunlu" hatası alırsanız ayarlar SSH oturumuna gelmemiştir. Önce şunu çalıştırın, sonra komutu tekrarlayın:
   ```bash
   while IFS= read -r -d '' kv; do export "$kv"; done < /proc/1/environ
   ```
3. Bitince **`Demo__AllowSeed` satırını silin** (**Delete** → **Apply**). `Demo__Password` kalabilir.
4. Demo hesapları: `yonetici@demo.planmi.local`, `hekim@demo.planmi.local`, `sekreter@demo.planmi.local`, şifre `Demo__Password`.
   Bu adresler gerçek değildir; bu hesaplara giden e-postalar teslim edilemez.
5. Demo kliniğinin ayarlarından **2 saat hatırlatmasını** kapatın (bildirim işi demoda günde iki kez çalışır).

## 15. Sorun giderme

| Belirti | Bakılacak yer / çözüm |
|---|---|
| Deploy "skipped" | Repo değişkeni `AZURE_DEPLOY_ENABLED` = `true` mu? (production ortamında değil, **repo** düzeyinde) |
| **Free amount remaining** her gün hızla düşüyor | Dış izleme servisi, availability test veya Health check açık mı (0, "Dışarıdan izleme")? `NotificationsSchedule` `0 5 7,15 * * *` mi (10b)? |
| `azure/login` hatası: *AADSTS70021 / no matching federated identity* | Federated credential'da Organization/Repository/Entity=Environment/`production` birebir mi? İş akışı `production` ortamıyla çalışıyor |
| `AuthorizationFailed` | Kimliğe `rg-planmi-prod` üzerinde **Contributor** rolü verildi mi (11a-4)? Rol atamasından sonra birkaç dakika bekleyin |
| API sağlık kontrolü zaman aşımı | App Service → **Monitoring → Log stream**. "Canlı ortam ayarları eksik veya hatalı" satırı hangi değişkenin yanlış olduğunu yazar |
| "Veritabanında süper admin yok…" | `Seed__SuperAdminEmail/Password` eksik (yalnızca ilk açılışta gerekli) |
| Veritabanına bağlanamıyor | SQL server → **Networking** → "Allow Azure services…" açık mı? Bağlantı dizesinde şifre doğru mu? Ay içinde ücretsiz kota bittiyse veritabanı ay sonuna kadar duraklar (4b'deki uyarı) |
| İlk istek çok yavaş | F1 ve duraklamış veritabanı soğuk başlar (20–60 sn). Demo öncesi siteyi bir kez açın |
| Web'de CORS hatası | `Cors__AllowedOrigins` = `WEB_URL` birebir mi (https, sonda `/` yok)? |
| Görseller görünmüyor | Storage'da "anonymous access" açık mı, kapsayıcı erişimi "Blob" mu? `CSP_IMG_SOURCES` = `https://<storage>.blob.core.windows.net` mı? Değiştirdiyseniz deploy'u yeniden çalıştırın (CSP derlemede yazılır) |
| E-posta gitmiyor | Log stream'de `smtp.auth` → SMTP login/anahtarı. `smtp.5xx` → Brevo'da gönderici doğrulandı mı? Brevo → Logs |
| Hatırlatma gitmiyor | Function App → `Notifications` çalışıyor mu? `NotificationsSchedule` ayarı var mı (yoksa fonksiyon yüklenmez)? |
| Aylık kota hızlı azalıyor | `NotificationsSchedule` 15 dakikalık mı kaldı? Açık bırakılmış bir veritabanı aracı (SSMS) bağlantısı var mı? |
| F1 "quota exceeded" / 403 | F1'in günlük CPU kotası doldu; ertesi gün açılır. Sürekli oluyorsa B1'e geçiş zamanıdır (README) |

## 16. Gerçek kliniğe geçerken

Demo düzeni gerçek hasta verisi için **yeterli değil**. Önce CLAUDE.md → **Yapılacaklar**'daki hukukçu teyitleri alınmalı. Ardından:
- App Service **B1**'e yükseltilmeli (Always On, günlük CPU kotası yok; README → "App Service F1 kısıtları").
- Veritabanı ücretli serverless veya provisioned plana alınmalı ve `NotificationsSchedule` 15 dakikaya döndürülmeli. Yedek saklama süresi
  değişirse KVKK metni (`DataRetention.BackupRetentionDays`) birlikte güncellenmeli ve LTR yine kapalı kalmalı.
- Alan adı alınıp e-posta göndericisi oraya taşınmalı (SPF/DKIM/DMARC).
- Ticari harita karo sağlayıcısı seçilmeli.
- Refresh token httpOnly cookie'ye taşınmalı.
