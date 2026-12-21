import { useState, type KeyboardEvent } from "react";

import { Field, fieldDescriptionId } from "../../components/Field";
import { gatewayFormContent as content } from "./content";
import { ModelCombobox } from "./ModelCombobox";
import type { ModelOptionGroup } from "./modelOptions";
import { fallbackCandidateError } from "./validation";

export interface FallbackModelsFieldProps {
  /** Ordered fallback model IDs. */
  value: readonly string[];
  onChange(value: string[]): void;
  /** The primary model, which no fallback may repeat. */
  primaryModelId: string;
  /** The same suggestions the primary model control offers. */
  groups: readonly ModelOptionGroup[];
  loading?: boolean;
  /** List-level error (client validation or server). */
  error?: string;
}

const ADD_INPUT_ID = "fallback-model-add";

function moved(list: readonly string[], from: number, to: number): string[] {
  const next = [...list];
  const [item] = next.splice(from, 1);
  next.splice(to, 0, item);
  return next;
}

/**
 * Ordered fallback models: an add control reusing the model combobox, then
 * one row per model with its position, reorder and remove buttons.
 */
export function FallbackModelsField({ value, onChange, primaryModelId, groups, loading, error }: FallbackModelsFieldProps) {
  const [candidate, setCandidate] = useState("");
  const [addError, setAddError] = useState<string | undefined>();
  const shownError = addError ?? error;

  function updateCandidate(next: string) {
    setCandidate(next);
    setAddError(undefined);
  }

  function add() {
    const found = fallbackCandidateError(candidate, value, primaryModelId);
    if (found !== undefined) {
      setAddError(found);
      return;
    }
    onChange([...value, candidate.trim()]);
    setCandidate("");
  }

  function handleKeyDown(event: KeyboardEvent<HTMLDivElement>) {
    // The combobox claims Enter while its list is open; otherwise Enter adds
    // instead of submitting the form.
    if (event.key !== "Enter" || event.defaultPrevented) return;
    event.preventDefault();
    add();
  }

  function remove(index: number) {
    setAddError(undefined);
    onChange(value.filter((_, candidateIndex) => candidateIndex !== index));
  }

  return (
    <Field label={content.fallbackLabel} htmlFor={ADD_INPUT_ID} hint={content.fallbackHint} error={shownError}>
      <div className="fallback-models">
        <div className="fallback-models__add" onKeyDown={handleKeyDown}>
          <ModelCombobox
            id={ADD_INPUT_ID}
            value={candidate}
            groups={groups}
            loading={loading}
            invalid={shownError !== undefined}
            describedBy={fieldDescriptionId(ADD_INPUT_ID, shownError, content.fallbackHint)}
            onChange={updateCandidate}
          />
          <button type="button" className="button button--secondary" onClick={add}>
            {content.fallbackAddLabel}
          </button>
        </div>
        {value.length === 0 ? (
          <p className="fallback-models__empty">{content.fallbackEmpty}</p>
        ) : (
          <ol className="fallback-models__list" aria-label={content.fallbackListLabel}>
            {value.map((modelId, index) => (
              <li key={modelId} className="fallback-models__row">
                <span className="fallback-models__position">{index + 1}</span>
                <span className="fallback-models__id" title={modelId}>
                  {modelId}
                </span>
                <button
                  type="button"
                  className="button button--icon"
                  aria-label={content.fallbackMoveUpLabel(modelId)}
                  disabled={index === 0}
                  onClick={() => onChange(moved(value, index, index - 1))}
                >
                  ▲
                </button>
                <button
                  type="button"
                  className="button button--icon"
                  aria-label={content.fallbackMoveDownLabel(modelId)}
                  disabled={index === value.length - 1}
                  onClick={() => onChange(moved(value, index, index + 1))}
                >
                  ▼
                </button>
                <button
                  type="button"
                  className="button button--secondary"
                  aria-label={content.fallbackRemoveAriaLabel(modelId)}
                  onClick={() => remove(index)}
                >
                  {content.fallbackRemoveLabel}
                </button>
              </li>
            ))}
          </ol>
        )}
      </div>
    </Field>
  );
}
