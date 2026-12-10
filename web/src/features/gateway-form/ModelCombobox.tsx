import { useEffect, useRef, useState, type ChangeEvent, type KeyboardEvent, type RefObject } from "react";

import type { ModelInfo } from "../../api/types";
import { gatewayFormContent as content } from "./content";
import type { ModelOptionGroup } from "./modelOptions";
import "./ModelCombobox.css";

export interface ModelComboboxProps {
  /** Id of the input, so a Field label names it. */
  id: string;
  /** The model ID; whatever is typed is accepted. */
  value: string;
  onChange(value: string): void;
  groups: readonly ModelOptionGroup[];
  /** Shows a muted "Loading models…" row; typing stays possible. */
  loading?: boolean;
  /** A muted row for a failure that belongs to no group. */
  notice?: string;
  placeholder?: string;
  invalid?: boolean;
  describedBy?: string;
}

interface VisibleOption {
  model: ModelInfo;
  optionId: string;
}

interface VisibleGroup {
  key: string;
  labelId: string;
  label: string;
  error?: string;
  options: VisibleOption[];
}

function matchesQuery(model: ModelInfo, query: string): boolean {
  const needle = query.toLowerCase();
  return model.id.toLowerCase().includes(needle) || model.name.toLowerCase().includes(needle);
}

/**
 * Groups as shown for a filter: options keep stable ids; a filter hides
 * non-matching options, empty groups and group errors.
 */
function visibleGroups(groups: readonly ModelOptionGroup[], query: string, idPrefix: string): VisibleGroup[] {
  const filtering = query !== "";
  return groups
    .map((group, groupIndex) => ({
      key: group.key,
      labelId: `${idPrefix}-group-${groupIndex}`,
      label: group.label,
      error: filtering ? undefined : group.error,
      options: group.models
        .map((model, modelIndex) => ({ model, optionId: `${idPrefix}-option-${groupIndex}-${modelIndex}` }))
        .filter((option) => !filtering || matchesQuery(option.model, query)),
    }))
    .filter((group) => group.options.length > 0 || group.error !== undefined);
}

/** Next active index, wrapping; -1 when there is nothing to activate. */
function nextIndex(current: number, step: 1 | -1, count: number): number {
  if (count === 0) return -1;
  if (current < 0 || current >= count) return step > 0 ? 0 : count - 1;
  return (current + step + count) % count;
}

function useCloseOnOutsidePointer(open: boolean, rootRef: RefObject<HTMLElement | null>, close: () => void) {
  const latestClose = useRef(close);
  latestClose.current = close;
  useEffect(() => {
    if (!open) return;
    const handlePointerDown = (event: MouseEvent) => {
      if (!rootRef.current?.contains(event.target as Node)) latestClose.current();
    };
    document.addEventListener("mousedown", handlePointerDown);
    return () => document.removeEventListener("mousedown", handlePointerDown);
  }, [open, rootRef]);
}

function useScrollIntoView(optionId: string | undefined) {
  useEffect(() => {
    if (optionId === undefined) return;
    document.getElementById(optionId)?.scrollIntoView?.({ block: "nearest" });
  }, [optionId]);
}

/**
 * Model ID input with a grouped suggestion list (WAI-ARIA 1.2 combobox with
 * a listbox popup and list autocomplete). The input value is the model ID.
 */
export function ModelCombobox({
  id,
  value,
  onChange,
  groups,
  loading = false,
  notice,
  placeholder,
  invalid,
  describedBy,
}: ModelComboboxProps) {
  const listboxId = `${id}-listbox`;
  const rootRef = useRef<HTMLDivElement>(null);
  const [open, setOpen] = useState(false);
  // null: opened without typing, so every option shows.
  const [query, setQuery] = useState<string | null>(null);
  const [activeIndex, setActiveIndex] = useState(-1);

  const shown = visibleGroups(groups, query ?? "", listboxId);
  const options = shown.flatMap((group) => group.options);
  const active = open ? options[activeIndex] : undefined;
  const noMatch = query !== null && query !== "" && options.length === 0 && !loading;
  const hasRows = shown.length > 0 || loading || noMatch || notice !== undefined;
  const expanded = open && hasRows;

  function close() {
    setOpen(false);
    setQuery(null);
    setActiveIndex(-1);
  }

  function openList(firstActive: number) {
    setOpen(true);
    setQuery(null);
    setActiveIndex(firstActive);
  }

  function select(model: ModelInfo) {
    onChange(model.id);
    close();
  }

  useCloseOnOutsidePointer(open, rootRef, close);
  useScrollIntoView(active?.optionId);

  function handleChange(event: ChangeEvent<HTMLInputElement>) {
    onChange(event.target.value);
    setQuery(event.target.value);
    setOpen(true);
    setActiveIndex(-1);
  }

  function move(step: 1 | -1) {
    if (!open) {
      const all = visibleGroups(groups, "", listboxId).flatMap((group) => group.options);
      openList(nextIndex(-1, step, all.length));
      return;
    }
    setActiveIndex(nextIndex(activeIndex, step, options.length));
  }

  function handleEnter(event: KeyboardEvent<HTMLInputElement>) {
    if (!open) return;
    event.preventDefault();
    if (active === undefined) close();
    else select(active.model);
  }

  function handleEscape(event: KeyboardEvent<HTMLInputElement>) {
    if (!open) return;
    event.preventDefault();
    close();
  }

  const keyHandlers: Record<string, (event: KeyboardEvent<HTMLInputElement>) => void> = {
    ArrowDown: (event) => {
      event.preventDefault();
      move(1);
    },
    ArrowUp: (event) => {
      event.preventDefault();
      move(-1);
    },
    Enter: handleEnter,
    Escape: handleEscape,
    Tab: () => close(),
  };

  return (
    <div className="model-combobox" ref={rootRef}>
      <input
        id={id}
        type="text"
        role="combobox"
        className="model-combobox__input"
        value={value}
        placeholder={placeholder}
        autoComplete="off"
        spellCheck={false}
        aria-expanded={expanded}
        aria-controls={listboxId}
        aria-autocomplete="list"
        aria-activedescendant={active?.optionId}
        aria-invalid={invalid || undefined}
        aria-describedby={describedBy}
        onChange={handleChange}
        onFocus={() => openList(-1)}
        onClick={() => {
          if (!open) openList(-1);
        }}
        onKeyDown={(event) => keyHandlers[event.key]?.(event)}
      />
      <div
        id={listboxId}
        role="listbox"
        aria-label={content.modelListboxLabel}
        className="model-combobox__listbox"
        hidden={!expanded}
      >
        {shown.map((group) => (
          <div key={group.key} role="group" aria-labelledby={group.labelId} className="model-combobox__group">
            <div id={group.labelId} role="presentation" className="model-combobox__group-label">
              {group.label}
            </div>
            {group.error !== undefined ? (
              <div className="model-combobox__status">{content.modelGroupError(group.error)}</div>
            ) : null}
            {group.options.map((option) => (
              <ModelOption
                key={option.optionId}
                option={option}
                active={option.optionId === active?.optionId}
                current={option.model.id === value}
                onSelect={select}
              />
            ))}
          </div>
        ))}
        {notice !== undefined ? <div className="model-combobox__status">{notice}</div> : null}
        {loading ? <div className="model-combobox__status">{content.modelListLoading}</div> : null}
        {noMatch ? <div className="model-combobox__status">{content.modelNoMatch(query ?? "")}</div> : null}
      </div>
    </div>
  );
}

interface ModelOptionProps {
  option: VisibleOption;
  active: boolean;
  current: boolean;
  onSelect(model: ModelInfo): void;
}

function ModelOption({ option, active, current, onSelect }: ModelOptionProps) {
  const { model } = option;
  const className = [
    "model-combobox__option",
    active ? "model-combobox__option--active" : "",
    current ? "model-combobox__option--current" : "",
  ]
    .filter(Boolean)
    .join(" ");
  return (
    <div
      id={option.optionId}
      role="option"
      aria-selected={active}
      className={className}
      // Keep focus in the input so selecting does not blur it.
      onMouseDown={(event) => event.preventDefault()}
      onClick={() => onSelect(model)}
    >
      <span className="model-combobox__id">{model.id}</span>
      {model.name !== model.id ? (
        <>
          {" "}
          <span className="model-combobox__name">{model.name}</span>
        </>
      ) : null}
      {model.supportsUltraMode ? (
        <>
          {" "}
          <span className="model-combobox__tag">{content.modelUltraTag}</span>
        </>
      ) : null}
    </div>
  );
}
