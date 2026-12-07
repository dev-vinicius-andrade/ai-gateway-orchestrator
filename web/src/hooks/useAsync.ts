import { useCallback, useEffect, useRef, useState } from "react";

import { ApiError } from "../api/client";

export type AsyncState<T> =
  | { status: "loading" }
  | { status: "ready"; data: T }
  | { status: "error"; error: ApiError | Error };

/**
 * Runs an async loader on mount and whenever `refreshKey` changes;
 * stale results are ignored. Returns a `reload` to re-run manually.
 */
export function useAsync<T>(loader: () => Promise<T>, refreshKey?: unknown): {
  state: AsyncState<T>;
  reload: () => void;
} {
  const [state, setState] = useState<AsyncState<T>>({ status: "loading" });
  const [manualKey, setManualKey] = useState(0);
  const loaderRef = useRef(loader);
  loaderRef.current = loader;

  useEffect(() => {
    let cancelled = false;
    setState({ status: "loading" });
    loaderRef.current().then(
      (data) => {
        if (!cancelled) setState({ status: "ready", data });
      },
      (error: unknown) => {
        if (!cancelled) {
          setState({
            status: "error",
            error: error instanceof Error ? error : new Error(String(error)),
          });
        }
      },
    );
    return () => {
      cancelled = true;
    };
  }, [refreshKey, manualKey]);

  const reload = useCallback(() => setManualKey((k) => k + 1), []);

  return { state, reload };
}
