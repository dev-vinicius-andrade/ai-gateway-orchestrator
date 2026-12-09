/**
 * Playground UI copy, separated from components.
 */
export const playgroundContent = {
  heading: "Playground",
  systemPromptLabel: "System prompt",
  messageLabel: "Message",
  messageRequired: "Message is required.",
  sendLabel: "Send",
  sendingLabel: "Sending…",
  meta: (modelUsed: string, tokensUsed: number, servedBy?: string) =>
    servedBy === undefined
      ? `${modelUsed} · ${tokensUsed} tokens`
      : `served by ${servedBy} · ${modelUsed} · ${tokensUsed} tokens`,
  failoverBadge: "Failover",
  seeAttemptsLinkLabel: "See attempts",
  noGatewaysLinkLabel: "Add a gateway",
  allFailedLinkLabel: "See what failed",
} as const;
