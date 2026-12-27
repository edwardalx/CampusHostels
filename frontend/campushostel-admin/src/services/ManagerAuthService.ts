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

function getGrantedBrowserLocation(): Promise<{ latitude: number; longitude: number } | null> {
  if (!('geolocation' in navigator) || !('permissions' in navigator)) {
    return Promise.resolve(null)
  }

  return navigator.permissions
    .query({ name: 'geolocation' })
    .then((permission) => {
      if (permission.state !== 'granted') return null
      return new Promise<{ latitude: number; longitude: number } | null>((resolve) => {
        navigator.geolocation.getCurrentPosition(
          (position) =>
            resolve({ latitude: position.coords.latitude, longitude: position.coords.longitude }),
          () => resolve(null),
          { enableHighAccuracy: true, timeout: 3000, maximumAge: 60000 },
        )
      })
    })
    .catch(() => null)
}

export function logoutManager(): Promise<void> {
  const token = getStoredManagerToken()
  localStorage.removeItem('managerToken')
  localStorage.removeItem('manager')

  if (!token) return Promise.resolve()

  // Only send a location when permission was already granted at login; never prompt on logout.
  return getGrantedBrowserLocation()
    .then((location) =>
      fetch(`${baseUrl}/logout`, {
        method: 'POST',
        headers: location
          ? { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' }
          : { Authorization: `Bearer ${token}` },
        body: location ? JSON.stringify(location) : undefined,
        keepalive: true,
      }),
    )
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
