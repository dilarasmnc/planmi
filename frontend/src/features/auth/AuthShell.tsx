import type { ReactNode } from 'react'
import { Link } from 'react-router-dom'
import { LanguageSwitcher } from '../../components/ui'
import './auth.css'

export function AuthShell({ title, children }: { title: string; children: ReactNode }) {
  return (
    <div className="auth-page">
      <div className="card auth-card">
        <Link to="/" className="pm-logo">PlanMi</Link>
        <h1>{title}</h1>
        {children}
      </div>
      <LanguageSwitcher />
    </div>
  )
}
