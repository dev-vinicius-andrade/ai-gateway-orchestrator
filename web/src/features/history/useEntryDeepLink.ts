import { useCallback, useEffect, useRef, useState } from "react";
import { useSearchParams } from "react-router-dom";

export const ENTRY_PARAM = "entry";

/**
 * The history entry id named by `?entry=<id>`, until a row has revealed it.
 * Once applied it stays applied, so a Refresh does not move focus again.
 */
export function useEntryDeepLink() {
  const [searchParams] = useSearchParams();
  const target = searchParams.get(ENTRY_PARAM);
  const [applied, setApplied] = useState<string | null>(null);

  const pendingId = target !== null && target !== applied ? target : null;
  const markApplied = useCallback(() => setApplied(target), [target]);

  return { pendingId, markApplied };
}

/**
 * Scrolls the element into view and focuses it once `active` turns true,
 * then reports back so the deep link is consumed.
 */
export function useRevealOnDeepLink<T extends HTMLElement>(active: boolean, onRevealed: () => void) {
  const ref = useRef<T>(null);

  useEffect(() => {
    const element = ref.current;
    if (!active || element === null) return;
    element.scrollIntoView({ block: "center" });
    element.focus({ preventScroll: true });
    onRevealed();
  }, [active, onRevealed]);

  return ref;
}
