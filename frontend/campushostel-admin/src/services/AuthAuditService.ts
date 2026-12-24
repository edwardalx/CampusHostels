import { getStoredManagerToken } from './ManagerAuthService'

export type AuthAuditActorType = 'Customer' | 'Manager'
export type AuthAuditAction = 'Login' | 'Logout' | 'PasswordReset'
export type AuthAuditOutcome = 'Success' | 'Failure'

export interface AuthAuditEvent {
  id: number
  actorType: AuthAuditActorType | 'Unknown'
  actorId: string | null
  loginIdentifier: string | null
  action: AuthAuditAction
  outcome: AuthAuditOutcome
  method: 'Password' | 'Google' | 'BearerToken'
  failureCode: string | null
  ipAddress: string | null
  userAgent: string | null
  latitude: number | null
  longitude: number | null
  occurredAt: string
}

export interface AuthAuditPage {
  events: AuthAuditEvent[]
  page: number
  pageSize: number
  totalCount: number
  totalPages: number
}

export async function fetchAuthAuditEvents(
  actorType: AuthAuditActorType,
  page: number,
  action: AuthAuditAction | '',
  outcome: AuthAuditOutcome | '',
  signal: AbortSignal,
): Promise<AuthAuditPage> {
  const query = new URLSearchParams({ page: String(page), pageSize: '25' })
  if (action) query.set('action', action)
  if (outcome) query.set('outcome', outcome)

  const response = await fetch(`/api/auth-audit/${actorType === 'Customer' ? 'customers' : 'managers'}?${query}`, {
    headers: { Authorization: `Bearer ${getStoredManagerToken()}` },
    signal,
  })

  const data = await response.json().catch(() => null)
  if (!response.ok) {
    throw new Error(data?.error ?? 'Unable to load authentication audit events')
  }

  return data
}
