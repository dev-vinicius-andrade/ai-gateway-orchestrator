/**
 * Compatibility page UI copy, separated from components.
 */
export const compatibilityContent = {
  heading: "Compatibility",
  runAllLabel: "Run all",
  intro:
    "Checks each gateway with its saved credentials to see whether Claude Code can use it. Each check sends a tiny prompt, so it may use a few tokens.",
  runLabel: "Run checks",
  runningLabel: "Checking…",
  runningNote: "This can take up to a minute and a half.",
  labels: {
    priority: "Priority",
    provider: "Provider",
    model: "Model",
    baseUrl: "Base URL",
  },
  emptyValue: "—",
  verdict: {
    ready: "Works with Claude Code",
    convertible: "Needs a Claude Code copy",
    unsupported: "Not compatible",
    "claude-code-only": "Claude Code only",
  },
  outcome: {
    passed: "Passed",
    failed: "Failed",
    skipped: "Skipped",
  },
  checksTableLabel: (gatewayName: string) => `Checks for ${gatewayName}`,
  columns: {
    check: "Check",
    result: "Result",
    http: "HTTP",
    time: "Time",
    detail: "Detail",
  },
  duration: (ms: number) => `${(ms / 1000).toFixed(1)} s`,
  copyLabel: "Create Claude Code copy",
  copyingLabel: "Creating…",
  copyCreated: (name: string, priority: number) =>
    `Created ${name} at priority ${priority}.`,
  copyEditLink: "Edit it",
  empty: {
    title: "No gateways yet.",
    actionLabel: "Add a gateway",
  },
} as const;
