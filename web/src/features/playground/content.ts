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
  meta: (modelUsed: string, tokensUsed: number) => `${modelUsed} · ${tokensUsed} tokens`,
  noGatewaysLinkLabel: "Add a gateway",
  allFailedLinkLabel: "See what failed",
} as const;
