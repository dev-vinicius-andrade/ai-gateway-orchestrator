import { useCallback, useEffect, useRef, useState } from "react";

import { ApiError } from "../../api/client";
import type { ModelCatalog, ModelCatalogRequest } from "../../api/types";

export type FetchModelCatalog = (request: ModelCatalogRequest) => Promise<ModelCatalog>;

export type ModelCatalogState =
  | { status: "off" }
  | { status: "loading" }
  | { status: "ready"; catalog: ModelCatalog }
  | { status: "failed"; detail: string };

export interface ModelCatalogResult {
  state: ModelCatalogState;
  /** Reloads with refresh=true; a no-op without a fetcher. */
  refresh(): void;
}

function failureDetail(error: unknown): string {
  if (error instanceof ApiError) return error.problem.detail ?? error.message;
  return error instanceof Error ? error.message : String(error);
}

/**
 * The model catalog of every saved gateway, loaded once per mount and again
 * on refresh. Without a fetcher the catalog is off (nothing to show). Stale
 * answers are ignored.
 */
export function useModelCatalog(fetchCatalog: FetchModelCatalog | undefined): ModelCatalogResult {
  const enabled = fetchCatalog !== undefined;
  const [request, setRequest] = useState({ refresh: false, attempt: 0 });
  const [state, setState] = useState<ModelCatalogState>(enabled ? { status: "loading" } : { status: "off" });
  const latestFetch = useRef(fetchCatalog);
  latestFetch.current = fetchCatalog;

  useEffect(() => {
    const load = latestFetch.current;
    if (load === undefined) return;
    let stale = false;
    setState({ status: "loading" });
    load({ refresh: request.refresh }).then(
      (catalog) => {
        if (!stale) setState({ status: "ready", catalog });
      },
      (error: unknown) => {
        if (!stale) setState({ status: "failed", detail: failureDetail(error) });
      },
    );
    return () => {
      stale = true;
    };
  }, [request, enabled]);

  const refresh = useCallback(() => {
    setRequest((current) => ({ refresh: true, attempt: current.attempt + 1 }));
  }, []);

  return { state, refresh };
}
