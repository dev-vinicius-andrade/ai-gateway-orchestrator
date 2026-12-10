/**
 * All UI copy lives here, separated from components.
 */
export const content = {
  appTitle: "AI Gateway Orchestrator",
  navLabel: "Primary",
  skipToContent: "Skip to content",
  navDashboard: "Dashboard",
  navGateways: "Gateways",
  navSessions: "Sessions",
  navHistory: "History",
  navPlayground: "Playground",
  navCompatibility: "Compatibility",
  navKeys: "Keys",
  placeholderNotice: "Page coming in the next wave of work packages.",
  spinnerDefaultLabel: "Loading",
  retryLabel: "Retry",
  errorStateTitle: "Something went wrong",
  notFound: {
    title: "Page not found",
    description: "This address does not match any page.",
    actionLabel: "Go to dashboard",
  },
  errorNetworkMessage:
    "The gateway API is not reachable — is the API container up?",
} as const;
