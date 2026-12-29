import { useEffect, useState, type FormEvent } from 'react'
import { Navigate, useNavigate, useParams } from 'react-router-dom'
import { useAuth } from '../context/AuthContext'
import { FunctionType } from '../type/manager'
import { fetchProperty, updateProperty } from '../services/PropertyService'
import { ContactFields } from './ContactFields'

const inputClass =
  'rounded-lg border border-slate-300 px-3 py-2 text-slate-900 outline-none focus:border-slate-500'

export function EditPropertyPage() {
  const { manager } = useAuth()
  const navigate = useNavigate()
  const { id } = useParams()
  const propertyId = Number(id)

  const [name, setName] = useState('')
  const [location, setLocation] = useState('')
  const [noOfFloors, setNoOfFloors] = useState('')
  const [startingPrice, setStartingPrice] = useState('')
  const [contactPhone, setContactPhone] = useState('')
  const [whatsAppNumber, setWhatsAppNumber] = useState('')
  const [loading, setLoading] = useState(true)
  const [loaded, setLoaded] = useState(false)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    if (!Number.isInteger(propertyId) || propertyId < 1) {
      setError('Property not found')
      setLoading(false)
      return
    }
    const controller = new AbortController()
    fetchProperty(propertyId, controller.signal)
      .then((property) => {
        setName(property.name)
        setLocation(property.location)
        setNoOfFloors(property.noOfFloors != null ? String(property.noOfFloors) : '')
        setStartingPrice(property.startingPrice != null ? String(property.startingPrice) : '')
        setContactPhone(property.contactPhone ?? '')
        setWhatsAppNumber(property.whatsAppNumber ?? '')
        setLoaded(true)
      })
      .catch((err: unknown) => {
        if (!controller.signal.aborted) setError(err instanceof Error ? err.message : 'Unable to load property')
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false)
      })
    return () => controller.abort()
  }, [propertyId])

  if (!manager) return <Navigate to="/login" replace />
  if (manager.tier !== 'Super' && !manager.functions.includes(FunctionType.ManageProperties)) {
    return <Navigate to="/" replace />
  }

  async function handleSubmit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    setSaving(true)
    try {
      await updateProperty(propertyId, {
        name,
        location,
        noOfFloors: noOfFloors ? Number(noOfFloors) : null,
        startingPrice: startingPrice ? Number(startingPrice) : null,
        contactPhone: contactPhone.trim() || null,
        whatsAppNumber: whatsAppNumber.trim() || null,
      })
      navigate('/properties')
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Unable to update property')
    } finally {
      setSaving(false)
    }
  }

  return (
    <div className="flex min-h-screen items-center justify-center bg-slate-100 px-4 py-10">
      <form onSubmit={handleSubmit} className="flex w-full max-w-lg flex-col gap-5 rounded-2xl bg-white p-8 shadow-sm">
        <div>
          <p className="text-sm font-medium text-slate-500">Properties</p>
          <h1 className="text-2xl font-semibold text-slate-900">Edit property</h1>
        </div>

        {loading ? (
          <p className="text-sm text-slate-500">Loading property…</p>
        ) : (
          <>
            <label className="flex flex-col gap-1 text-sm font-medium text-slate-700">
              Name
              <input className={inputClass} value={name} onChange={(e) => setName(e.target.value)} required />
            </label>

            <label className="flex flex-col gap-1 text-sm font-medium text-slate-700">
              Location
              <input className={inputClass} value={location} onChange={(e) => setLocation(e.target.value)} required />
            </label>

            <div className="grid grid-cols-2 gap-4">
              <label className="flex flex-col gap-1 text-sm font-medium text-slate-700">
                No. of floors
                <input type="number" min={0} className={inputClass} value={noOfFloors} onChange={(e) => setNoOfFloors(e.target.value)} />
              </label>
              <label className="flex flex-col gap-1 text-sm font-medium text-slate-700">
                Starting price GH₵
                <input type="number" min={0} step={0.01} className={inputClass} value={startingPrice} onChange={(e) => setStartingPrice(e.target.value)} />
              </label>
            </div>

            <ContactFields
              contactPhone={contactPhone}
              whatsAppNumber={whatsAppNumber}
              onContactPhoneChange={setContactPhone}
              onWhatsAppNumberChange={setWhatsAppNumber}
              disabled={saving}
            />
          </>
        )}

        {error && <p className="text-sm text-red-600" role="alert">{error}</p>}

        <div className="flex flex-row justify-end gap-2">
          <button type="button" className="secondary-button" onClick={() => navigate('/properties')} disabled={saving}>
            Cancel
          </button>
          <button type="submit" className="primary-button" disabled={saving || !loaded}>
            {saving ? 'Saving…' : 'Save changes'}
          </button>
        </div>
      </form>
    </div>
  )
}
