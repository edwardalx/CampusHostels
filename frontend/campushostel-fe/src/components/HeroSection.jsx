/**
 * HeroSection Component
 *
 * Full-width gradient hero with a title and subtitle. Left-aligned and compact on phones,
 * centred and roomier from `sm` upwards.
 *
 * Props:
 * - title: string - Main heading text
 * - subtitle: string - Optional subheading text
 * - eyebrow: string - Optional small line above the title (e.g. a greeting)
 * - children: ReactNode - Optional content (e.g., SearchBar)
 */

export default function HeroSection({
  title = "Explore hostels & co-living",
  subtitle = "",
  eyebrow = "",
  children = null,
}) {
  return (
    <section className="relative w-full overflow-hidden rounded-b-[2rem] bg-hero-gradient px-5 pt-8 pb-10 sm:rounded-b-[3rem] sm:px-6 sm:py-16">
      {/* Decorative shapes */}
      <div className="pointer-events-none absolute -top-14 -left-12 h-48 w-48 rounded-full border border-white/10 bg-white/[0.04] sm:h-72 sm:w-72" />
      <div className="pointer-events-none absolute -right-12 -bottom-16 h-48 w-48 rounded-full bg-primary-orange/20 blur-3xl sm:h-72 sm:w-72" />

      <div className="relative z-10 mx-auto max-w-7xl text-left sm:text-center">
        {eyebrow && (
          <p className="mb-3 text-sm font-semibold text-teal-100">{eyebrow}</p>
        )}

        <h1 className="mx-auto max-w-4xl text-[2.15rem] leading-[1.08] font-extrabold tracking-[-0.045em] text-white sm:text-5xl lg:text-6xl">
          {title}
        </h1>

        {subtitle && (
          <p className="mt-4 max-w-md text-base leading-relaxed text-teal-50/90 sm:mx-auto sm:max-w-2xl sm:text-lg">
            {subtitle}
          </p>
        )}

        <a
          href="#available-properties"
          className="mt-6 inline-flex min-h-12 items-center justify-center gap-2 rounded-full bg-white px-6 text-sm font-bold text-ink shadow-lg shadow-ink/15 transition hover:-translate-y-0.5 hover:bg-teal-50 focus-visible:outline-white sm:mt-8"
        >
          Explore available homes
          <span aria-hidden="true">↓</span>
        </a>

        <p className="mt-4 text-xs font-medium tracking-wide text-white/65 sm:text-sm">
          Find a place that feels like home, close to campus.
        </p>
        {children && <div className="mt-6 sm:mt-10">{children}</div>}
      </div>
    </section>
  );
}
