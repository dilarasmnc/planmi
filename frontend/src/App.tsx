import { lazy, Suspense } from 'react'
import { Navigate, Route, Routes } from 'react-router-dom'
import { AppLayout } from './components/AppLayout'
import { RequireAuth } from './components/RequireAuth'
import { ForgotPasswordPage } from './features/auth/ForgotPasswordPage'
import { LoginPage } from './features/auth/LoginPage'
import { ResetPasswordPage } from './features/auth/ResetPasswordPage'
import { HomePage } from './features/home/HomePage'
import './panel-styles'

// Herkese açık klinik sayfası ayrı pakette: ziyaretçi panel kodunu, panel kullanıcısı Leaflet'i indirmez.
const PublicClinicPage = lazy(() => import('./features/public/PublicClinicPage'))
const PublicConsentPage = lazy(() => import('./features/public/PublicConsentPage'))
const PublicBookingPage = lazy(() => import('./features/booking/PublicBookingPage'))
const ManageAppointmentPage = lazy(() => import('./features/booking/ManageAppointmentPage'))
const UnsubscribePage = lazy(() => import('./features/booking/UnsubscribePage'))
const SurveyPage = lazy(() => import('./features/booking/SurveyPage'))
const DataRequestPage = lazy(() => import('./features/booking/DataRequestPage'))

// Panel sayfaları da ayrı paketlerde: her sayfanın kodu ilk açılışında iner (Suspense: AppLayout). Stiller: panel-styles.ts.
const DashboardPage = lazy(() => import('./features/clinic/DashboardPage').then((m) => ({ default: m.DashboardPage })))
const CalendarPage = lazy(() => import('./features/calendar/CalendarPage').then((m) => ({ default: m.CalendarPage })))
const SchedulePage = lazy(() => import('./features/schedule/SchedulePage').then((m) => ({ default: m.SchedulePage })))
const PageEditorPage = lazy(() => import('./features/page/PageEditorPage').then((m) => ({ default: m.PageEditorPage })))
const ReportsPage = lazy(() => import('./features/reports/ReportsPage').then((m) => ({ default: m.ReportsPage })))
const TreatmentTypesPage = lazy(() => import('./features/clinic/TreatmentTypesPage').then((m) => ({ default: m.TreatmentTypesPage })))
const DentistsPage = lazy(() => import('./features/clinic/DentistsPage').then((m) => ({ default: m.DentistsPage })))
const UnitsPage = lazy(() => import('./features/clinic/UnitsPage').then((m) => ({ default: m.UnitsPage })))
const SettingsPage = lazy(() => import('./features/clinic/SettingsPage').then((m) => ({ default: m.SettingsPage })))
const AccountPage = lazy(() => import('./features/account/AccountPage').then((m) => ({ default: m.AccountPage })))
const ConsentTextsPage = lazy(() => import('./features/consent/ConsentTextsPage').then((m) => ({ default: m.ConsentTextsPage })))
const DataRequestsPage = lazy(() => import('./features/privacy/DataRequestsPage').then((m) => ({ default: m.DataRequestsPage })))
const StaffPage = lazy(() => import('./features/clinic/StaffPage').then((m) => ({ default: m.StaffPage })))
const ClinicsPage = lazy(() => import('./features/admin/ClinicsPage').then((m) => ({ default: m.ClinicsPage })))
const UsersPage = lazy(() => import('./features/admin/UsersPage').then((m) => ({ default: m.UsersPage })))
const AuditLogsPage = lazy(() => import('./features/admin/AuditLogsPage').then((m) => ({ default: m.AuditLogsPage })))
const JobsPage = lazy(() => import('./features/admin/JobsPage').then((m) => ({ default: m.JobsPage })))

export default function App() {
  return (
    <Routes>
      <Route path="/" element={<HomePage />} />
      <Route path="/login" element={<LoginPage />} />
      <Route path="/forgot-password" element={<ForgotPasswordPage />} />
      <Route path="/reset-password" element={<ResetPasswordPage />} />
      <Route path="/klinik/:slug" element={<Suspense fallback={null}><PublicClinicPage /></Suspense>} />
      <Route path="/klinik/:slug/kvkk" element={<Suspense fallback={null}><PublicConsentPage /></Suspense>} />
      <Route path="/klinik/:slug/randevu" element={<Suspense fallback={null}><PublicBookingPage /></Suspense>} />
      <Route path="/randevu/:token" element={<Suspense fallback={null}><ManageAppointmentPage /></Suspense>} />
      <Route path="/randevu" element={<Suspense fallback={null}><ManageAppointmentPage /></Suspense>} />
      <Route path="/hatirlatma-iptal" element={<Suspense fallback={null}><UnsubscribePage /></Suspense>} />
      <Route path="/anket" element={<Suspense fallback={null}><SurveyPage /></Suspense>} />
      <Route path="/veri-silme" element={<Suspense fallback={null}><DataRequestPage /></Suspense>} />

      <Route path="/panel" element={<RequireAuth><AppLayout /></RequireAuth>}>
        <Route index element={<DashboardPage />} />
        <Route path="calendar" element={<CalendarPage />} />
        <Route path="schedule" element={<SchedulePage />} />
        <Route path="page" element={<PageEditorPage />} />
        <Route path="reports" element={<ReportsPage />} />
        <Route path="treatment-types" element={<TreatmentTypesPage />} />
        <Route path="dentists" element={<DentistsPage />} />
        <Route path="units" element={<UnitsPage />} />
        <Route path="settings" element={<SettingsPage />} />
        <Route path="account" element={<AccountPage />} />
        <Route path="kvkk" element={<ConsentTextsPage />} />
        <Route path="data-requests" element={<DataRequestsPage />} />
        <Route path="staff" element={<StaffPage />} />
        <Route path="admin/clinics" element={<RequireAuth platformAdmin><ClinicsPage /></RequireAuth>} />
        <Route path="admin/users" element={<RequireAuth platformAdmin><UsersPage /></RequireAuth>} />
        <Route path="admin/audit-logs" element={<RequireAuth platformAdmin><AuditLogsPage /></RequireAuth>} />
        <Route path="admin/jobs" element={<RequireAuth platformAdmin><JobsPage /></RequireAuth>} />
      </Route>
      <Route path="*" element={<Navigate to="/" replace />} />
    </Routes>
  )
}
