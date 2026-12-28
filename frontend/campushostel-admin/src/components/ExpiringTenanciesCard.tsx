import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { useDashboard } from '../context/DashboardContext'
import { fetchExpiringTenancies } from '../services/ReportService'
import type { ExpiringTenanciesSummary } from '../type/report'

export function ExpiringTenanciesCard() {
  const { ownerFilter } = useDashboard()
  const [summary, setSummary] = useState<ExpiringTenanciesSummary | null>(null)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    const controller = new AbortController()
    setError(null)
    fetchExpiringTenancies({ withinDays: 90, ownerId: ownerFilter || undefined, page: 1, pageSize: 1 }, controller.signal)
      .then((data) => setSummary(data.summary))
      .catch((requestError: unknown) => {
        if (!controller.signal.aborted) {
          setError(requestError instanceof Error ? requestError.message : 'Unable to load expiring tenancies')
        }
      })

    return () => controller.abort()
  }, [ownerFilter])

  return (
    <section className="panel expiry-card">
      <div className="panel-header">
        <div>
          <p className="eyebrow">Tenancies</p>
          <h3>Expiring in the next 90 days</h3>
        </div>
        <Link className="secondary-button" to="/reports">View report</Link>
      </div>

      {error ? (
        <p className="properties-error" role="alert">{error}</p>
      ) : !summary ? (
        <p className="properties-message">Loading expiring tenancies...</p>
      ) : (
        <div className="expiry-summary">
          <span className="expiry-badge critical">Critical (7 days or fewer): {summary.critical}</span>
          <span className="expiry-badge warning">Due soon (8-30 days): {summary.warning}</span>
          <span className="expiry-badge notice">Upcoming (31-90 days): {summary.notice}</span>
        </div>
      )}
    </section>
  )
}
