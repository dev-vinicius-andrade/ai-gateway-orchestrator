import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";

import { ApiError, apiClient } from "../api/client";
import type { RoutingAttempt, RoutingHistoryEntry } from "../api/types";
import { emptyUsage } from "../testing/appHarness";
import { HistoryPage } from "./HistoryPage";

vi.mock("../api/client", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../api/client")>()),
  apiClient: { listRoutingHistory: vi.fn(), getUsage: vi.fn() },
}));

const listRoutingHistory = vi.mocked(apiClient.listRoutingHistory);

function attempt(overrides: Partial<RoutingAttempt> = {}): RoutingAttempt {
  return {
    order: 1,
    gatewayId: "gw-1",
    gatewayName: "Alpha",
    providerType: "anthropic-subscription",
    succeeded: true,
    failureMessage: null,
    modelId: null,
    ...overrides,
  };
}

function entry(overrides: Partial<RoutingHistoryEntry> = {}): RoutingHistoryEntry {
  return {
    id: "h-1",
    occurredAt: "2026-06-01T12:00:00Z",
    outcome: "succeeded",
    servedByGatewayId: "gw-1",
    servedByGatewayName: "Alpha",
    modelUsed: "claude-fable-5-2",
    tokensUsed: 120,
    inputTokens: null,
    cacheReadTokens: null,
    cacheWriteTokens: null,
    durationMs: 840,
    attempts: [attempt()],
    ...overrides,
  };
}

const cleanEntry = entry({ id: "clean", occurredAt: "2026-06-01T12:00:00Z" });

const failoverEntry = entry({
  id: "failover",
  occurredAt: "2026-06-01T13:00:00Z",
  servedByGatewayId: "gw-2",
  servedByGatewayName: "Bravo",
  modelUsed: "gpt-x",
  durationMs: 2300,
  attempts: [
    attempt({ succeeded: false, failureMessage: "429 Too Many Requests: rate limited" }),
    attempt({ order: 2, gatewayId: "gw-2", gatewayName: "Bravo", providerType: "api-key" }),
  ],
});

const longMessage = `upstream error ${"x".repeat(400)} end-of-message`;

const failedEntry = entry({
  id: "failed",
  occurredAt: "2026-06-01T14:00:00Z",
  outcome: "failed",
  servedByGatewayId: null,
  servedByGatewayName: null,
  modelUsed: null,
  tokensUsed: null,
  durationMs: 5000,
  attempts: [attempt({ succeeded: false, failureMessage: longMessage })],
});

function renderHistory() {
  return render(
    <MemoryRouter initialEntries={["/history"]}>
      <HistoryPage />
    </MemoryRouter>,
  );
}

function rows(): HTMLElement[] {
  return Array.from(screen.getByRole("list", { name: "History" }).children) as HTMLElement[];
}

function rowFor(occurredAt: string): HTMLElement {
  const time = document.querySelector(`time[datetime="${occurredAt}"]`);
  return time?.closest("li") as HTMLElement;
}

beforeEach(() => {
  listRoutingHistory.mockReset();
  vi.mocked(apiClient.getUsage).mockImplementation(async (days) => emptyUsage(days));
});

describe("HistoryPage states", () => {
  it("shows the spinner while loading and requests the newest 50 entries", async () => {
    listRoutingHistory.mockImplementation(() => new Promise<RoutingHistoryEntry[]>(() => {}));
    renderHistory();

    expect(screen.getByRole("heading", { name: "History" })).toBeInTheDocument();
    expect(await screen.findByRole("status")).toHaveTextContent("Loading");
    expect(listRoutingHistory).toHaveBeenCalledTimes(1);
    expect(listRoutingHistory).toHaveBeenCalledWith(50);
  });

  it("shows the empty state when no prompts were routed, and refreshes from it", async () => {
    const user = userEvent.setup();
    listRoutingHistory.mockResolvedValueOnce([]);
    listRoutingHistory.mockResolvedValueOnce([cleanEntry]);
    renderHistory();

    expect(await screen.findByText("No prompts routed yet")).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Refresh" }));
    expect(await screen.findByRole("list", { name: "History" })).toBeInTheDocument();
    expect(listRoutingHistory).toHaveBeenCalledTimes(2);
  });

  it("shows the error state and recovers on retry", async () => {
    const user = userEvent.setup();
    listRoutingHistory.mockRejectedValueOnce(
      new ApiError(500, { title: "Server Error", detail: "History store unavailable" }),
    );
    listRoutingHistory.mockResolvedValueOnce([cleanEntry]);
    renderHistory();

    expect(await screen.findByRole("alert")).toHaveTextContent("History store unavailable");
    await user.click(screen.getByRole("button", { name: "Retry" }));
    expect(await screen.findByRole("list", { name: "History" })).toBeInTheDocument();
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });

  it("shows in-flight feedback on refresh, then the fresh data", async () => {
    const user = userEvent.setup();
    listRoutingHistory.mockResolvedValueOnce([cleanEntry]);
    let resolveRefresh: (value: RoutingHistoryEntry[]) => void = () => {};
    listRoutingHistory.mockImplementationOnce(
      () => new Promise((resolve) => (resolveRefresh = resolve)),
    );
    renderHistory();
    await screen.findByRole("list", { name: "History" });

    await user.click(screen.getByRole("button", { name: "Refresh" }));
    expect(screen.getByRole("status")).toHaveTextContent("Loading");

    resolveRefresh([failedEntry, cleanEntry]);
    expect(await screen.findByText("all gateways failed")).toBeInTheDocument();
    expect(screen.queryByRole("status")).not.toBeInTheDocument();
  });
});

describe("HistoryPage list", () => {
  it("renders newest first even when the payload arrives unordered", async () => {
    listRoutingHistory.mockResolvedValue([cleanEntry, failedEntry, failoverEntry]);
    renderHistory();

    await screen.findByRole("list", { name: "History" });
    const times = rows().map((row) => row.querySelector("time")?.getAttribute("datetime"));
    expect(times).toEqual([
      failedEntry.occurredAt,
      failoverEntry.occurredAt,
      cleanEntry.occurredAt,
    ]);
  });

  it("renders a clean success as a non-expandable Succeeded row", async () => {
    listRoutingHistory.mockResolvedValue([cleanEntry]);
    renderHistory();

    await screen.findByRole("list", { name: "History" });
    const row = rowFor(cleanEntry.occurredAt);
    expect(within(row).getByText("Succeeded")).toHaveClass("status-badge--ok");
    expect(row).toHaveTextContent("served by Alpha · claude-fable-5-2");
    expect(row).toHaveTextContent("1 attempt");
    expect(row).toHaveTextContent("840 ms");
    expect(within(row).queryByRole("button")).not.toBeInTheDocument();
  });

  it("marks a success after a failed attempt as a warning-tone Failover", async () => {
    listRoutingHistory.mockResolvedValue([failoverEntry]);
    renderHistory();

    await screen.findByRole("list", { name: "History" });
    const row = rowFor(failoverEntry.occurredAt);
    expect(within(row).getByText("Failover")).toHaveClass("status-badge--warn");
    expect(within(row).queryByText("Succeeded")).not.toBeInTheDocument();
    expect(row).toHaveTextContent("served by Bravo · gpt-x");
    expect(row).toHaveTextContent("2 attempts");
    expect(row).toHaveTextContent("2300 ms");
  });

  it("shows the model each attempt used next to its gateway", async () => {
    const user = userEvent.setup();
    const modelFallbackEntry = entry({
      id: "model-fallback",
      modelUsed: "model-b",
      attempts: [
        attempt({ succeeded: false, failureMessage: "HTTP 404: unknown model", modelId: "model-a" }),
        attempt({ order: 2, modelId: "model-b" }),
        attempt({ order: 3, gatewayId: "gw-3", gatewayName: "Charlie", succeeded: false, modelId: null }),
      ],
    });
    listRoutingHistory.mockResolvedValue([modelFallbackEntry]);
    renderHistory();

    await screen.findByRole("list", { name: "History" });
    const row = rowFor(modelFallbackEntry.occurredAt);
    await user.click(within(row).getByRole("button", { expanded: false }));

    const attempts = within(screen.getByRole("list", { name: "Attempts in the order tried" })).getAllByRole("listitem");
    expect(attempts[0]).toHaveTextContent("Alpha · model-a");
    expect(attempts[1]).toHaveTextContent("Alpha · model-b");
    expect(attempts[2]).toHaveTextContent("Charlie");
    expect(attempts[2]).not.toHaveTextContent("·");
  });

  it("renders a failed entry with the error tone and all gateways failed", async () => {
    listRoutingHistory.mockResolvedValue([failedEntry]);
    renderHistory();

    await screen.findByRole("list", { name: "History" });
    const row = rowFor(failedEntry.occurredAt);
    expect(within(row).getAllByText("Failed")[0]).toHaveClass("status-badge--error");
    expect(row).toHaveTextContent("all gateways failed");
    expect(within(row).getByRole("button", { expanded: false })).toBeInTheDocument();
  });

  it("omits the model when the served entry has none", async () => {
    listRoutingHistory.mockResolvedValue([entry({ modelUsed: null })]);
    renderHistory();

    await screen.findByRole("list", { name: "History" });
    expect(screen.getByText("served by Alpha")).toBeInTheDocument();
  });
});

describe("HistoryPage attempt details", () => {
  it("expands and collapses a failover row with aria-expanded and ordered attempts", async () => {
    const user = userEvent.setup();
    listRoutingHistory.mockResolvedValue([
      {
        ...failoverEntry,
        // Arrives out of order; the detail must show them in the order tried.
        attempts: [...failoverEntry.attempts].reverse(),
      },
    ]);
    renderHistory();

    await screen.findByRole("list", { name: "History" });
    const toggle = screen.getByRole("button", { expanded: false });
    const detail = document.getElementById(toggle.getAttribute("aria-controls") ?? "");
    expect(detail).not.toBeNull();
    expect(detail).not.toBeVisible();

    await user.click(toggle);
    expect(toggle).toHaveAttribute("aria-expanded", "true");
    expect(detail).toBeVisible();

    const attempts = within(
      screen.getByRole("list", { name: "Attempts in the order tried" }),
    ).getAllByRole("listitem");
    expect(attempts).toHaveLength(2);
    expect(attempts[0]).toHaveTextContent("1");
    expect(attempts[0]).toHaveTextContent("Alpha");
    expect(attempts[0]).toHaveTextContent("anthropic-subscription");
    expect(within(attempts[0]).getByText("failed")).toHaveClass("status-badge--error");
    expect(within(attempts[0]).getByText("429 Too Many Requests: rate limited")).toHaveClass(
      "history-attempt__message",
    );
    expect(attempts[1]).toHaveTextContent("Bravo");
    expect(attempts[1]).toHaveTextContent("api-key");
    expect(within(attempts[1]).getByText("ok")).toHaveClass("status-badge--ok");

    await user.click(toggle);
    expect(toggle).toHaveAttribute("aria-expanded", "false");
    expect(detail).not.toBeVisible();
  });

  it("toggles from the keyboard", async () => {
    const user = userEvent.setup();
    listRoutingHistory.mockResolvedValue([failedEntry]);
    renderHistory();

    await screen.findByRole("list", { name: "History" });
    const toggle = screen.getByRole("button", { expanded: false });
    // Refresh is first in tab order, then the three usage periods; the row toggle follows.
    for (let stop = 0; stop < 5; stop += 1) await user.tab();
    expect(toggle).toHaveFocus();
    await user.keyboard("{Enter}");
    expect(toggle).toHaveAttribute("aria-expanded", "true");
    await user.keyboard(" ");
    expect(toggle).toHaveAttribute("aria-expanded", "false");
  });

  it("shows the full failure message, untruncated", async () => {
    const user = userEvent.setup();
    listRoutingHistory.mockResolvedValue([failedEntry]);
    renderHistory();

    await screen.findByRole("list", { name: "History" });
    await user.click(screen.getByRole("button", { expanded: false }));
    expect(screen.getByText(longMessage)).toBeVisible();
  });
});
