import { useEffect, useState } from 'react'
import { Navigate, useNavigate } from 'react-router-dom'
import { useAuth } from '../context/AuthContext'
import { FunctionType, type FunctionType as FunctionTypeValue } from '../type/manager'
import { fetchAllManagers, forceManagerPasswordReset, setManagerFunctions, updateManager } from '../services/ManagerService'
import type { ManagerProfile, ManagerUpdatePayload } from '../type/manager'
import { AdminIcon } from './AdminIcon'

type EditableFields = Omit<ManagerUpdatePayload, 'tier'> & { tier: 'Standard' | 'Super' }

const functionOptions: { label: string; value: FunctionTypeValue }[] = [
  { label: 'Manage managers', value: FunctionType.ManageManagers },
  { label: 'Manage users', value: FunctionType.ManageUsers },
  { label: 'View reports', value: FunctionType.ViewReports },
  { label: 'Manage properties', value: FunctionType.ManageProperties },
  { label: 'View authentication audit', value: FunctionType.ViewAuthAudit },
]

export function ManagersListPage() {
  const { manager } = useAuth()
  const navigate = useNavigate()
  const [managers, setManagers] = useState<ManagerProfile[]>([])
  const [isLoading, setIsLoading] = useState(true)
  const [loadError, setLoadError] = useState<string | null>(null)
  const [search, setSearch] = useState('')
  const [tier, setTier] = useState('All')
  const [editingId, setEditingId] = useState<string | null>(null)
  const [editValues, setEditValues] = useState<EditableFields | null>(null)
  const [editFunctions, setEditFunctions] = useState<FunctionTypeValue[]>([])
  const [saveError, setSaveError] = useState<string | null>(null)
  const [isSaving, setIsSaving] = useState(false)
  const [resettingId, setResettingId] = useState<string | null>(null)
  const [resetMessage, setResetMessage] = useState<string | null>(null)
  const [resetError, setResetError] = useState<string | null>(null)

  useEffect(() => {
    if (!manager || manager.tier !== 'Super') return
    fetchAllManagers()
      .then(setManagers)
      .catch((err) => setLoadError(err instanceof Error ? err.message : 'Unable to load managers'))
      .finally(() => setIsLoading(false))
  }, [manager])

  if (!manager) return <Navigate to="/login" replace />
  if (manager.tier !== 'Super') return <Navigate to="/" replace />

  const visible = managers.filter((item) => {
    const matchesSearch = [item.firstName, item.lastName, item.username, item.email]
      .some((value) => value.toLowerCase().includes(search.trim().toLowerCase()))
    return matchesSearch && (tier === 'All' || item.tier === tier)
  })

  function startEdit(item: ManagerProfile) {
    setEditingId(item.managerId)
    setSaveError(null)
    setEditValues({
      firstName: item.firstName, lastName: item.lastName, email: item.email,
      phoneNumber: item.phoneNumber, tier: item.tier, isActive: item.isActive,
    })
    setEditFunctions(item.functions)
  }

  function cancelEdit() {
    setEditingId(null)
    setEditValues(null)
    setEditFunctions([])
    setSaveError(null)
  }

  async function saveEdit(id: string) {
    if (!editValues) return
    setIsSaving(true)
    setSaveError(null)
    try {
      await updateManager(id, editValues)
      const updated = await setManagerFunctions(id, editFunctions)
      setManagers((current) => current.map((item) => item.managerId === id ? updated : item))
      cancelEdit()
    } catch (err) {
      setSaveError(err instanceof Error ? err.message : 'Unable to update manager')
    } finally {
      setIsSaving(false)
    }
  }

  async function triggerPasswordReset(item: ManagerProfile) {
    if (!window.confirm(`Generate a temporary password and sign out ${item.username}?`)) return
    setResettingId(item.managerId)
    setResetError(null)
    setResetMessage(null)
    try {
      const { profile, temporaryPassword } = await forceManagerPasswordReset(item.managerId)
      setManagers((current) => current.map((entry) => entry.managerId === profile.managerId ? profile : entry))
      setResetMessage(`Temporary password for ${profile.username}: ${temporaryPassword} — share it securely; they must change it on next login.`)
    } catch (err) {
      setResetError(err instanceof Error ? err.message : 'Unable to reset manager password')
    } finally {
      setResettingId(null)
    }
  }

  return (
    <main className="manager-page">
      <div className="manager-page-heading">
        <div>
          <button type="button" className="back-link" onClick={() => navigate('/')}><AdminIcon name="arrow" size={16}/> Dashboard</button>
          <p className="eyebrow">People & access</p>
          <h1>Managers</h1>
          <p className="heading-description">View and manage your operations team.</p>
        </div>
        <button type="button" className="primary-button" onClick={() => navigate('/managers/new')}>
          <AdminIcon name="plus" size={18}/> Add manager
        </button>
      </div>

      {(resetMessage || resetError) && (
        <div role="status" className={resetError ? 'manager-notice error' : 'manager-notice'}>{resetError ?? resetMessage}</div>
      )}

      <div className="manager-toolbar">
        <label className="manager-search">
          <AdminIcon name="search" size={18}/>
          <input value={search} onChange={(event) => setSearch(event.target.value)} placeholder="Search name, username or email" aria-label="Search managers"/>
        </label>
        <label className="manager-filter">
          <span>Tier</span>
          <select value={tier} onChange={(event) => setTier(event.target.value)}>
            <option value="All">All tiers</option><option value="Standard">Standard</option><option value="Super">Super</option>
          </select>
        </label>
      </div>
      <p className="manager-count" aria-live="polite">{visible.length} of {managers.length} managers</p>
      {isLoading && <p className="properties-message">Loading managers…</p>}
      {loadError && <p role="alert" className="manager-notice error">{loadError}</p>}
      {!isLoading && !loadError && visible.length === 0 && <p className="properties-message">No managers match your search.</p>}

      <div className="manager-card-grid">
        {visible.map((item) => (
          <article className="manager-card" key={item.managerId}>
            <div className="manager-card-head">
              <div className="manager-avatar" aria-hidden="true">{(item.firstName.charAt(0) + item.lastName.charAt(0)).toUpperCase()}</div>
              <div className="manager-identity"><h2>{item.firstName} {item.lastName}</h2><p>@{item.username}</p></div>
              <span className={item.isActive ? 'manager-status active' : 'manager-status'}>{item.isActive ? 'Active' : 'Inactive'}</span>
            </div>
            {editingId === item.managerId && editValues ? (
              <form className="manager-edit" onSubmit={(event) => { event.preventDefault(); void saveEdit(item.managerId) }}>
                <div className="manager-fields">
                  {(['firstName', 'lastName', 'email', 'phoneNumber'] as const).map((field) => (
                    <label key={field}>{({ firstName: 'First name', lastName: 'Last name', email: 'Email', phoneNumber: 'Phone' })[field]}
                      <input type={field === 'email' ? 'email' : 'text'} value={editValues[field]}
                        onChange={(event) => setEditValues({ ...editValues, [field]: event.target.value })}/>
                    </label>
                  ))}
                  <label>Tier<select value={editValues.tier} onChange={(event) => setEditValues({ ...editValues, tier: event.target.value as 'Standard' | 'Super' })}>
                    <option>Standard</option><option>Super</option>
                  </select></label>
                  <label>Status<select value={editValues.isActive ? 'active' : 'inactive'} onChange={(event) => setEditValues({ ...editValues, isActive: event.target.value === 'active' })}>
                    <option value="active">Active</option><option value="inactive">Inactive</option>
                  </select></label>
                </div>
                <fieldset className="manager-functions"><legend>Functions</legend>
                  {functionOptions.map((option) => <label key={option.value}>
                    <input type="checkbox" checked={editFunctions.includes(option.value)} onChange={() => setEditFunctions((current) =>
                      current.includes(option.value) ? current.filter((value) => value !== option.value) : [...current, option.value])}/>
                    {option.label}
                  </label>)}
                </fieldset>
                {saveError && <p role="alert" className="manager-notice error">{saveError}</p>}
                <div className="manager-card-actions">
                  <button type="submit" className="primary-button" disabled={isSaving}>{isSaving ? 'Saving…' : 'Save changes'}</button>
                  <button type="button" className="secondary-button" disabled={isSaving} onClick={cancelEdit}>Cancel</button>
                </div>
              </form>
            ) : (
              <>
                <dl className="manager-details">
                  <div><dt>Email</dt><dd>{item.email}</dd></div>
                  <div><dt>Phone</dt><dd>{item.phoneNumber || '—'}</dd></div>
                  <div><dt>Tier</dt><dd>{item.tier}</dd></div>
                </dl>
                <div className="manager-functions"><p>Functions</p><div className="function-chips">
                  {item.functions.length ? item.functions.map((value) =>
                    <span key={value}>{functionOptions.find((option) => option.value === value)?.label ?? 'Unknown'}</span>
                  ) : <span>None assigned</span>}
                </div></div>
                <div className="manager-card-actions">
                  <button type="button" className="primary-button" onClick={() => startEdit(item)}>Edit manager</button>
                  {item.managerId !== manager.managerId && <button type="button" className="secondary-button" disabled={resettingId === item.managerId}
                    onClick={() => void triggerPasswordReset(item)}>{resettingId === item.managerId ? 'Resetting…' : 'Reset password'}</button>}
                </div>
              </>
            )}
          </article>
        ))}
      </div>
    </main>
  )
}
