import { useEffect, useId, useRef, useState } from "react";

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
  /** Reports every non-empty trimmed key typed so far, complete row or not. */
  onKeysChange?(keys: string[]): void;
  /** Placeholder of the key inputs. */
  keyPlaceholder?: string;
  /**
   * Start with no rows (the add button adds them) and allow removing the
   * last one. Default: at least one row is always shown.
   */
  startEmpty?: boolean;
  /** Keys owned by other fields: a row using one counts as a repeated key. */
  reservedKeys?: readonly string[];
}

/** Where focus goes after the rows change: a row's key input or the add button. */
type FocusTarget = { kind: "row"; rowId: number } | { kind: "add" };

interface CredentialRow {
  rowId: number;
  key: string;
  value: string;
}

const NO_KEYS: readonly string[] = [];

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

/** Row ids whose trimmed key was already used by an earlier row or is reserved. */
function duplicateRowIds(rows: CredentialRow[], reservedKeys: readonly string[]): ReadonlySet<number> {
  const seenKeys = new Set<string>(reservedKeys);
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
  onKeysChange,
  keyPlaceholder = "e.g. apiKey",
  startEmpty = false,
  reservedKeys = NO_KEYS,
}: CredentialsEditorProps) {
  const [rows, setRows] = useState<CredentialRow[]>(() =>
    Object.keys(value).length > 0
      ? Object.entries(value).map(([key, rowValue]) => makeRow(key, rowValue))
      : startEmpty
        ? []
        : [makeRow()],
  );
  const duplicates = duplicateRowIds(rows, reservedKeys);
  const keyInputs = useRef(new Map<number, HTMLInputElement>());
  const addButtonRef = useRef<HTMLButtonElement>(null);
  const pendingFocus = useRef<FocusTarget | null>(null);

  useEffect(() => {
    const target = pendingFocus.current;
    if (target === null) return;
    pendingFocus.current = null;
    const element = target.kind === "add" ? addButtonRef.current : keyInputs.current.get(target.rowId);
    element?.focus();
  }, [rows]);

  const keysSignature = JSON.stringify(rows.map((row) => row.key.trim()).filter((key) => key !== ""));
  useEffect(() => {
    if (!onKeysChange) return;
    onKeysChange(JSON.parse(keysSignature) as string[]);
  }, [keysSignature, onKeysChange]);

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

  function addRow() {
    const added = makeRow();
    pendingFocus.current = { kind: "row", rowId: added.rowId };
    updateRows([...rows, added]);
  }

  function removeRow(rowId: number) {
    const index = rows.findIndex((row) => row.rowId === rowId);
    const remaining = rows.filter((row) => row.rowId !== rowId);
    const next = remaining[index];
    pendingFocus.current = next ? { kind: "row", rowId: next.rowId } : { kind: "add" };
    updateRows(remaining.length > 0 || startEmpty ? remaining : [makeRow()]);
  }

  function registerKeyInput(rowId: number, element: HTMLInputElement | null) {
    if (element) keyInputs.current.set(rowId, element);
    else keyInputs.current.delete(rowId);
  }

  return (
    <div className="credentials-editor">
      {rows.map((row, index) => (
        <CredentialRowEditor
          key={row.rowId}
          row={row}
          position={index + 1}
          keyPlaceholder={keyPlaceholder}
          keyInputRef={(element) => registerKeyInput(row.rowId, element)}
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
        ref={addButtonRef}
        type="button"
        className="button button--secondary"
        onClick={addRow}
      >
        Add credential
      </button>
    </div>
  );
}

function removeLabel(row: CredentialRow, position: number): string {
  const key = row.key.trim();
  return key === "" ? `Remove credential row ${position}` : `Remove credential ${key}`;
}

function CredentialRowEditor({
  row,
  position,
  keyPlaceholder,
  keyInputRef,
  duplicate,
  onPatch,
  onRemove,
}: {
  row: CredentialRow;
  /** 1-based row position, names the row when its key is empty. */
  position: number;
  keyPlaceholder: string;
  keyInputRef(element: HTMLInputElement | null): void;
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
          ref={keyInputRef}
          id={keyId}
          type="text"
          aria-invalid={keyInvalid || undefined}
          value={row.key}
          placeholder={keyPlaceholder}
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
      <button
        type="button"
        className="button button--secondary"
        aria-label={removeLabel(row, position)}
        onClick={onRemove}
      >
        Remove
      </button>
    </div>
  );
}
