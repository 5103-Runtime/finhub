import { useEffect, useState } from "react";

export function useToastTopOffset(enabled = true) {
  const [toastTop, setToastTop] = useState(window.scrollY <= 20 ? 78 : 16);

  useEffect(() => {
    if (!enabled) {
      return;
    }

    let animationFrame = 0;

    const updateScrollPosition = () => {
      if (animationFrame) {
        return;
      }

      animationFrame = window.requestAnimationFrame(() => {
        const progress = Math.min(1, Math.max(0, window.scrollY / 62));
        setToastTop(78 - progress * 62);
        animationFrame = 0;
      });
    };

    updateScrollPosition();
    window.addEventListener("scroll", updateScrollPosition, { passive: true });

    return () => {
      window.removeEventListener("scroll", updateScrollPosition);
      if (animationFrame) {
        window.cancelAnimationFrame(animationFrame);
      }
    };
  }, [enabled]);

  return toastTop;
}
