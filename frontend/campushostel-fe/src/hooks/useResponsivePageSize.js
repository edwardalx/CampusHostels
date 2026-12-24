import { useEffect, useState } from "react";

export default function useResponsivePageSize({ mobile = 4, desktop = 8 } = {}) {
  const [pageSize, setPageSize] = useState(() =>
    window.matchMedia("(max-width: 639px)").matches ? mobile : desktop,
  );

  useEffect(() => {
    const media = window.matchMedia("(max-width: 639px)");
    const updatePageSize = (event) => setPageSize(event.matches ? mobile : desktop);
    media.addEventListener("change", updatePageSize);
    return () => media.removeEventListener("change", updatePageSize);
  }, [desktop, mobile]);

  return pageSize;
}
