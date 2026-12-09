import { ConfirmDialog } from "../../components/ConfirmDialog";
import { gatewayListCopy } from "./copy";

export interface ConfirmDeleteDialogProps {
  gatewayName: string;
  busy: boolean;
  onConfirm(): void;
  onCancel(): void;
}

/** Delete confirmation for one gateway, built on the shared modal ConfirmDialog. */
export function ConfirmDeleteDialog({
  gatewayName,
  busy,
  onConfirm,
  onCancel,
}: ConfirmDeleteDialogProps) {
  return (
    <ConfirmDialog
      title={gatewayListCopy.confirmTitle(gatewayName)}
      description={gatewayListCopy.confirmDescription}
      cancelLabel={gatewayListCopy.confirmCancelLabel}
      confirmLabel={gatewayListCopy.confirmDeleteLabel}
      busy={busy}
      onConfirm={onConfirm}
      onCancel={onCancel}
    />
  );
}
