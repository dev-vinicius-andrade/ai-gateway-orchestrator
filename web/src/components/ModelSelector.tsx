import { useId } from "react";

import { apiClient } from "../api/client";
import type { ModelInfo } from "../api/types";
import { useModelInfos } from "../hooks/useModelInfos";
import { Spinner } from "./Spinner";

export interface ModelSelectorProps {
  providerType: string;
  value: string;
  onChange(v: string): void;
  /**
   * Loaded model list. When provided the selector renders from it and does
   * not fetch — the caller owns the fetch (single source of truth).
   * When omitted, the selector fetches GET /api/models/{providerType} itself.
   */
  models?: ModelInfo[];
  /** Shown while the model list is loading (own fetch or caller-driven). */
  loading?: boolean;
  /** Optional id so an external Field label can associate with the control. */
  id?: string;
  /** Placeholder of the manual-entry input (no model list). */
  manualPlaceholder?: string;
  /** Marks the control invalid (aria-invalid). */
  invalid?: boolean;
  /** Id(s) of the hint or error describing the control (aria-describedby). */
  describedBy?: string;
}

const PLACEHOLDER_OPTION = "Select a model";

export function ModelSelector({
  providerType,
  value,
  onChange,
  models,
  loading = false,
  id,
  manualPlaceholder = "e.g. claude-fable-5-2",
  invalid,
  describedBy,
}: ModelSelectorProps) {
  const generatedId = useId();
  const controlId = id ?? generatedId;
  // The caller owns the fetch when it passes `models`; skip the network call.
  const { models: fetched, loading: fetchLoading } = useModelInfos(
    providerType,
    models === undefined ? (type) => apiClient.listModels(type) : () => Promise.resolve([]),
  );

  const list = models ?? fetched;
  const isLoading = models !== undefined ? loading : fetchLoading;

  if (isLoading) return <Spinner label="Loading models" />;

  if (list.length === 0) {
    return (
      <input
        id={controlId}
        type="text"
        aria-label="Model"
        aria-invalid={invalid || undefined}
        aria-describedby={describedBy}
        value={value}
        placeholder={manualPlaceholder}
        onChange={(event) => onChange(event.target.value)}
      />
    );
  }

  const known = list.some((model) => model.id === value);
  return (
    <select
      id={controlId}
      aria-label="Model"
      aria-invalid={invalid || undefined}
      aria-describedby={describedBy}
      value={value}
      onChange={(event) => onChange(event.target.value)}
    >
      <option value="">{PLACEHOLDER_OPTION}</option>
      {!known && value !== "" ? <option value={value}>{value}</option> : null}
      {list.map((model) => (
        <option key={model.id} value={model.id}>
          {model.name}
        </option>
      ))}
    </select>
  );
}
