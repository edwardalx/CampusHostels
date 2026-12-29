import { getStoredManagerToken } from './ManagerAuthService'

const propertyUploadUrl =
  (import.meta.env.VITE_IMAGE_UPLOAD_URL as string | undefined) ??
  (import.meta.env.DEV
    ? 'http://localhost:5080/campus-hostels/properties/upload'
    : '/image-service/campus-hostels/properties/upload')

const uploadUrlFor = (category: string) =>
  propertyUploadUrl.replace(/\/properties\/upload$/, `/${category}/upload`)

async function uploadImage(category: string, file: File, name?: string): Promise<string> {
  const token = getStoredManagerToken()
  const formData = new FormData()
  formData.append('file', file)
  if (name) formData.append('name', name)

  const response = await fetch(uploadUrlFor(category), {
    method: 'POST',
    headers: { Authorization: `Bearer ${token}` },
    body: formData,
  })

  // Proxy errors (e.g. nginx 413/502) come back as HTML; response.json() would then throw a
  // cryptic parse error (Safari: "The string did not match the expected pattern.").
  const data = await response.json().catch(() => null)
  if (!response.ok) {
    if (data?.error) throw new Error(data.error)
    if (response.status === 413) throw new Error('Image is too large for the server. Try a smaller photo.')
    if (response.status === 401 || response.status === 403) throw new Error('Your session has expired. Sign in again.')
    throw new Error(`Unable to upload image (server returned ${response.status}).`)
  }
  if (!data || !(data.path ?? data.url)) {
    throw new Error('Unable to upload image: unexpected response from the server.')
  }

  // Prefer the environment-independent path so saved records work on every host.
  return (data.path ?? data.url) as string
}

// `name` is turned into the stored file name, e.g. "Chiss Towers" -> chiss-towers-1.jpg
export const uploadPropertyImage = (file: File, name?: string) => uploadImage('properties', file, name)
export const uploadUnitImage = (file: File, name?: string) => uploadImage('rooms', file, name)
