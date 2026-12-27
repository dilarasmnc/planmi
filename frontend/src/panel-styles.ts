// Panel sayfalarının JS'i ayrı paketlerdedir, stilleri ise ana pakette kalır: sayfalar birbirinin sınıflarını kullanır
// (ör. Raporlar → settings.css) ve aynı sınıf birden çok dosyada tanımlıdır. Tümü baştan ve hep aynı sırayla yüklenince
// görünüm, hangi sayfanın önce açıldığına bağlı olmaz. Yeni panel CSS dosyası buraya da eklenir; sıra değiştirilmez.
import './components/layout.css'
import './features/auth/auth.css'
import './components/legal-text.css'
import './features/calendar/calendar.css'
import './features/clinic/settings.css'
import './features/content/content.css'
import './features/page/page-editor.css'
import './features/reports/reports.css'
import './features/schedule/schedule.css'
import './features/consent/consent.css'
import './features/privacy/privacy.css'
import './features/account/account.css'
