import { useEffect, useRef } from "react";

import { gatewayListCopy } from "./copy";

export interface ConfirmDeleteDialogProps {
  gatewayName: string;
  busy: boolean;
  onConfirm(): void;
  onCancel(): void;
}

export function ConfirmDeleteDialog({
  gatewayName,
  busy,
  onConfirm,
  onCancel,
}: ConfirmDeleteDialogProps) {
  const cancelRef = useRef<HTMLButtonElement>(null);

  useEffect(() => {
    cancelRef.current?.focus();
  }, []);

  return (
    <div
      className="confirm-dialog__overlay"
      onKeyDown={(event) => {
        if (event.key === "Escape" && !busy) onCancel();
      }}
    >
      <div
        role="dialog"
        aria-modal="true"
        aria-labelledby="confirm-dialog-title"
        className="confirm-dialog"
      >
        <h2 id="confirm-dialog-title" className="confirm-dialog__title">
          {gatewayListCopy.confirmTitle(gatewayName)}
        </h2>
        <p className="confirm-dialog__description">
          {gatewayListCopy.confirmDescription}
        </p>
        <div className="confirm-dialog__actions">
          <button
            ref={cancelRef}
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
