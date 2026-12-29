import { getStoredManagerToken } from './ManagerAuthService'
import type {
  ManagedPropertiesPage,
  ManagedProperty,
  Property,
  PropertyCreatePayload,
  PropertyUpdatePayload,
} from '../type/property'

const baseUrl = '/api/Properties'

export async function createProperty(payload: PropertyCreatePayload): Promise<Property> {
  const token = getStoredManagerToken()
  const response = await fetch(baseUrl, {
    method: 'POST',
    headers: {
      'Content-Type': 'application/json',
      Authorization: `Bearer ${token}`,
    },
    body: JSON.stringify(payload),
  })

  const data = await response.json()
  if (!response.ok) {
    throw new Error(data?.error ?? 'Unable to create property')
  }

  return data
}

export async function fetchProperty(id: number, signal?: AbortSignal): Promise<Property> {
  const response = await fetch(`${baseUrl}/${id}`, { signal })
  const data = await response.json().catch(() => null)
  if (!response.ok) {
    throw new Error(data?.error ?? (response.status === 404 ? 'Property not found' : 'Unable to load property'))
  }
  return data as Property
}

export async function updateProperty(id: number, payload: PropertyUpdatePayload): Promise<Property> {
  const token = getStoredManagerToken()
  const response = await fetch(`${baseUrl}/${id}`, {
    method: 'PUT',
    headers: {
      'Content-Type': 'application/json',
      Authorization: `Bearer ${token}`,
    },
    body: JSON.stringify(payload),
  })

  const data = await response.json().catch(() => null)
  if (!response.ok) {
    throw new Error(data?.error ?? (response.status === 403 ? 'You cannot edit this property' : 'Unable to update property'))
  }
  return data as Property
}

export interface ManagedPropertyQuery {
  ownerId?: string
  sortOccupancy?: 'asc' | 'desc'
}

export async function fetchManagedProperties(
  signal?: AbortSignal,
  query: ManagedPropertyQuery = {},
): Promise<ManagedProperty[]> {
  const token = getStoredManagerToken()
  const params = new URLSearchParams()
  if (query.ownerId) params.set('ownerId', query.ownerId)
  if (query.sortOccupancy) params.set('sortOccupancy', query.sortOccupancy)
  const queryString = params.toString()
  const response = await fetch(`${baseUrl}/managed${queryString ? `?${queryString}` : ''}`, {
    headers: { Authorization: `Bearer ${token}` },
    signal,
  })

  const data = await response.json().catch(() => null)
  if (!response.ok) {
    throw new Error(data?.error ?? 'Unable to load properties')
  }

  return data as ManagedProperty[]
}

export interface ManagedPropertyPageQuery extends ManagedPropertyQuery {
  page: number
  pageSize: number
}

// One page of the managed list; sorting and filtering are applied before the page is cut.
export async function fetchManagedPropertiesPage(
  signal: AbortSignal | undefined,
  query: ManagedPropertyPageQuery,
): Promise<ManagedPropertiesPage> {
  const token = getStoredManagerToken()
  const params = new URLSearchParams()
  if (query.ownerId) params.set('ownerId', query.ownerId)
  if (query.sortOccupancy) params.set('sortOccupancy', query.sortOccupancy)
  params.set('page', String(query.page))
  params.set('pageSize', String(query.pageSize))
  const response = await fetch(`${baseUrl}/managed?${params.toString()}`, {
    headers: { Authorization: `Bearer ${token}` },
    signal,
  })

  const data = await response.json().catch(() => null)
  if (!response.ok) {
    throw new Error(data?.error ?? 'Unable to load properties')
  }

  return data as ManagedPropertiesPage
}
