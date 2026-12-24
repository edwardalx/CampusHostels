import { useEffect, useState } from 'react'
import { Sidebar } from './Sidebar'
import {
  fetchAuthAuditEvents,
  type AuthAuditAction,
  type AuthAuditActorType,
  type AuthAuditOutcome,
  type AuthAuditPage as AuthAuditPageResult,
} from '../services/AuthAuditService'

const PAGE_SIZE = 25

export function AuthAuditPage({ actorType }: { actorType: AuthAuditActorType }) {
  const [page, setPage] = useState(1)
  const [action, setAction] = useState<AuthAuditAction | ''>('')
  const [outcome, setOutcome] = useState<AuthAuditOutcome | ''>('')
  const [result, setResult] = useState<AuthAuditPageResult | null>(null)
  const [isLoading, setIsLoading] = useState(true)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    const controller = new AbortController()

    fetchAuthAuditEvents(actorType, page, action, outcome, controller.signal)
      .then(setResult)
      .catch((requestError: unknown) => {
        if (!controller.signal.aborted) {
          setError(requestError instanceof Error ? requestError.message : 'Unable to load audit events')
        }
      })
      .finally(() => {
        if (!controller.signal.aborted) setIsLoading(false)
      })

    return () => controller.abort()
  }, [actorType, page, action, outcome])

  const title = actorType === 'Customer' ? 'Customer access log' : 'Manager access log'

  function changePage(nextPage: number) {
    setIsLoading(true)
    setError(null)
    setPage(nextPage)
  }

  function changeAction(nextAction: AuthAuditAction | '') {
    setIsLoading(true)
    setError(null)
    setAction(nextAction)
    setPage(1)
  }

  function changeOutcome(nextOutcome: AuthAuditOutcome | '') {
    setIsLoading(true)
    setError(null)
    setOutcome(nextOutcome)
    setPage(1)
  }

  return (
    <div className="dashboard-shell">
      <Sidebar />
      <main className="content">
        <header className="topbar">
          <div>
            <p className="eyebrow">Security</p>
            <h1>{title}</h1>
            <p className="text-sm text-slate-500">Authentication events are retained for 90 days.</p>
          </div>
        </header>

        <section className="toolbar flex flex-wrap gap-4">
          <label className="flex items-center gap-2 text-sm">
            Event
            <select
              className="rounded border border-slate-300 px-2 py-1"
              value={action}
              onChange={(event) => changeAction(event.target.value as AuthAuditAction | '')}
            >
              <option value="">All events</option>
              <option value="Login">Login</option>
              <option value="Logout">Logout</option>
              <option value="PasswordReset">Password reset</option>
            </select>
          </label>
          <label className="flex items-center gap-2 text-sm">
            Result
            <select
              className="rounded border border-slate-300 px-2 py-1"
              value={outcome}
              onChange={(event) => changeOutcome(event.target.value as AuthAuditOutcome | '')}
            >
              <option value="">All results</option>
              <option value="Success">Successful</option>
              <option value="Failure">Failed</option>
            </select>
          </label>
          {result && <span className="self-center text-sm text-slate-500">{result.totalCount} events</span>}
        </section>

        {error && <p className="rounded-lg bg-red-50 p-4 text-sm text-red-700">{error}</p>}

        <section className="overflow-x-auto rounded-2xl bg-white shadow-sm">
          {isLoading ? (
            <p className="p-6 text-sm text-slate-500">Loading access events…</p>
          ) : !error && result?.events.length === 0 ? (
            <p className="p-6 text-sm text-slate-500">No matching access events.</p>
          ) : !error && result ? (
            <table className="w-full min-w-[900px] text-left text-sm">
              <thead className="border-b border-slate-200 text-slate-500">
                <tr>
                  <th className="px-4 py-3 font-medium">Time</th>
                  <th className="px-4 py-3 font-medium">Login identifier</th>
                  <th className="px-4 py-3 font-medium">Event</th>
                  <th className="px-4 py-3 font-medium">Result</th>
                  <th className="px-4 py-3 font-medium">Method</th>
                  <th className="px-4 py-3 font-medium">IP address</th>
                  <th className="px-4 py-3 font-medium">Location</th>
                  <th className="px-4 py-3 font-medium">Device / details</th>
                </tr>
              </thead>
              <tbody>
                {result.events.map((event) => (
                  <tr key={event.id} className="border-b border-slate-100 text-slate-800">
                    <td className="whitespace-nowrap px-4 py-3">{new Date(event.occurredAt).toLocaleString()}</td>
                    <td className="px-4 py-3">{event.loginIdentifier ?? event.actorId ?? '—'}</td>
                    <td className="px-4 py-3">{event.action}</td>
                    <td className={`px-4 py-3 font-medium ${event.outcome === 'Success' ? 'text-green-700' : 'text-red-700'}`}>
                      {event.outcome}
                    </td>
                    <td className="px-4 py-3">{event.method}</td>
                    <td className="px-4 py-3">{event.ipAddress ?? '—'}</td>
                    <td className="whitespace-nowrap px-4 py-3">
                      {event.latitude != null && event.longitude != null ? (
                        <a
                          className="text-teal-700 underline"
                          target="_blank"
                          rel="noreferrer"
                          href={`https://www.openstreetmap.org/?mlat=${event.latitude}&mlon=${event.longitude}#map=16/${event.latitude}/${event.longitude}`}
                        >
                          {event.latitude.toFixed(5)}, {event.longitude.toFixed(5)}
                        </a>
                      ) : (
                        '—'
                      )}
                    </td>
                    <td className="max-w-72 truncate px-4 py-3" title={event.failureCode ?? event.userAgent ?? undefined}>
                      {event.failureCode ?? event.userAgent ?? '—'}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          ) : null}
        </section>

        {result && result.totalPages > 1 && (
          <div className="flex items-center justify-between text-sm text-slate-600">
            <span>Page {result.page} of {result.totalPages} · {PAGE_SIZE} events per page</span>
            <div className="flex gap-2">
              <button
                className="secondary-button"
                disabled={page <= 1 || isLoading}
                onClick={() => changePage(page - 1)}
              >
                Previous
              </button>
              <button
                className="secondary-button"
                disabled={page >= result.totalPages || isLoading}
                onClick={() => changePage(page + 1)}
              >
                Next
              </button>
            </div>
          </div>
        )}
      </main>
    </div>
  )
}
