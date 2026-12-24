import type { SummaryCard } from '../type/dashboard'
import { AdminIcon, type AdminIconName } from './AdminIcon'

const cardIcons: Record<string, AdminIconName> = {
  'Occupancy': 'bed',
  'Property revenue': 'payment',
  'Active tenancy agreements': 'document',
  'Active tenancies not fully paid': 'chart',
}

type StatsGridProps = {
  cards: SummaryCard[]
}

export function StatsGrid({ cards }: StatsGridProps) {
  return (
    <section className="stats-grid">
      {cards.map((card) => (
        <article key={card.label} className="stat-card">
          <div className="stat-header">
            <span className="stat-icon"><AdminIcon name={cardIcons[card.label] ?? 'chart'} /></span>
            <span className="stat-pill">{card.change}</span>
          </div>
          <p className="stat-label">{card.label}</p>
          <h3>{card.value}</h3>
          <small>{card.detail}</small>
        </article>
      ))}
    </section>
  )
}
