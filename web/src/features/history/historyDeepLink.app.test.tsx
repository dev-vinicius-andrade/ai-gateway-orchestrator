import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

import type { RoutingAttempt, RoutingHistoryEntry } from "../../api/types";
import { installFetchStub, renderApp } from "../../testing/appHarness";

function attempt(order: number, name: string, succeeded: boolean): RoutingAttempt {
  return {
    order,
    gatewayId: `gw-${order}`,
    gatewayName: name,
    providerType: "api-key",
    succeeded,
    failureMessage: succeeded ? null : "HTTP 529: overloaded",
    modelId: null,
  };
}

function entry(id: string, minute: number, attempts: RoutingAttempt[]): RoutingHistoryEntry {
  const served = attempts.find((candidate) => candidate.succeeded);
  return {
    id,
    occurredAt: `2026-06-01T12:${String(minute).padStart(2, "0")}:00Z`,
    outcome: served ? "succeeded" : "failed",
    servedByGatewayId: served?.gatewayId ?? null,
    servedByGatewayName: served?.gatewayName ?? null,
    modelUsed: served ? "gpt-x" : null,
    tokensUsed: served ? 10 : null,
    inputTokens: null,
    cacheReadTokens: null,
    cacheWriteTokens: null,
    durationMs: 100,
    attempts,
  };
}

const newerFailover = entry("h-new", 30, [attempt(1, "Alpha", false), attempt(2, "Beta", true)]);
const olderFailover = entry("h-old", 10, [attempt(1, "Gamma", false), attempt(2, "Delta", true)]);
const clean = entry("h-clean", 20, [attempt(1, "Alpha", true)]);

const scrollIntoView = vi.fn();

beforeEach(() => {
  scrollIntoView.mockClear();
  // jsdom has no layout, so it does not implement scrollIntoView.
  Element.prototype.scrollIntoView = scrollIntoView;
});

afterEach(() => {
  vi.unstubAllGlobals();
});

function toggleFor(gatewayName: string): HTMLElement {
  return screen.getByRole("button", { name: new RegExp(`served by ${gatewayName}`) });
}

describe("History deep link", () => {
  it("expands, scrolls to and focuses the entry named by ?entry=", async () => {
    installFetchStub({ routingHistory: [newerFailover, clean, olderFailover] });
    renderApp("/history?entry=h-old");

    await screen.findByRole("heading", { level: 1, name: "History" });
    const toggle = await waitFor(() => {
      const element = toggleFor("Delta");
      expect(element).toHaveFocus();
      return element;
    });
    expect(toggle).toHaveAttribute("aria-expanded", "true");
    expect(screen.getByText("Gamma")).toBeVisible();
    expect(toggleFor("Beta")).toHaveAttribute("aria-expanded", "false");
    expect(scrollIntoView).toHaveBeenCalledTimes(1);
    expect(scrollIntoView.mock.contexts[0]).toBe(toggle);
  });

  it("focuses the row itself when the named entry is not expandable", async () => {
    installFetchStub({ routingHistory: [newerFailover, clean] });
    renderApp("/history?entry=h-clean");

    await waitFor(() =>
      expect(screen.getByText("served by Alpha · gpt-x").closest("li")).toHaveFocus(),
    );
    expect(scrollIntoView).toHaveBeenCalledTimes(1);
  });

  it("ignores an unknown entry id silently", async () => {
    installFetchStub({ routingHistory: [newerFailover, olderFailover] });
    renderApp("/history?entry=does-not-exist");

    await screen.findByText("served by Beta · gpt-x");
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { expanded: true })).not.toBeInTheDocument();
    expect(scrollIntoView).not.toHaveBeenCalled();
  });

  it("does not move focus again after a Refresh", async () => {
    const user = userEvent.setup();
    installFetchStub({ routingHistory: [newerFailover, olderFailover] });
    renderApp("/history?entry=h-old");

    await waitFor(() => expect(toggleFor("Delta")).toHaveFocus());
    await user.click(screen.getByRole("button", { name: "Refresh" }));

    await screen.findByText("served by Delta · gpt-x");
    expect(toggleFor("Delta")).not.toHaveFocus();
    expect(scrollIntoView).toHaveBeenCalledTimes(1);
  });
});
