import { useId, useState } from "react";

import type { CredentialField, Credentials } from "../../api/types";
import { gatewayFormContent as content } from "./content";

export interface CredentialFieldsProps {
  /** The provider type's credential schema, in display order. */
  fields: readonly CredentialField[];
  /** Typed values by key. */
  values: Credentials;
  /** Required-field errors by key. */
  errors: Readonly<Record<string, string>>;
  onChange(key: string, value: string): void;
  /** Edit form: keys stored on the server. */
  storedKeys?: readonly string[];
  /** Edit form: stored keys marked for removal on save. */
  removedKeys?: readonly string[];
  /** Edit form: marks or unmarks a stored key for removal. */
  onToggleRemove?(key: string): void;
}

const NO_KEYS: readonly string[] = [];

/**
 * One fixed row per schema credential, then (edit form) read-only rows for
 * stored keys the schema does not list. Keys are not editable here; free
 * key/value rows live in CredentialsEditor.
 */
export function CredentialFields({
  fields,
  values,
  errors,
  onChange,
  storedKeys = NO_KEYS,
  removedKeys = NO_KEYS,
  onToggleRemove,
}: CredentialFieldsProps) {
  const schemaKeys = fields.map((field) => field.key);
  const extraStoredKeys = storedKeys.filter((key) => !schemaKeys.includes(key));
  const toggleRemove = (key: string) => onToggleRemove?.(key);

  return (
    <div className="credential-fields">
      {fields.map((field) => (
        <SchemaCredentialRow
          key={field.key}
          field={field}
          value={values[field.key] ?? ""}
          error={errors[field.key]}
          saved={storedKeys.includes(field.key)}
          removable={onToggleRemove !== undefined && !field.required && storedKeys.includes(field.key)}
          removed={removedKeys.includes(field.key)}
          onChange={(value) => onChange(field.key, value)}
          onToggleRemove={() => toggleRemove(field.key)}
        />
      ))}
      {extraStoredKeys.map((key) => (
        <StoredCredentialRow
          key={key}
          credentialKey={key}
          removed={removedKeys.includes(key)}
          onToggleRemove={() => toggleRemove(key)}
        />
      ))}
    </div>
  );
}

function SavedBadge() {
  return <span className="credential-field__badge">{content.credentialSavedBadge}</span>;
}

function RemovalControl({
  credentialKey,
  removed,
  onToggle,
}: {
  credentialKey: string;
  removed: boolean;
  onToggle(): void;
}) {
  return (
    <button
      type="button"
      className="button button--secondary"
      aria-label={
        removed
          ? `${content.credentialUndoLabel} removing ${credentialKey}`
          : `${content.credentialRemoveLabel} ${credentialKey}`
      }
      onClick={onToggle}
    >
      {removed ? content.credentialUndoLabel : content.credentialRemoveLabel}
    </button>
  );
}

function SchemaCredentialRow({
  field,
  value,
  error,
  saved,
  removable,
  removed,
  onChange,
  onToggleRemove,
}: {
  field: CredentialField;
  value: string;
  error: string | undefined;
  saved: boolean;
  removable: boolean;
  removed: boolean;
  onChange(value: string): void;
  onToggleRemove(): void;
}) {
  const inputId = useId();
  const helpId = `${inputId}-help`;
  const errorId = `${inputId}-error`;
  const [shown, setShown] = useState(false);
  const savedSecret = saved && field.secret;
  const placeholder = savedSecret ? content.credentialSavedPlaceholder : content.example(field.example);
  const describedBy = error ? `${helpId} ${errorId}` : helpId;

  return (
    <div className="credential-field">
      <div className="credential-field__header">
        <label className="field__label credential-field__key" htmlFor={inputId}>
          {field.key}
        </label>
        {field.required ? null : (
          <span className="credential-field__tag">{content.credentialOptionalTag}</span>
        )}
        {savedSecret ? <SavedBadge /> : null}
      </div>
      {removed ? (
        <div className="credential-field__control">
          <p className="credential-field__removed" role="status">
            {content.credentialWillBeRemoved}
          </p>
          <RemovalControl credentialKey={field.key} removed onToggle={onToggleRemove} />
        </div>
      ) : (
        <div className="credential-field__control">
          <input
            id={inputId}
            type={field.secret && !shown ? "password" : field.secret ? "text" : "url"}
            value={value}
            placeholder={placeholder}
            autoComplete="off"
            spellCheck={false}
            aria-invalid={error ? true : undefined}
            aria-describedby={describedBy}
            onChange={(event) => onChange(event.target.value)}
          />
          {field.secret ? (
            <button
              type="button"
              className="button button--secondary"
              aria-pressed={shown}
              aria-label={`${shown ? content.credentialHideLabel : content.credentialShowLabel} ${field.key}`}
              onClick={() => setShown((current) => !current)}
            >
              {shown ? content.credentialHideLabel : content.credentialShowLabel}
            </button>
          ) : null}
          {removable ? (
            <RemovalControl credentialKey={field.key} removed={false} onToggle={onToggleRemove} />
          ) : null}
        </div>
      )}
      <p className="field__hint" id={helpId}>
        {field.description}
      </p>
      {error ? (
        <p className="field__error" id={errorId} role="alert">
          {error}
        </p>
      ) : null}
    </div>
  );
}

function StoredCredentialRow({
  credentialKey,
  removed,
  onToggleRemove,
}: {
  credentialKey: string;
  removed: boolean;
  onToggleRemove(): void;
}) {
  return (
    <div className="credential-field">
      <div className="credential-field__header">
        <span className="field__label credential-field__key">{credentialKey}</span>
        <SavedBadge />
      </div>
      <div className="credential-field__control">
        {removed ? (
          <p className="credential-field__removed" role="status">
            {content.credentialWillBeRemoved}
          </p>
        ) : (
          <span className="credential-field__masked">{content.credentialMaskedValue}</span>
        )}
        <RemovalControl credentialKey={credentialKey} removed={removed} onToggle={onToggleRemove} />
      </div>
    </div>
  );
}
