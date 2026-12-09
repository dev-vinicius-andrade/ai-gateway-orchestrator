import { useEffect, useId, useState } from "react";

import type { Credentials } from "../api/types";

export interface CredentialsEditorProps {
  value: Credentials;
  onChange(v: Credentials): void;
  /** Row-level validation error shown beneath the rows. */
  error?: string;
  /** Reports how many rows are incomplete (key or value filled, not both). */
  onIncompleteCountChange?(count: number): void;
  /** Reports how many rows repeat a key already used by an earlier row. */
  onDuplicateCountChange?(count: number): void;
}

interface CredentialRow {
  rowId: number;
  key: string;
  value: string;
}

let nextRowId = 0;
function makeRow(key = "", value = ""): CredentialRow {
  return { rowId: nextRowId++, key, value };
}

function isIncompleteRow(row: CredentialRow): boolean {
  const key = row.key.trim();
  // A key with an empty value would wipe stored credentials on the backend:
  // treat key-without-value (or value-without-key) as an incomplete row.
  return (key !== "" && row.value === "") || (key === "" && row.value !== "");
}

/** Row ids whose trimmed key was already used by an earlier row. */
function duplicateRowIds(rows: CredentialRow[]): ReadonlySet<number> {
  const seenKeys = new Set<string>();
  const duplicates = new Set<number>();
  for (const row of rows) {
    const key = row.key.trim();
    if (key === "") continue;
    if (seenKeys.has(key)) duplicates.add(row.rowId);
    seenKeys.add(key);
  }
  return duplicates;
}

function rowsToCredentials(rows: CredentialRow[]): Credentials {
  const result: Credentials = {};
  for (const row of rows) {
    const key = row.key.trim();
    // Only complete rows (key and value both non-empty) travel; an empty row
    // is ignored and an incomplete row would otherwise wipe stored values.
    if (key !== "" && row.value !== "") result[key] = row.value;
  }
  return result;
}

/**
 * Key/value editor for write-only credentials. The stored values are never
 * displayed: the edit form passes an empty object and new rows replace them.
 * Incomplete rows (key without value, or value without key) are excluded from
 * the payload and surfaced through `error` + `onIncompleteCountChange` so the
 * form can block submit instead of silently dropping or wiping values. Rows
 * repeating an earlier row's key are flagged the same way through
 * `onDuplicateCountChange`.
 */
export function CredentialsEditor({
  value,
  onChange,
  error,
  onIncompleteCountChange,
  onDuplicateCountChange,
}: CredentialsEditorProps) {
  const [rows, setRows] = useState<CredentialRow[]>(() =>
    Object.keys(value).length > 0
      ? Object.entries(value).map(([key, rowValue]) => makeRow(key, rowValue))
      : [makeRow()],
  );
  const duplicates = duplicateRowIds(rows);

  useEffect(() => {
    if (!onIncompleteCountChange) return;
    onIncompleteCountChange(rows.filter(isIncompleteRow).length);
  }, [rows, onIncompleteCountChange]);

  const duplicateCount = duplicates.size;
  useEffect(() => {
    if (!onDuplicateCountChange) return;
    onDuplicateCountChange(duplicateCount);
  }, [duplicateCount, onDuplicateCountChange]);

  function updateRows(next: CredentialRow[]) {
    setRows(next);
    onChange(rowsToCredentials(next));
  }

  function patchRow(rowId: number, patch: Partial<CredentialRow>) {
    updateRows(rows.map((row) => (row.rowId === rowId ? { ...row, ...patch } : row)));
  }

  function removeRow(rowId: number) {
    const remaining = rows.filter((row) => row.rowId !== rowId);
    updateRows(remaining.length > 0 ? remaining : [makeRow()]);
  }

  return (
    <div className="credentials-editor">
      {rows.map((row) => (
        <CredentialRowEditor
          key={row.rowId}
          row={row}
          duplicate={duplicates.has(row.rowId)}
          onPatch={(patch) => patchRow(row.rowId, patch)}
          onRemove={() => removeRow(row.rowId)}
        />
      ))}
      {error ? (
        <p className="field__error" role="alert">
          {error}
        </p>
      ) : null}
      <button
        type="button"
        className="button button--secondary"
        onClick={() => updateRows([...rows, makeRow()])}
      >
        Add credential
      </button>
    </div>
  );
}

function CredentialRowEditor({
  row,
  duplicate,
  onPatch,
  onRemove,
}: {
  row: CredentialRow;
  duplicate: boolean;
  onPatch(patch: Partial<CredentialRow>): void;
  onRemove(): void;
}) {
  const keyId = useId();
  const valueId = useId();
  const incomplete = isIncompleteRow(row);
  const keyInvalid = incomplete || duplicate;
  return (
    <div className="credentials-editor__row">
      <div>
        <label className="field__label" htmlFor={keyId}>
          Key
        </label>
        <input
          id={keyId}
          type="text"
          aria-invalid={keyInvalid || undefined}
          value={row.key}
          placeholder="e.g. apiKey"
          onChange={(event) => onPatch({ key: event.target.value })}
        />
      </div>
      <div>
        <label className="field__label" htmlFor={valueId}>
          Value
        </label>
        <input
          id={valueId}
          type="password"
          aria-invalid={incomplete || undefined}
          value={row.value}
          placeholder="secret value"
          onChange={(event) => onPatch({ value: event.target.value })}
        />
      </div>
      <button type="button" className="button button--secondary" onClick={onRemove}>
        Remove
      </button>
    </div>
  );
}
