import { PhoneIcon, WhatsAppIcon } from './ContactIcons'

type ContactFieldsProps = {
  contactPhone: string
  whatsAppNumber: string
  onContactPhoneChange: (value: string) => void
  onWhatsAppNumberChange: (value: string) => void
  disabled?: boolean
}

/** Mobile and WhatsApp inputs shown on the property tile of the public website. */
export function ContactFields({
  contactPhone,
  whatsAppNumber,
  onContactPhoneChange,
  onWhatsAppNumberChange,
  disabled,
}: ContactFieldsProps) {
  const sameAsMobile = contactPhone.trim() !== '' && contactPhone.trim() === whatsAppNumber.trim()

  return (
    <fieldset className="contact-fields" disabled={disabled}>
      <legend>Contact on the property tile</legend>
      <p className="contact-fields-hint">
        Shown to students on the website. Use a Ghana number (024 123 4567) or international format (+233…).
      </p>

      <label className="contact-field contact-field-phone">
        <span className="contact-field-label">Mobile</span>
        <span className="contact-field-control">
          <span className="contact-field-icon" aria-hidden="true"><PhoneIcon /></span>
          <input
            type="tel"
            inputMode="tel"
            autoComplete="off"
            placeholder="024 123 4567"
            value={contactPhone}
            onChange={(e) => onContactPhoneChange(e.target.value)}
          />
        </span>
      </label>

      <label className="contact-field contact-field-whatsapp">
        <span className="contact-field-label">WhatsApp</span>
        <span className="contact-field-control">
          <span className="contact-field-icon" aria-hidden="true"><WhatsAppIcon /></span>
          <input
            type="tel"
            inputMode="tel"
            autoComplete="off"
            placeholder="024 123 4567"
            value={whatsAppNumber}
            onChange={(e) => onWhatsAppNumberChange(e.target.value)}
          />
        </span>
      </label>

      <label className="contact-same">
        <input
          type="checkbox"
          checked={sameAsMobile}
          disabled={contactPhone.trim() === ''}
          onChange={(e) => onWhatsAppNumberChange(e.target.checked ? contactPhone : '')}
        />
        WhatsApp number is the same as the mobile number
      </label>
    </fieldset>
  )
}
