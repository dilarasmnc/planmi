import { Suspense, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { NavLink, Outlet, useNavigate } from 'react-router-dom'
import { useAuth, useClinicAccess } from '../auth/AuthContext'
import { ConsentUpgradeBanner } from '../features/consent/ConsentUpgradeBanner'
import { LanguageSwitcher } from './ui'
import './layout.css'

export function AppLayout() {
  const { t } = useTranslation()
  const { user, logout, viewSession, endViewSession } = useAuth()
  const { inClinic, isClinicAdmin } = useClinicAccess()
  const [open, setOpen] = useState(false)
  const navigate = useNavigate()
  const isPlatformAdmin = user?.role === 'SuperAdmin' && !viewSession

  const exitView = () => {
    endViewSession()
    navigate('/panel/admin/clinics')
  }

  return (
    <div className="layout">
      <header className="topbar">
        <button className="btn-link menu-toggle" onClick={() => setOpen((o) => !o)} aria-expanded={open}>☰ <span className="sr-only">{t('nav.menu')}</span></button>
        <a href="/panel" className="pm-logo">PlanMi</a>
        <span className="spacer" />
        <span className="muted hide-sm">{user?.fullName}{user?.clinicName ? ` · ${user.clinicName}` : ''}</span>
        <LanguageSwitcher />
        <button className="btn btn-outline btn-sm" onClick={() => void logout().then(() => navigate('/login'))}>{t('nav.logout')}</button>
      </header>

      {viewSession && (
        <div className={`view-banner ${viewSession.editMode ? 'edit' : ''}`} role="status">
          <span>{t(viewSession.editMode ? 'viewSession.editBanner' : 'viewSession.readonlyBanner', { clinic: viewSession.clinicName })}</span>
          <button className="btn btn-sm btn-outline" onClick={exitView}>{t('viewSession.exit')}</button>
        </div>
      )}

      <div className="body">
        <nav className={`sidebar ${open ? 'open' : ''}`} onClick={() => setOpen(false)}>
          <NavLink to="/panel" end>{t('nav.dashboard')}</NavLink>
          {isPlatformAdmin && (
            <>
              <NavLink to="/panel/admin/clinics">{t('nav.clinics')}</NavLink>
              <NavLink to="/panel/admin/users">{t('nav.users')}</NavLink>
              <NavLink to="/panel/admin/audit-logs">{t('nav.auditLogs')}</NavLink>
              <NavLink to="/panel/admin/jobs">{t('nav.jobs')}</NavLink>
            </>
          )}
          {inClinic && <NavLink to="/panel/calendar">{t('nav.calendar')}</NavLink>}
          {inClinic && <NavLink to="/panel/schedule">{t('nav.schedule')}</NavLink>}
          {inClinic && (isClinicAdmin || user?.role === 'Dentist') && <NavLink to="/panel/reports">{t('nav.reports')}</NavLink>}
          {inClinic && <NavLink to="/panel/dentists">{t('nav.dentists')}</NavLink>}
          {inClinic && isClinicAdmin && <NavLink to="/panel/units">{t('nav.units')}</NavLink>}
          {inClinic && <NavLink to="/panel/treatment-types">{t('nav.treatmentTypes')}</NavLink>}
          {inClinic && isClinicAdmin && <NavLink to="/panel/page">{t('nav.page')}</NavLink>}
          {inClinic && isClinicAdmin && <NavLink to="/panel/staff">{t('nav.staff')}</NavLink>}
          {inClinic && <NavLink to="/panel/kvkk">{t('nav.consent')}</NavLink>}
          {inClinic && isClinicAdmin && <NavLink to="/panel/data-requests">{t('nav.dataRequests')}</NavLink>}
          {inClinic && isClinicAdmin && <NavLink to="/panel/settings">{t('nav.settings')}</NavLink>}
          {!viewSession && <NavLink to="/panel/account" className="nav-account">{t('nav.account')}</NavLink>}
        </nav>
        <main className="content">
          {inClinic && isClinicAdmin && <ConsentUpgradeBanner />}
          <Suspense fallback={<p className="muted">{t('common.loading')}</p>}><Outlet /></Suspense>
        </main>
      </div>
    </div>
  )
}
