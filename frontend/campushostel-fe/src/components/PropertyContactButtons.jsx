/**
 * PropertyContactButtons
 *
 * Call and WhatsApp buttons for a property, driven by the numbers its manager saved in the admin app
 * (stored in international format, e.g. +233241234567). Renders nothing when neither number is set.
 *
 * Props:
 * - property: { name, contactPhone, whatsAppNumber }
 * - size: "card" (compact, equal-width buttons) | "detail" (larger, shows the number)
 */

import { Phone } from "lucide-react";

const WHATSAPP_PATH =
  "M17.472 14.382c-.297-.149-1.758-.867-2.03-.967-.273-.099-.471-.148-.67.15-.197.297-.767.966-.94 1.164-.173.199-.347.223-.644.075-.297-.15-1.255-.463-2.39-1.475-.883-.788-1.48-1.761-1.653-2.059-.173-.297-.018-.458.13-.606.134-.133.298-.347.446-.52.149-.174.198-.298.298-.497.099-.198.05-.371-.025-.52-.075-.149-.669-1.612-.916-2.207-.242-.579-.487-.5-.669-.51-.173-.008-.371-.01-.57-.01-.198 0-.52.074-.792.372-.272.297-1.04 1.016-1.04 2.479 0 1.462 1.065 2.875 1.213 3.074.149.198 2.096 3.2 5.077 4.487.709.306 1.262.489 1.694.625.712.227 1.36.195 1.871.118.571-.085 1.758-.719 2.006-1.413.248-.694.248-1.289.173-1.413-.074-.124-.272-.198-.57-.347m-5.421 7.403h-.004a9.87 9.87 0 01-5.031-1.378l-.361-.214-3.741.982.998-3.648-.235-.374a9.86 9.86 0 01-1.51-5.26c.001-5.45 4.436-9.884 9.888-9.884 2.64 0 5.122 1.03 6.988 2.898a9.825 9.825 0 012.893 6.994c-.003 5.45-4.437 9.884-9.885 9.884m8.413-18.297A11.815 11.815 0 0012.05 0C5.495 0 .16 5.335.157 11.892c0 2.096.547 4.142 1.588 5.945L.057 24l6.305-1.654a11.882 11.882 0 005.683 1.448h.005c6.554 0 11.89-5.335 11.893-11.893a11.821 11.821 0 00-3.48-8.413Z";

export function WhatsAppIcon({ size = 18, className = "" }) {
  return (
    <svg width={size} height={size} viewBox="0 0 24 24" fill="currentColor" className={className} aria-hidden="true">
      <path d={WHATSAPP_PATH} />
    </svg>
  );
}

const digitsOf = (value) => (value ?? "").replace(/\D/g, "");

/** +233241234567 -> +233 24 123 4567 (other countries are shown as stored). */
function formatPhone(value) {
  const digits = digitsOf(value);
  if (digits.startsWith("233") && digits.length === 12) {
    return `+233 ${digits.slice(3, 5)} ${digits.slice(5, 8)} ${digits.slice(8)}`;
  }
  return value ?? "";
}

export default function PropertyContactButtons({ property, size = "card" }) {
  const phoneDigits = digitsOf(property?.contactPhone);
  const whatsAppDigits = digitsOf(property?.whatsAppNumber);
  if (!phoneDigits && !whatsAppDigits) return null;

  const name = property?.name ?? "your property";
  const message = encodeURIComponent(`Hello, I'm interested in ${name} on Campus Hostels.`);
  const detail = size === "detail";

  const base =
    "inline-flex min-h-11 items-center justify-center gap-2 rounded-full font-semibold transition-all active:scale-95 focus-visible:outline-2 focus-visible:outline-offset-2";
  const sizing = detail ? "px-5 text-sm" : "flex-1 px-3 text-sm";

  return (
    <div className={`flex gap-2 ${detail ? "flex-wrap" : ""}`} aria-label={`Contact ${name}`}>
      {phoneDigits && (
        <a
          href={`tel:+${phoneDigits}`}
          className={`${base} ${sizing} bg-sky-50 text-sky-700 ring-1 ring-sky-200 hover:bg-sky-100`}
          aria-label={`Call ${name} on ${formatPhone(property.contactPhone)}`}
        >
          <Phone size={detail ? 18 : 16} aria-hidden="true" />
          <span>{detail ? formatPhone(property.contactPhone) : "Call"}</span>
        </a>
      )}
      {whatsAppDigits && (
        <a
          href={`https://wa.me/${whatsAppDigits}?text=${message}`}
          target="_blank"
          rel="noopener noreferrer"
          className={`${base} ${sizing} bg-[#25D366] text-white shadow-sm hover:bg-[#1ebe5b]`}
          aria-label={`Chat with ${name} on WhatsApp`}
        >
          <WhatsAppIcon size={detail ? 19 : 17} />
          <span>{detail ? "Chat on WhatsApp" : "WhatsApp"}</span>
        </a>
      )}
    </div>
  );
}
