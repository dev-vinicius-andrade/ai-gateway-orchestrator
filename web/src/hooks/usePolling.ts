import { useEffect, useRef } from "react";

export interface PollingOptions {
  /** False stops polling (and skips the first run). Default true. */
  enabled?: boolean;
  /** Runs once right away instead of waiting one interval. Default true. */
  immediate?: boolean;
}

function isHidden(): boolean {
  return typeof document !== "undefined" && document.visibilityState === "hidden";
}

/**
 * Calls `poll` every `intervalMs` while the page is visible. The next call is
 * scheduled only after the previous one settled, so requests never overlap.
 * A tick that falls while the page is hidden is held and runs as soon as the
 * page is visible again. Rejections are swallowed: `poll` reports its own
 * errors. Everything stops on unmount.
 */
export function usePolling(
  poll: () => Promise<unknown> | void,
  intervalMs: number,
  { enabled = true, immediate = true }: PollingOptions = {},
): void {
  const pollRef = useRef(poll);

  useEffect(() => {
    pollRef.current = poll;
  });

  useEffect(() => {
    if (!enabled) return;
    let stopped = false;
    let running = false;
    let heldWhileHidden = false;
    let timer: ReturnType<typeof setTimeout> | undefined;

    function schedule() {
      if (!stopped) timer = setTimeout(() => void tick(), intervalMs);
    }

    async function tick() {
      timer = undefined;
      if (stopped) return;
      if (isHidden()) {
        heldWhileHidden = true;
        return;
      }
      running = true;
      try {
        await pollRef.current();
      } catch {
        // poll owns its error reporting
      } finally {
        running = false;
      }
      schedule();
    }

    function onVisibilityChange() {
      if (isHidden() || !heldWhileHidden || running) return;
      heldWhileHidden = false;
      void tick();
    }

    document.addEventListener("visibilitychange", onVisibilityChange);
    if (immediate) void tick();
    else schedule();

    return () => {
      stopped = true;
      if (timer !== undefined) clearTimeout(timer);
      document.removeEventListener("visibilitychange", onVisibilityChange);
    };
  }, [enabled, immediate, intervalMs]);
}
