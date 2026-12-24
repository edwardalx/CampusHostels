import { ChevronLeft, ChevronRight } from "lucide-react";

export default function Pagination({ page, pageSize, totalCount, onPageChange, label = "items" }) {
  const totalPages = Math.ceil(totalCount / pageSize);
  if (totalPages < 2) return null;

  const firstItem = (page - 1) * pageSize + 1;
  const lastItem = Math.min(page * pageSize, totalCount);

  return (
    <nav
      aria-label={`${label} pages`}
      className="mt-7 flex flex-col gap-3 rounded-2xl border border-slate-200 bg-white p-3 shadow-sm sm:mt-9 sm:flex-row sm:items-center sm:justify-between sm:px-5"
    >
      <p className="text-center text-sm text-secondary-gray sm:text-left" aria-live="polite">
        Showing <span className="font-semibold text-ink">{firstItem}–{lastItem}</span> of{" "}
        <span className="font-semibold text-ink">{totalCount}</span> {label}
      </p>
      <div className="flex items-center justify-between gap-3 sm:justify-end">
        <button
          type="button"
          onClick={() => onPageChange(page - 1)}
          disabled={page <= 1}
          className="inline-flex min-h-11 flex-1 items-center justify-center gap-1 rounded-full border border-slate-200 px-4 text-sm font-semibold text-ink transition hover:bg-slate-50 disabled:cursor-not-allowed disabled:opacity-40 sm:flex-none"
          aria-label="Previous page"
        >
          <ChevronLeft size={17} aria-hidden="true" /> Previous
        </button>
        <span className="min-w-20 text-center text-sm font-semibold text-ink" aria-current="page">
          Page {page} of {totalPages}
        </span>
        <button
          type="button"
          onClick={() => onPageChange(page + 1)}
          disabled={page >= totalPages}
          className="inline-flex min-h-11 flex-1 items-center justify-center gap-1 rounded-full border border-slate-200 px-4 text-sm font-semibold text-ink transition hover:bg-slate-50 disabled:cursor-not-allowed disabled:opacity-40 sm:flex-none"
          aria-label="Next page"
        >
          Next <ChevronRight size={17} aria-hidden="true" />
        </button>
      </div>
    </nav>
  );
}
