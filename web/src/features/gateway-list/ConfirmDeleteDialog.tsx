import { useEffect, useRef } from "react";

import { gatewayListCopy } from "./copy";

const FOCUSABLE_SELECTOR =
  'button:not(:disabled), [href], input:not(:disabled), select:not(:disabled), textarea:not(:disabled), [tabindex]:not([tabindex="-1"])';

export interface ConfirmDeleteDialogProps {
  gatewayName: string;
  busy: boolean;
  onConfirm(): void;
  onCancel(): void;
}

/**
 * Modal delete confirmation: traps Tab/Shift+Tab inside the dialog, closes
 * on Escape (ignored while a delete is in flight), keeps the background
 * unreachable and restores focus to the element that opened it on close.
 */
export function ConfirmDeleteDialog({
  gatewayName,
  busy,
  onConfirm,
  onCancel,
}: ConfirmDeleteDialogProps) {
  const dialogRef = useRef<HTMLDivElement>(null);
  const restoreFocusRef = useRef<HTMLElement | null>(null);
  if (restoreFocusRef.current === null) {
    restoreFocusRef.current =
      document.activeElement instanceof HTMLElement
        ? document.activeElement
        : null;
  }

  // Latest-value refs keep the document listeners mounted for the dialog's
  // whole life instead of re-running on every parent render.
  const busyRef = useRef(busy);
  busyRef.current = busy;
  const onCancelRef = useRef(onCancel);
  onCancelRef.current = onCancel;

  useEffect(() => {
    const dialog = dialogRef.current;
    if (dialog) {
      const first = dialog.querySelector<HTMLElement>(FOCUSABLE_SELECTOR);
      (first ?? dialog).focus();
    }

    function focusableWithin(element: HTMLElement): HTMLElement[] {
      return Array.from(
        element.querySelectorAll<HTMLElement>(FOCUSABLE_SELECTOR),
      ).filter((candidate) => !candidate.hasAttribute("disabled"));
    }

    function handleKeyDown(event: KeyboardEvent) {
      if (event.key === "Escape") {
        event.preventDefault();
        if (!busyRef.current) onCancelRef.current();
        return;
      }
      const dialog = dialogRef.current;
      if (event.key !== "Tab" || dialog === null) return;

      const focusable = focusableWithin(dialog);
      if (focusable.length === 0) return;
      const first = focusable[0];
      const last = focusable[focusable.length - 1];
      const active = document.activeElement;
      const inside = active instanceof Node && dialog.contains(active);

      if (event.shiftKey) {
        if (!inside || active === first) {
          event.preventDefault();
          last.focus();
        }
        return;
      }
      if (!inside || active === last) {
        event.preventDefault();
        first.focus();
      }
    }

    document.addEventListener("keydown", handleKeyDown);
    return () => {
      document.removeEventListener("keydown", handleKeyDown);
      restoreFocusRef.current?.focus();
    };
  }, []);

  return (
    <div className="confirm-dialog__overlay">
      <div
        ref={dialogRef}
        role="dialog"
        aria-modal="true"
        aria-labelledby="confirm-dialog-title"
        className="confirm-dialog"
        tabIndex={-1}
      >
        <h2 id="confirm-dialog-title" className="confirm-dialog__title">
          {gatewayListCopy.confirmTitle(gatewayName)}
        </h2>
        <p className="confirm-dialog__description">
          {gatewayListCopy.confirmDescription}
        </p>
        <div className="confirm-dialog__actions">
          <button
            type="button"
            className="button button--secondary"
            onClick={onCancel}
            disabled={busy}
          >
            {gatewayListCopy.confirmCancelLabel}
          </button>
          <button
            type="button"
            className="button button--danger"
            onClick={onConfirm}
            disabled={busy}
          >
            {gatewayListCopy.confirmDeleteLabel}
          </button>
        </div>
      </div>
    </div>
  );
}
