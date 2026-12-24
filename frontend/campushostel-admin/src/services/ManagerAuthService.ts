const baseUrl = '/api/Managers'
import type {
  ManagerAuthResponse,
  ManagerLoginCredentials,
  ManagerOwnerOption,
  ManagerPasswordChangePayload,
  ManagerProfile,
} from '../type/manager'

export async function fetchManagerOwnerOptions(): Promise<ManagerOwnerOption[]> {
  const response = await fetch(`${baseUrl}/owner-options`, {
    headers: { Authorization: `Bearer ${getStoredManagerToken()}` },
  })

  const data = await response.json()
  if (!response.ok) {
    throw new Error(data?.error ?? 'Unable to load property owners')
  }

  return data
}

export async function loginManager(credentials: ManagerLoginCredentials): Promise<ManagerAuthResponse> {
  const response = await fetch(`${baseUrl}/login`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(credentials),
  })

  const data = await response.json()
  if (!response.ok) {
    throw new Error(data?.error ?? 'Login failed')
  }

  localStorage.setItem('managerToken', data.token)
  localStorage.setItem('manager', JSON.stringify(data))
  return data
}

export async function fetchCurrentManager(): Promise<ManagerProfile> {
  const token = localStorage.getItem('managerToken')
  const response = await fetch(`${baseUrl}/me`, {
    headers: { Authorization: `Bearer ${token}` },
  })

  const data = await response.json()
  if (!response.ok) {
    throw new Error(data?.error ?? 'Session invalid')
  }

  return data
}

export async function changeManagerPassword(payload: ManagerPasswordChangePayload): Promise<void> {
  const token = getStoredManagerToken()
  const response = await fetch(`${baseUrl}/change-password`, {
    method: 'POST',
    headers: {
      'Content-Type': 'application/json',
      Authorization: `Bearer ${token}`,
    },
    body: JSON.stringify(payload),
  })

  const data = await response.json().catch(() => null)
  if (!response.ok) {
    throw new Error(data?.error ?? 'Unable to change password')
  }

  // The API issues a fresh token once the temporary password has been replaced; the old one stays
  // restricted to this screen.
  if (data?.token) {
    localStorage.setItem('managerToken', data.token)
  }
}

export function logoutManager(): Promise<void> {
  const token = getStoredManagerToken()
  localStorage.removeItem('managerToken')
  localStorage.removeItem('manager')

  if (!token) return Promise.resolve()

  return fetch(`${baseUrl}/logout`, {
    method: 'POST',
    headers: { Authorization: `Bearer ${token}` },
    keepalive: true,
  })
    .then((response) => {
      if (!response.ok) {
        console.error(`Manager logout audit request failed with status ${response.status}`)
      }
    })
    .catch((error: unknown) => {
      console.error('Unable to send manager logout audit request', error)
    })
}

export function getStoredManagerToken(): string | null {
  return localStorage.getItem('managerToken')
}
