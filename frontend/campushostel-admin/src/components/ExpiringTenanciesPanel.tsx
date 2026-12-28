import { useEffect, useState } from 'react'
import { fetchExpiringTenancies } from '../services/ReportService'
import type { ExpirySeverity, ExpiringTenanciesResponse } from '../type/report'
import { Pagination } from './Pagination'

const PAGE_SIZE = 10
const WITHIN_OPTIONS = [7, 30, 90]

// Colour is never the only signal: every severity also has a text label.
const severityLabel: Record<ExpirySeverity, string> = {
  Critical: 'Critical',
  Warning: 'Due soon',
  Notice: 'Upcoming',
}

const severityClass: Record<ExpirySeverity, string> = {
  Critical: 'critical',
  Warning: 'warning',
  Notice: 'notice',
}

function formatDaysLeft(daysLeft: number) {
  if (daysLeft <= 0) return 'Ends today'
  return daysLeft === 1 ? 'Ends in 1 day' : `Ends in ${daysLeft} days`
}

function formatDate(value: string) {
  return new Date(value).toLocaleDateString('en-GB', { day: 'numeric', month: 'short', year: 'numeric' })
}

type ExpiringTenanciesPanelProps = {
  ownerId?: string
}

export function ExpiringTenanciesPanel({ ownerId }: ExpiringTenanciesPanelProps) {
  const [withinDays, setWithinDays] = useState(90)
  const [page, setPage] = useState(1)
  const [data, setData] = useState<ExpiringTenanciesResponse | null>(null)
  const [isLoading, setIsLoading] = useState(true)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    setPage(1)
  }, [ownerId])

  useEffect(() => {
    const controller = new AbortController()
    setIsLoading(true)
    setError(null)
    fetchExpiringTenancies({ withinDays, ownerId, page, pageSize: PAGE_SIZE }, controller.signal)
      .then(setData)
      .catch((requestError: unknown) => {
        if (!controller.signal.aborted) {
          setError(requestError instanceof Error ? requestError.message : 'Unable to load expiring tenancies')
        }
      })
      .finally(() => {
        if (!controller.signal.aborted) setIsLoading(false)
      })

    return () => controller.abort()
  }, [withinDays, ownerId, page])

  const items = data?.items ?? []

  return (
    <div className="panel expiry-panel">
      <div className="panel-header">
        <div>
          <p className="eyebrow">Tenancies</p>
          <h3>Expiring tenancies</h3>
        </div>
        <label className="expiry-filter">
          Ending within{' '}
          <select
            value={withinDays}
            onChange={(e) => {
              setWithinDays(Number(e.target.value))
              setPage(1)
            }}
          >
            {WITHIN_OPTIONS.map((days) => (
              <option key={days} value={days}>{days} days</option>
            ))}
          </select>
        </label>
      </div>

      {data && !error && (
        <div className="expiry-summary" aria-label="Expiring tenancies by urgency">
          <span className="expiry-badge critical">Critical: {data.summary.critical}</span>
          <span className="expiry-badge warning">Due soon: {data.summary.warning}</span>
          <span className="expiry-badge notice">Upcoming: {data.summary.notice}</span>
        </div>
      )}

      {error ? (
        <p className="properties-error" role="alert">{error}</p>
      ) : isLoading && !data ? (
        <p className="properties-message">Loading expiring tenancies...</p>
      ) : items.length === 0 ? (
        <p className="properties-message">No tenancies ending within {withinDays} days.</p>
      ) : (
        <table aria-busy={isLoading}>
          <thead>
            <tr>
              <th>Urgency</th>
              <th>Tenant</th>
              <th>Property</th>
              <th>Room</th>
              <th>End date</th>
              <th>Reminders sent</th>
            </tr>
          </thead>
          <tbody>
            {items.map((item) => (
              <tr key={item.tenancyId} className={`expiry-row ${severityClass[item.severity]}`}>
                <td data-label="Urgency">
                  <span className={`expiry-badge ${severityClass[item.severity]}`}>
                    {severityLabel[item.severity]}
                  </span>
                  <small className="expiry-days">{formatDaysLeft(item.daysLeft)}</small>
                </td>
                <td data-label="Tenant">
                  <span className="capitalize">{item.tenantName}</span>
                  {item.tenantPhone && <small className="expiry-days">{item.tenantPhone}</small>}
                </td>
                <td data-label="Property" className="capitalize">{item.propertyName}</td>
                <td data-label="Room">{item.roomNumber ?? '—'}</td>
                <td data-label="End date">{formatDate(item.contractEndDate)}</td>
                <td data-label="Reminders sent">
                  {item.remindersSent.length === 0 ? (
                    <span className="expiry-none">None yet</span>
                  ) : (
                    <span className="expiry-chips">
                      {[...item.remindersSent].sort((a, b) => b - a).map((days) => (
                        <span key={days} className="expiry-chip">{days}d</span>
                      ))}
                    </span>
                  )}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}

      {data && !error && (
        <Pagination
          page={data.page}
          totalPages={data.totalPages}
          totalCount={data.totalCount}
          onPageChange={setPage}
        />
      )}
    </div>
  )
}
