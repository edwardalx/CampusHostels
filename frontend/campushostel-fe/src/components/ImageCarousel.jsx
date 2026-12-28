/**
 * ImageCarousel Component
 *
 * Dependency-free image carousel. Fills its parent (the parent owns the aspect ratio),
 * so swapping a single <img> for this component does not shift the layout.
 *
 * Props:
 * - images: string[] - raw image URLs (resolved through resolveImageUrl here)
 * - fallbackImage: string|null - legacy single imageUrl, used when images is empty
 * - alt: string - base alt text; "(photo n of N)" is appended when there are several
 * - fallback: ReactNode - shown when there is no usable image
 * - imageClassName: string - extra classes for the <img> (e.g. greyscale for unavailable units)
 * - onImageClick: () => void - optional click handler for the image area (arrows never trigger it)
 * - children: ReactNode - overlays (badges, rating chips) rendered above the images
 */

import { useCallback, useMemo, useRef, useState } from "react";
import { ChevronLeft, ChevronRight, Home } from "lucide-react";
import { resolveImageUrl } from "../utils/imageUrl";

const SWIPE_THRESHOLD = 40;

export default function ImageCarousel({
  images = [],
  fallbackImage = null,
  alt = "Photo",
  fallback = null,
  imageClassName = "",
  onImageClick,
  children,
}) {
  const sources = useMemo(() => {
    const raw = Array.isArray(images) && images.length ? images : fallbackImage ? [fallbackImage] : [];
    return [...new Set(raw.filter(Boolean).map(resolveImageUrl))];
  }, [images, fallbackImage]);

  const [index, setIndex] = useState(0);
  const [failed, setFailed] = useState({});
  const touchStartX = useRef(null);
  const swiped = useRef(false);

  // Reset when the gallery changes (e.g. navigating between properties).
  const signature = sources.join("|");
  const [seenSignature, setSeenSignature] = useState(signature);
  if (seenSignature !== signature) {
    setSeenSignature(signature);
    setIndex(0);
    setFailed({});
  }

  const count = sources.length;
  const go = useCallback(
    (step) => setIndex((current) => (count ? (current + step + count) % count : 0)),
    [count],
  );

  const handleArrow = (e, step) => {
    e.preventDefault();
    e.stopPropagation();
    go(step);
  };

  const handleKeyDown = (e) => {
    if (count < 2) return;
    if (e.key === "ArrowLeft") {
      e.preventDefault();
      e.stopPropagation();
      go(-1);
    } else if (e.key === "ArrowRight") {
      e.preventDefault();
      e.stopPropagation();
      go(1);
    }
  };

  const handleTouchStart = (e) => {
    touchStartX.current = e.touches[0].clientX;
    swiped.current = false;
  };
  const handleTouchEnd = (e) => {
    if (touchStartX.current === null || count < 2) return;
    const delta = e.changedTouches[0].clientX - touchStartX.current;
    touchStartX.current = null;
    if (Math.abs(delta) >= SWIPE_THRESHOLD) {
      swiped.current = true;
      go(delta < 0 ? 1 : -1);
    }
  };

  const handleClick = (e) => {
    if (swiped.current) {
      swiped.current = false;
      e.stopPropagation();
      return;
    }
    onImageClick?.(e);
  };

  const current = sources[index];
  const currentFailed = !current || failed[index];
  const label = count > 1 ? `${alt} (photo ${index + 1} of ${count})` : alt;

  return (
    <div
      className="relative h-full w-full"
      role="group"
      aria-roledescription="carousel"
      aria-label={`${alt} photos`}
      tabIndex={count > 1 ? 0 : undefined}
      onKeyDown={handleKeyDown}
      onTouchStart={handleTouchStart}
      onTouchEnd={handleTouchEnd}
    >
      <div
        className={`h-full w-full ${onImageClick ? "cursor-pointer" : ""}`}
        onClick={handleClick}
      >
        {currentFailed ? (
          (fallback ?? (
            <div className="grid h-full w-full place-items-center bg-hero-gradient">
              <Home size={40} className="text-white/60" aria-hidden="true" />
            </div>
          ))
        ) : (
          <img
            key={current}
            src={current}
            alt={label}
            loading={index === 0 ? "eager" : "lazy"}
            decoding="async"
            draggable={false}
            onError={() => setFailed((f) => ({ ...f, [index]: true }))}
            className={`h-full w-full object-cover ${imageClassName}`}
          />
        )}
      </div>

      {children}

      {count > 1 && (
        <>
          <button
            type="button"
            aria-label="Previous image"
            onClick={(e) => handleArrow(e, -1)}
            className="absolute top-1/2 left-2 z-10 grid h-9 w-9 -translate-y-1/2 place-items-center rounded-full bg-black/50 text-white shadow transition-colors hover:bg-black/70 focus-visible:ring-2 focus-visible:ring-white focus-visible:outline-none"
          >
            <ChevronLeft size={20} aria-hidden="true" />
          </button>
          <button
            type="button"
            aria-label="Next image"
            onClick={(e) => handleArrow(e, 1)}
            className="absolute top-1/2 right-2 z-10 grid h-9 w-9 -translate-y-1/2 place-items-center rounded-full bg-black/50 text-white shadow transition-colors hover:bg-black/70 focus-visible:ring-2 focus-visible:ring-white focus-visible:outline-none"
          >
            <ChevronRight size={20} aria-hidden="true" />
          </button>
          <span
            aria-live="polite"
            className="pointer-events-none absolute right-2 bottom-2 z-10 rounded-full bg-black/55 px-2 py-0.5 text-[11px] font-semibold text-white"
          >
            {index + 1} / {count}
          </span>
          <div className="pointer-events-none absolute bottom-2 left-1/2 z-10 flex -translate-x-1/2 gap-1.5" aria-hidden="true">
            {sources.map((src, i) => (
              <span
                key={src}
                className={`h-1.5 w-1.5 rounded-full ${i === index ? "bg-white" : "bg-white/50"}`}
              />
            ))}
          </div>
        </>
      )}
    </div>
  );
}
