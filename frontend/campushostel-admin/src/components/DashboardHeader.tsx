import { useNavigate } from 'react-router-dom'
import { useAuth } from '../context/AuthContext'
import { FunctionType } from '../type/manager'
import { AdminIcon } from './AdminIcon'

export function DashboardHeader() {
  const { manager } = useAuth()
  const navigate = useNavigate()
  const canManageProperties =
    manager?.tier === 'Super' || manager?.functions.includes(FunctionType.ManageProperties)

  return (
    <header className="topbar dashboard-heading">
      <div>
        <p className="eyebrow">Operations overview</p>
        <h1>Hostel dashboard</h1>
        <p className="heading-description">A snapshot of your properties and activity.</p>
      </div>
      <div className="topbar-actions dashboard-actions">
        {canManageProperties && (
          <button className="primary-button" onClick={() => navigate('/properties/new')}>
            <AdminIcon name="plus" size={18} /> Add property
          </button>
        )}
        {manager?.tier === 'Super' && (
          <button className="secondary-button" onClick={() => navigate('/managers/new')}>
            <AdminIcon name="plus" size={18} /> Add manager
          </button>
        )}
        {manager?.tier === 'Super' && (
          <button className="secondary-button" onClick={() => navigate('/managers')}>
            <AdminIcon name="users" size={18} /> Managers
          </button>
        )}

      </div>

    </header>
  )
}
