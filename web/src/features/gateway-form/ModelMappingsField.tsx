import { useState, type KeyboardEvent } from "react";

import type { ModelMapping } from "../../api/types";
import { Field, fieldDescriptionId } from "../../components/Field";
import { gatewayFormContent as content } from "./content";
import { moved } from "./listOrder";
import { ModelCombobox } from "./ModelCombobox";
import type { ModelOptionGroup } from "./modelOptions";
import { EMPTY_MAPPING, mappingCandidateError, type MappingError } from "./validation";

export interface ModelMappingsFieldProps {
  /** Ordered mappings; the first match wins. */
  value: readonly ModelMapping[];
  onChange(value: ModelMapping[]): void;
  /** Text in the add row, owned by the form so unadded text can block submit. */
  draft: ModelMapping;
  onDraftChange(draft: ModelMapping): void;
  /** The same suggestions the primary model control offers. */
  groups: readonly ModelOptionGroup[];
  loading?: boolean;
  /** Field-level error (unadded text, client validation or server). */
  error?: string;
}

const MATCH_INPUT_ID = "model-mapping-match";
const MODEL_INPUT_ID = "model-mapping-model";

/**
 * Ordered model mappings: an add row (requested text, model to use), then one
 * row per mapping sharing the fallback list's styles.
 */
export function ModelMappingsField({ value, onChange, draft, onDraftChange, groups, loading, error }: ModelMappingsFieldProps) {
  const [addError, setAddError] = useState<MappingError | undefined>();
  const shownError = addError?.message ?? error;
  const invalidInput = addError?.field ?? (error === undefined ? undefined : "match");
  const describedBy = fieldDescriptionId(MATCH_INPUT_ID, shownError, content.mappingHint);

  function updateDraft(patch: Partial<ModelMapping>) {
    onDraftChange({ ...draft, ...patch });
    setAddError(undefined);
  }

  function updateList(next: ModelMapping[]) {
    onChange(next);
    setAddError(undefined);
  }

  function add() {
    const found = mappingCandidateError(draft, value);
    if (found !== undefined) {
      setAddError(found);
      return;
    }
    updateList([...value, { match: draft.match.trim(), modelId: draft.modelId.trim() }]);
    onDraftChange(EMPTY_MAPPING);
  }

  function handleKeyDown(event: KeyboardEvent<HTMLDivElement>) {
    // The combobox claims Enter while its list is open; otherwise Enter adds
    // instead of submitting the form.
    if (event.key !== "Enter" || event.defaultPrevented) return;
    event.preventDefault();
    add();
  }

  return (
    <Field label={content.mappingLabel} htmlFor={MATCH_INPUT_ID} hint={content.mappingHint} error={shownError}>
      {/* A fragment, so Field leaves the invalid state to the two inputs. */}
      <>
        <div className="fallback-models">
          <div className="credentials-editor__row" onKeyDown={handleKeyDown}>
            <div>
              <label className="field__label" htmlFor={MATCH_INPUT_ID}>
                {content.mappingMatchLabel}
              </label>
              <input
                id={MATCH_INPUT_ID}
                type="text"
                value={draft.match}
                placeholder={content.mappingMatchPlaceholder}
                autoComplete="off"
                spellCheck={false}
                aria-invalid={invalidInput === "match" || undefined}
                aria-describedby={describedBy}
                onChange={(event) => updateDraft({ match: event.target.value })}
              />
            </div>
            <div>
              <label className="field__label" htmlFor={MODEL_INPUT_ID}>
                {content.mappingModelLabel}
              </label>
              <ModelCombobox
                id={MODEL_INPUT_ID}
                value={draft.modelId}
                groups={groups}
                loading={loading}
                invalid={invalidInput === "modelId"}
                describedBy={describedBy}
                onChange={(modelId) => updateDraft({ modelId })}
              />
            </div>
            <button
              type="button"
              className="button button--secondary"
              aria-label={content.mappingAddAriaLabel}
              onClick={add}
            >
              {content.mappingAddLabel}
            </button>
          </div>
          <MappingList value={value} onChange={updateList} />
        </div>
      </>
    </Field>
  );
}

function MappingList({ value, onChange }: Pick<ModelMappingsFieldProps, "value" | "onChange">) {
  if (value.length === 0) return <p className="fallback-models__empty">{content.mappingEmpty}</p>;
  return (
    <ol className="fallback-models__list" aria-label={content.mappingListLabel}>
      {value.map(({ match, modelId }, index) => (
        <li key={match} className="fallback-models__row">
          <span className="fallback-models__position">{index + 1}</span>
          <span className="fallback-models__id" title={content.mappingText(match, modelId)}>
            {content.mappingText(match, modelId)}
          </span>
          <button
            type="button"
            className="button button--icon"
            aria-label={content.mappingMoveUpLabel(match)}
            disabled={index === 0}
            onClick={() => onChange(moved(value, index, index - 1))}
          >
            ▲
          </button>
          <button
            type="button"
            className="button button--icon"
            aria-label={content.mappingMoveDownLabel(match)}
            disabled={index === value.length - 1}
            onClick={() => onChange(moved(value, index, index + 1))}
          >
            ▼
          </button>
          <button
            type="button"
            className="button button--secondary"
            aria-label={content.mappingRemoveAriaLabel(match)}
            onClick={() => onChange(value.filter((_, candidateIndex) => candidateIndex !== index))}
          >
            {content.mappingRemoveLabel}
          </button>
        </li>
      ))}
    </ol>
  );
}
