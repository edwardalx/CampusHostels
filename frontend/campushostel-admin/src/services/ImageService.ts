import { getStoredManagerToken } from './ManagerAuthService'

const propertyUploadUrl =
  (import.meta.env.VITE_IMAGE_UPLOAD_URL as string | undefined) ??
  (import.meta.env.DEV
    ? 'http://localhost:5080/campus-hostels/properties/upload'
    : '/image-service/campus-hostels/properties/upload')

const uploadUrlFor = (category: string) =>
  propertyUploadUrl.replace(/\/properties\/upload$/, `/${category}/upload`)

// The image server caps uploads at 1600px, so a browser-shrunk retry loses no detail.
const SHRINK_MAX_EDGE = 1600
const SHRINK_QUALITY = 0.82

async function send(category: string, file: File, name?: string) {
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
  return { response, data }
}

/**
 * Phone photos are several MB, and a reverse proxy in front of the image server (the host nginx
 * defaults to a 1 MB body limit) can answer 413 before the image server sees the file. Shrink the
 * picture in the browser so the retry gets through; returns null when the browser cannot decode it.
 */
async function shrinkImage(file: File): Promise<File | null> {
  try {
    const bitmap = await createImageBitmap(file)
    const longEdge = Math.max(bitmap.width, bitmap.height)
    const scale = longEdge > SHRINK_MAX_EDGE ? SHRINK_MAX_EDGE / longEdge : 1
    const canvas = document.createElement('canvas')
    canvas.width = Math.max(1, Math.round(bitmap.width * scale))
    canvas.height = Math.max(1, Math.round(bitmap.height * scale))
    const context = canvas.getContext('2d')
    if (!context) return null
    context.drawImage(bitmap, 0, 0, canvas.width, canvas.height)
    bitmap.close()

    const toBlob = (type: string) =>
      new Promise<Blob | null>((resolve) => canvas.toBlob(resolve, type, SHRINK_QUALITY))
    const blob = (await toBlob('image/webp')) ?? (await toBlob('image/jpeg'))
    if (!blob) return null

    const extension = blob.type === 'image/webp' ? '.webp' : '.jpg'
    const baseName = file.name.replace(/\.[^.]+$/, '') || 'image'
    const shrunk = new File([blob], `${baseName}${extension}`, { type: blob.type || 'image/jpeg' })
    return shrunk.size < file.size ? shrunk : null
  } catch {
    return null
  }
}

async function uploadImage(category: string, file: File, name?: string): Promise<string> {
  let { response, data } = await send(category, file, name)

  if (response.status === 413) {
    const smaller = await shrinkImage(file)
    if (smaller) ({ response, data } = await send(category, smaller, name))
  }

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
