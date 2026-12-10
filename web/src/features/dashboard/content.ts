/**
 * Dashboard UI copy, separated from components.
 */
export const dashboardContent = {
  heading: "Dashboard",
  refetchLabel: "Refresh",
  tiles: {
    totalGateways: "Gateways",
    totalGatewaysHint: (active: number) => `${active} active, tried in priority order, 1 first.`,
    highestPriority: "Highest priority",
    highestPriorityHint: "This gateway receives prompts first.",
    noActiveGateway: "No active gateway",
    ultraEnabled: "Ultra enabled",
    ultraEnabledHint: "Gateways currently set to ultra mode.",
  },
  status: {
    reachable: "Reachable",
    unreachable: "Unreachable",
    unknown: "Unknown",
    disabled: "Disabled",
  },
  statusChecking: "Checking…",
  labels: {
    priority: "Priority",
    model: "Model",
    effort: "Effort",
    provider: "Provider",
  },
  empty: {
    title: "No gateways yet",
    description:
      "Add your first gateway to start routing prompts. Gateways are tried in priority order, from 1 (highest) down.",
    actionLabel: "Add a gateway",
  },
} as const;
