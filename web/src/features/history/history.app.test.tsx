import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";

import type { RoutingHistoryEntry } from "../../api/types";
import { installFetchStub, renderApp } from "../../testing/appHarness";

const servedEntry: RoutingHistoryEntry = {
  id: "h-1",
  occurredAt: "2026-06-01T12:00:00Z",
  outcome: "succeeded",
  servedByGatewayId: "gw-1",
  servedByGatewayName: "Alpha",
  modelUsed: "claude-fable-5-2",
  tokensUsed: 42,
  inputTokens: null,
  cacheReadTokens: null,
  cacheWriteTokens: null,
  durationMs: 310,
  attempts: [
    {
      order: 1,
      gatewayId: "gw-1",
      gatewayName: "Alpha",
      providerType: "anthropic-subscription",
      succeeded: true,
      failureMessage: null,
      modelId: null,
    },
  ],
};

afterEach(() => {
  vi.unstubAllGlobals();
});

describe("History page in the app", () => {
  it("is reachable from the primary navigation", async () => {
    const user = userEvent.setup();
    const stub = installFetchStub({ routingHistory: [servedEntry] });
    renderApp("/");

    const nav = screen.getByRole("navigation", { name: "Primary" });
    const link = within(nav).getByRole("link", { name: "History" });
    expect(link).toHaveAttribute("href", "/history");

    await user.click(link);
    expect(await screen.findByRole("heading", { level: 1, name: "History" })).toBeInTheDocument();
    expect(await screen.findByText("served by Alpha · claude-fable-5-2")).toBeInTheDocument();
    expect(link).toHaveAttribute("aria-current", "page");
    expect(stub.requests("GET", "/api/routing-history")).toEqual([
      expect.objectContaining({ url: "/api/routing-history?limit=50" }),
    ]);
  });

  it("turns a malformed payload into the error state, not a blank screen", async () => {
    installFetchStub({
      routingHistory: [{ id: "h-1", outcome: "maybe" }] as unknown as RoutingHistoryEntry[],
    });
    renderApp("/history");

    const alert = await screen.findByRole("alert");
    expect(alert).toHaveTextContent("GET /api/routing-history");
    expect(within(alert).getByRole("button", { name: "Retry" })).toBeInTheDocument();
  });
});
