import { useEffect, useSyncExternalStore } from 'react'
import { useAuth } from '../context/AuthContext'
import { useDashboard } from '../context/DashboardContext'
import { FunctionType, type FunctionType as FunctionTypeValue } from '../type/manager'
import { useLocation, useNavigate } from 'react-router-dom'
import { PushToggle } from './PushToggle'
import { disablePush } from '../services/pushService'
import { getAlertCounts, startAlertPolling, subscribeToAlerts } from '../services/alertsStore'
import { AdminIcon, type AdminIconName } from './AdminIcon'

interface NavItem {
  label: string
  icon: AdminIconName
  path?: string
  requiredFunction?: FunctionTypeValue
}

const navItems: NavItem[] = [
  { label: 'Overview', icon: 'overview', path: '/' },
  { label: 'Properties', icon: 'building', path: '/properties', requiredFunction: FunctionType.ManageProperties },
  { label: 'Tenants', icon: 'users', path: '/tenants', requiredFunction: FunctionType.ManageUsers },
  { label: 'Payments', icon: 'payment', path: '/payments' },
  { label: 'Maintenance', icon: 'tools', path: '/maintenance' },
  { label: 'Reports', icon: 'chart', path: '/reports' },
  { label: 'Customer access log', icon: 'log', path: '/audit/customers', requiredFunction: FunctionType.ViewAuthAudit },
  { label: 'Manager access log', icon: 'document', path: '/audit/managers', requiredFunction: FunctionType.ViewAuthAudit },
]

export function Sidebar() {
  const { manager, logout } = useAuth()
  const { summary } = useDashboard()
  const location = useLocation()
  const navigate = useNavigate()
  const alerts = useSyncExternalStore(subscribeToAlerts, getAlertCounts)
  const managerId = manager?.managerId

  useEffect(() => {
    if (!managerId) return
    return startAlertPolling(managerId)
  }, [managerId])

  // Reports flags new activity plus tenancies ending within 7 days; Maintenance flags requests still open.
  const badgeFor = (label: string) =>
    label === 'Reports'
      ? alerts.newActivity + alerts.expiringSoon
      : label === 'Maintenance'
        ? alerts.openMaintenance
        : 0

  const visibleNavItems = navItems.filter(
    (item) =>
      !item.requiredFunction ||
      manager?.tier === 'Super' ||
      manager?.functions.includes(item.requiredFunction),
  )

  return (
    <aside className="sidebar">
      <div className="brand-block">
        <img src="/rentin-mark.svg" alt="" className="brand-mark" />
        <div>
          <p className="eyebrow">Operations</p>
          <h2>CampusHostels</h2>
        </div>
      </div>

      <nav className="nav" aria-label="Operations navigation">
        {visibleNavItems.map((item) => (
          <button
            key={item.label}
            className={`nav-item${item.path === location.pathname ? ' active' : ''}${item.path ? '' : ' nav-item-soon'}`}
            onClick={() => item.path && navigate(item.path)}
            type="button"
            aria-current={item.path === location.pathname ? 'page' : undefined}
          >
            <span aria-hidden="true" className="nav-icon"><AdminIcon name={item.icon} /></span>
            <span className="nav-label">{item.label}</span>
            {badgeFor(item.label) > 0 && (
              <span aria-label={`${badgeFor(item.label)} new`} className="nav-badge">
                {badgeFor(item.label) > 99 ? '99+' : badgeFor(item.label)}
              </span>
            )}
          </button>
        ))}
      </nav>

      <div className="sidebar-card rating-card">
        <p className="eyebrow">Customer rating</p>
        <strong>
          {summary?.ratingPercentage != null ? `${summary.ratingPercentage}%` : '—'}
        </strong>
        <span>
          {summary?.averageRating != null
            ? `${summary.averageRating.toFixed(2)} / 5 average from ${summary.ratingCount ?? 0} ${summary.ratingCount === 1 ? 'rating' : 'ratings'}`
            : 'No ratings yet'}
        </span>
      </div>

      <div className="sidebar-card account-card">
        <p className="eyebrow">Signed in as</p>
        <strong>{manager?.firstName} {manager?.lastName}</strong>
        <PushToggle />
        <button className="nav-item" onClick={() => navigate('/change-password')}>
          Change password
        </button>
        <button className="nav-item" onClick={() => void disablePush().finally(logout)}>
          Log out
        </button>
      </div>
    </aside>
  )
}
