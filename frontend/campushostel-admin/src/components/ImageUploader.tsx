import { useState } from 'react'
import { MAX_IMAGES, pickImages, type PickedImage } from '../services/imagePicker'

type ImageUploaderProps = {
  label: string
  images: PickedImage[]
  onChange: (images: PickedImage[]) => void
  disabled?: boolean
}

export function ImageUploader({ label, images, onChange, disabled }: ImageUploaderProps) {
  const [messages, setMessages] = useState<string[]>([])
  const [dragging, setDragging] = useState(false)

  function addFiles(files: File[]) {
    const { accepted, messages: problems } = pickImages(images.length, files)
    setMessages(problems)
    if (accepted.length > 0) onChange([...images, ...accepted])
  }

  function remove(index: number) {
    URL.revokeObjectURL(images[index].previewUrl)
    onChange(images.filter((_, i) => i !== index))
  }

  function move(index: number, to: number) {
    if (to < 0 || to >= images.length) return
    const next = [...images]
    const [item] = next.splice(index, 1)
    next.splice(to, 0, item)
    onChange(next)
  }

  const full = images.length >= MAX_IMAGES

  return (
    <div className="image-uploader">
      <span className="text-sm font-medium text-slate-700">{label}</span>
      <div
        className={`image-uploader-drop${dragging ? ' dragging' : ''}`}
        onDragOver={(e) => {
          e.preventDefault()
          if (!disabled && !full) setDragging(true)
        }}
        onDragLeave={() => setDragging(false)}
        onDrop={(e) => {
          e.preventDefault()
          setDragging(false)
          if (!disabled && !full) addFiles(Array.from(e.dataTransfer.files))
        }}
      >
        <input
          type="file"
          multiple
          accept="image/png,image/jpeg,image/webp"
          aria-label={label}
          disabled={disabled || full}
          onChange={(e) => {
            addFiles(Array.from(e.target.files ?? []))
            e.target.value = ''
          }}
        />
        <p>
          Drag images here or choose files. JPG, PNG or WebP, up to 12MB each, maximum {MAX_IMAGES} images
          ({images.length}/{MAX_IMAGES}). The first image is the cover.
        </p>
      </div>

      {messages.length > 0 && (
        <ul className="image-uploader-state error" role="alert">
          {messages.map((message) => <li key={message}>{message}</li>)}
        </ul>
      )}

      {images.length > 0 && (
        <div className="image-uploader-grid">
          {images.map((image, index) => (
            <div key={image.id} className={`image-uploader-item${index === 0 ? ' is-cover' : ''}`}>
              <img src={image.previewUrl} alt={`${label} ${index + 1}`} />
              <strong>{index === 0 ? 'Cover image' : `Image ${index + 1}`}</strong>
              <span className={`image-uploader-state${image.status === 'error' ? ' error' : ''}`} role={image.status === 'error' ? 'alert' : undefined}>
                {image.status === 'uploading' && 'Uploading...'}
                {image.status === 'done' && 'Uploaded'}
                {image.status === 'error' && (image.error ?? 'Upload failed')}
              </span>
              <div className="image-uploader-actions">
                <button type="button" disabled={disabled || index === 0} onClick={() => move(index, 0)}>Make cover</button>
                <button type="button" aria-label={`Move image ${index + 1} left`} disabled={disabled || index === 0} onClick={() => move(index, index - 1)}>←</button>
                <button type="button" aria-label={`Move image ${index + 1} right`} disabled={disabled || index === images.length - 1} onClick={() => move(index, index + 1)}>→</button>
                <button type="button" aria-label={`Remove image ${index + 1}`} disabled={disabled} onClick={() => remove(index)}>Remove</button>
              </div>
            </div>
          ))}
        </div>
      )}
    </div>
  )
}
