import { lazy, Suspense } from 'react'
import { Navigate, Route, Routes } from 'react-router-dom'
import { AppLayout } from './components/AppLayout'
import { RequireAuth } from './components/RequireAuth'
import { AuditLogsPage } from './features/admin/AuditLogsPage'
import { ClinicsPage } from './features/admin/ClinicsPage'
import { UsersPage } from './features/admin/UsersPage'
import { ForgotPasswordPage } from './features/auth/ForgotPasswordPage'
import { LoginPage } from './features/auth/LoginPage'
import { ResetPasswordPage } from './features/auth/ResetPasswordPage'
import { CalendarPage } from './features/calendar/CalendarPage'
import { DashboardPage } from './features/clinic/DashboardPage'
import { StaffPage } from './features/clinic/StaffPage'
import { PageEditorPage } from './features/page/PageEditorPage'
import { ReportsPage } from './features/reports/ReportsPage'
import { SchedulePage } from './features/schedule/SchedulePage'
import { DentistsPage } from './features/clinic/DentistsPage'
import { SettingsPage } from './features/clinic/SettingsPage'
import { UnitsPage } from './features/clinic/UnitsPage'
import { ConsentTextsPage } from './features/consent/ConsentTextsPage'
import { DataRequestsPage } from './features/privacy/DataRequestsPage'
import { AccountPage } from './features/account/AccountPage'
import { JobsPage } from './features/admin/JobsPage'
import { TreatmentTypesPage } from './features/clinic/TreatmentTypesPage'
import { HomePage } from './features/home/HomePage'

// Herkese açık klinik sayfası ayrı pakette: ziyaretçi panel kodunu, panel kullanıcısı Leaflet'i indirmez.
const PublicClinicPage = lazy(() => import('./features/public/PublicClinicPage'))
const PublicConsentPage = lazy(() => import('./features/public/PublicConsentPage'))
const PublicBookingPage = lazy(() => import('./features/booking/PublicBookingPage'))
const ManageAppointmentPage = lazy(() => import('./features/booking/ManageAppointmentPage'))
const UnsubscribePage = lazy(() => import('./features/booking/UnsubscribePage'))
const SurveyPage = lazy(() => import('./features/booking/SurveyPage'))
const DataRequestPage = lazy(() => import('./features/booking/DataRequestPage'))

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
