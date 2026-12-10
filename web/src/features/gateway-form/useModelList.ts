import { useEffect, useRef, useState } from "react";

import { ApiError } from "../../api/client";
import type { CredentialField, Credentials, ModelInfo } from "../../api/types";
import { BUILT_IN_MODELS_PROVIDER_TYPE, missingRequiredKeys } from "./credentialSchema";

/** Wait after the last credential change before asking for the model list. */
export const MODEL_PREVIEW_DEBOUNCE_MS = 600;

export type ModelListState =
  | { status: "loading" }
  | { status: "ready"; models: ModelInfo[] }
  | { status: "failed"; detail: string }
  | { status: "needs-credentials"; missing: string[] };

export type PreviewModels = (
  providerType: string,
  credentials: Credentials,
  signal: AbortSignal,
) => Promise<ModelInfo[]>;

export interface ModelListOptions {
  providerType: string;
  fields: readonly CredentialField[];
  /** Credential values typed for the schema keys (non-blank only). */
  typed: Credentials;
  /** Edit form: keys already stored count as filled. */
  storedKeys?: readonly string[];
  /** Edit form: the list from the stored credentials, used while nothing is typed. */
  loadStored?: () => Promise<ModelInfo[]>;
  /** Lists models with the typed credentials (the edit form binds its gateway id). */
  preview: PreviewModels;
}

type Plan =
  | { kind: "missing"; missing: string[] }
  | { kind: "stored" }
  | { kind: "preview"; credentials: Credentials; immediate: boolean };

/** What to load for the current form state. */
function planFor({ providerType, fields, typed, storedKeys, loadStored }: ModelListOptions): Plan {
  if (providerType === BUILT_IN_MODELS_PROVIDER_TYPE && loadStored === undefined) {
    return { kind: "preview", credentials: {}, immediate: true };
  }
  if (loadStored !== undefined && Object.keys(typed).length === 0) return { kind: "stored" };
  const missing = missingRequiredKeys(fields, typed, storedKeys);
  if (missing.length > 0) return { kind: "missing", missing };
  return { kind: "preview", credentials: typed, immediate: false };
}

function failureDetail(error: unknown): string {
  if (error instanceof ApiError) return error.problem.detail ?? error.message;
  return error instanceof Error ? error.message : String(error);
}

type Settled =
  | { status: "idle" }
  | { status: "loading" }
  | { status: "ready"; models: ModelInfo[] }
  | { status: "failed"; detail: string };

/**
 * The model list for the gateway form. Waits until every required credential
 * is filled, debounces typed changes, ignores stale answers, and keeps the
 * previous list on screen while a debounce is pending.
 */
export function useModelList(options: ModelListOptions): ModelListState {
  const plan = planFor(options);
  const planKey = JSON.stringify([options.providerType, plan]);
  const [settled, setSettled] = useState<{ providerType: string; state: Settled }>({
    providerType: options.providerType,
    state: { status: "idle" },
  });
  const latest = useRef({ options, plan });
  latest.current = { options, plan };

  useEffect(() => {
    const { options: current, plan: currentPlan } = latest.current;
    const { providerType } = current;
    if (currentPlan.kind === "missing") {
      setSettled({ providerType, state: { status: "idle" } });
      return;
    }
    const controller = new AbortController();
    const settle = (state: Settled) => {
      if (!controller.signal.aborted) setSettled({ providerType, state });
    };
    const run = () => {
      settle({ status: "loading" });
      const request =
        currentPlan.kind === "stored" && current.loadStored !== undefined
          ? current.loadStored()
          : current.preview(providerType, currentPlan.kind === "preview" ? currentPlan.credentials : {}, controller.signal);
      request.then(
        (models) => settle({ status: "ready", models }),
        (error: unknown) => settle({ status: "failed", detail: failureDetail(error) }),
      );
    };
    const immediate = currentPlan.kind === "stored" || currentPlan.immediate;
    const timer = immediate ? undefined : setTimeout(run, MODEL_PREVIEW_DEBOUNCE_MS);
    if (immediate) run();
    return () => {
      controller.abort();
      clearTimeout(timer);
    };
  }, [planKey]);

  if (plan.kind === "missing") return { status: "needs-credentials", missing: plan.missing };
  const { state } = settled;
  if (settled.providerType !== options.providerType || state.status === "idle") {
    return { status: "loading" };
  }
  return state;
}
