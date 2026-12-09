/**
 * UI copy for the gateway list feature, separated from components.
 */
export const gatewayListCopy = {
  pageTitle: "Gateways",
  listHeading: "Routing order",
  listHint:
    "Gateways are tried in order, priority 1 first. Select a gateway's name to edit it; use the arrows to change the order. With a row focused, Enter edits and the arrow keys move it.",
  emptyTitle: "No gateways configured",
  emptyDescription:
    "Add your first gateway to start routing prompts.",
  emptyActionLabel: "Add a gateway",
  moveUpLabel: "Move up",
  moveDownLabel: "Move down",
  moveTopLabel: "Move to top",
  deleteLabel: "Delete",
  priorityLabel: "Priority",
  reorderPartialNote:
    "The reorder was only partially applied — the list now shows the server state.",
  confirmTitle: (name: string) => `Delete ${name}?`,
  confirmDescription:
    "This gateway will no longer receive routed prompts. This cannot be undone.",
  confirmCancelLabel: "Cancel",
  confirmDeleteLabel: "Delete gateway",
  missingGatewayNotice:
    "That gateway was already deleted. The list has been refreshed.",
  savedNotice: (name: string) => `${name} saved.`,
  deletedNotice: (name: string) => `${name} deleted.`,
  status: {
    reachable: "Reachable",
    unreachable: "Unreachable",
    unknown: "Unknown",
    checking: "Checking…",
  },
  reorderFailed: "Reorder failed — the previous order is restored.",
  retryReorderLabel: "Retry reorder",
} as const;
