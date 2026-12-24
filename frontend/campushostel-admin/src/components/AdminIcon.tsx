import type { ReactNode } from 'react'

const icons = {
  overview: <><rect x="3" y="3" width="8" height="8" rx="2"/><rect x="13" y="3" width="8" height="8" rx="2"/><rect x="3" y="13" width="8" height="8" rx="2"/><rect x="13" y="13" width="8" height="8" rx="2"/></>,
  building: <><path d="M3 21h18M5 21V7l7-4 7 4v14M9 10h2m3 0h2m-7 4h2m3 0h2m-6 7v-4h4v4"/></>,
  users: <><circle cx="9" cy="8" r="3"/><path d="M3 20v-2a6 6 0 0 1 12 0v2M16 5a3 3 0 0 1 0 6m2 3a5 5 0 0 1 3 5v1"/></>,
  payment: <><rect x="3" y="5" width="18" height="14" rx="3"/><path d="M3 10h18m-14 5h4"/></>,
  tools: <><path d="m14 6 4 4 3-3a6 6 0 0 1-8 8l-5 5a2.1 2.1 0 0 1-3-3l5-5a6 6 0 0 1 8-8z"/></>,
  chart: <><path d="M4 20h17M7 16v-5m5 5V5m5 11V8"/></>,
  log: <><rect x="5" y="3" width="14" height="18" rx="2"/><path d="M8 8h8m-8 4h8m-8 4h5"/></>,
  plus: <path d="M12 5v14M5 12h14"/>,
  search: <><circle cx="10.5" cy="10.5" r="6.5"/><path d="m16 16 5 5"/></>,
  arrow: <path d="m15 18-6-6 6-6"/>,
  bed: <><path d="M3 19v-8m18 8v-5a3 3 0 0 0-3-3H3m0 6h18M7 11V7h10a4 4 0 0 1 4 4"/></>,
  document: <><path d="M6 3h8l5 5v13H6zM14 3v6h5M9 13h7m-7 4h5"/></>,
} satisfies Record<string, ReactNode>

export type AdminIconName = keyof typeof icons

export function AdminIcon({ name, size = 20 }: { name: AdminIconName; size?: number }) {
  return <svg width={size} height={size} viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.7" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">{icons[name]}</svg>
}
