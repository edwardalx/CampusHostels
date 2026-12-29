export const MAX_IMAGES = 10
// Mirrors the image server defaults (AllowedExtensions, MaxFileSizeBytes = 12 MB).
export const MAX_IMAGE_BYTES = 12 * 1024 * 1024
const allowedExtensions = ['.jpg', '.jpeg', '.png', '.webp']

export interface PickedImage {
  id: string
  file: File
  previewUrl: string
  status: 'pending' | 'uploading' | 'done' | 'error'
  path?: string
  error?: string
}

export function validateImageFile(file: File): string | null {
  const lower = file.name.toLowerCase()
  if (!allowedExtensions.some((ext) => lower.endsWith(ext))) {
    return `${file.name}: unsupported type (use JPG, PNG or WebP)`
  }
  if (file.size > MAX_IMAGE_BYTES) {
    return `${file.name}: larger than ${MAX_IMAGE_BYTES / (1024 * 1024)}MB`
  }
  return null
}

/** Validates new files against the type/size/count limits; returns accepted images and messages. */
export function pickImages(existingCount: number, files: File[]) {
  const accepted: PickedImage[] = []
  const messages: string[] = []
  for (const file of files) {
    if (existingCount + accepted.length >= MAX_IMAGES) {
      messages.push(`You can add up to ${MAX_IMAGES} images; extra files were skipped.`)
      break
    }
    const problem = validateImageFile(file)
    if (problem) {
      messages.push(problem)
      continue
    }
    accepted.push({
      id: `${file.name}-${file.size}-${crypto.randomUUID()}`,
      file,
      previewUrl: URL.createObjectURL(file),
      status: 'pending',
    })
  }
  return { accepted, messages }
}

/**
 * Uploads every image that is not already uploaded, in order, reporting per-file state.
 * Throws if any file failed so the form is not submitted with missing images; files already
 * uploaded keep their path so a retry only re-sends the failures.
 */
export async function uploadAll(
  images: PickedImage[],
  upload: (file: File, name: string) => Promise<string>,
  nameFor: (index: number) => string,
  onUpdate: (id: string, patch: Partial<PickedImage>) => void,
): Promise<string[]> {
  const paths: string[] = []
  let failed = 0
  for (let i = 0; i < images.length; i++) {
    const image = images[i]
    if (image.status === 'done' && image.path) {
      paths.push(image.path)
      continue
    }
    onUpdate(image.id, { status: 'uploading', error: undefined })
    try {
      const path = await upload(image.file, nameFor(i))
      onUpdate(image.id, { status: 'done', path })
      paths.push(path)
    } catch (err) {
      failed++
      onUpdate(image.id, { status: 'error', error: err instanceof Error ? err.message : 'Upload failed' })
    }
  }
  if (failed > 0) {
    throw new Error(`${failed} image${failed === 1 ? '' : 's'} failed to upload. Remove or retry them, then submit again.`)
  }
  return paths
}
