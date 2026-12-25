import { act, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";

import type { GatewayUsage, RoutingAttempt, RoutingHistoryEntry, UsageReport, UsageTotals } from "../../api/types";
import { emptyUsage, installFetchStub, jsonResponse, renderApp } from "../../testing/appHarness";

function totals(requests: number, input: number, read: number, write: number, output: number): UsageTotals {
  return { requests, inputTokens: input, cacheReadTokens: read, cacheWriteTokens: write, outputTokens: output };
}

const oneModel: GatewayUsage = {
  gatewayId: "gw-1",
  gatewayName: "8token",
  ...totals(12, 1000, 5000, 200, 900),
  models: [{ modelId: "claude-opus-5-5", ...totals(12, 1000, 5000, 200, 900) }],
};

const twoModels: GatewayUsage = {
  gatewayId: "gw-2",
  gatewayName: "Backup",
  ...totals(3, 2500, 0, 0, 1234567),
  models: [
    { modelId: "model-a", ...totals(2, 2000, 0, 0, 1234000) },
    { modelId: "model-b", ...totals(1, 500, 0, 0, 567) },
  ],
};

function report(days: number, gateways: GatewayUsage[]): UsageReport {
  return { ...emptyUsage(days), gateways };
}

function attempt(order: number, succeeded: boolean): RoutingAttempt {
  return {
    order,
    gatewayId: `gw-${order}`,
    gatewayName: `Gateway ${order}`,
    providerType: "api-key",
    succeeded,
    failureMessage: succeeded ? null : "HTTP 529",
    modelId: null,
  };
}

const failover: RoutingHistoryEntry = {
  id: "h-1",
  occurredAt: "2026-06-01T12:00:00Z",
  outcome: "succeeded",
  servedByGatewayId: "gw-2",
  servedByGatewayName: "Gateway 2",
  modelUsed: "model-a",
  tokensUsed: 900,
  inputTokens: 1000,
  cacheReadTokens: 5000,
  cacheWriteTokens: 200,
  durationMs: 100,
  attempts: [attempt(1, false), attempt(2, true)],
};

/** Counts as the component prints them, whatever the machine's locale. */
const n = (count: number) => count.toLocaleString();

const section = () => screen.getByRole("region", { name: "Usage by gateway" });
const findTable = () => screen.findByRole("table", { name: "Usage by gateway" });
const period = (name: string) => within(section()).getByRole("button", { name });

function cellTexts(table: HTMLElement): (string | null)[][] {
  return within(table)
    .getAllByRole("row")
    .map((row) => Array.from(row.children).map((cell) => cell.textContent));
}

/** Holds every usage request open until the test answers it, by period. */
function heldUsage() {
  const pending = new Map<number, (response: Response) => void>();
  const usage = (days: number) => new Promise<Response>((resolve) => pending.set(days, resolve));
  const answer = async (days: number, response: Response) => {
    await waitFor(() => expect(pending.has(days)).toBe(true));
    await act(async () => pending.get(days)?.(response));
  };
  return { usage, answer };
}

afterEach(() => {
  vi.unstubAllGlobals();
});

describe("Usage by gateway table", () => {
  it("shows the last 7 days with the only model under the gateway name and no total", async () => {
    const stub = installFetchStub({ usage: report(7, [oneModel]) });
    renderApp("/history");

    expect(cellTexts(await findTable())).toEqual([
      ["Gateway", "Requests", "Input", "Cache read", "Cache write", "Output"],
      ["8token claude-opus-5-5", n(12), n(1000), n(5000), n(200), n(900)],
    ]);
    expect(screen.getByText("Days are counted in UTC.")).toBeInTheDocument();
    expect(period("7 days")).toHaveAttribute("aria-pressed", "true");
    expect(period("Today")).toHaveAttribute("aria-pressed", "false");
    expect(stub.requests("GET", "/api/usage").map((request) => request.url)).toEqual(["/api/usage?days=7"]);
  });

  it("lists several models as sub-rows and totals the gateways once", async () => {
    installFetchStub({ usage: report(7, [oneModel, twoModels]) });
    renderApp("/history");

    expect(cellTexts(await findTable()).slice(1)).toEqual([
      ["8token claude-opus-5-5", n(12), n(1000), n(5000), n(200), n(900)],
      ["Backup", n(3), n(2500), n(0), n(0), n(1234567)],
      ["model-a", n(2), n(2000), n(0), n(0), n(1234000)],
      ["model-b", n(1), n(500), n(0), n(0), n(567)],
      ["Total", n(15), n(3500), n(5000), n(200), n(1235467)],
    ]);
  });
});

describe("Usage period", () => {
  it("keeps the old rows while the new period loads", async () => {
    const user = userEvent.setup();
    const { usage, answer } = heldUsage();
    installFetchStub({ usage });
    renderApp("/history");
    await answer(7, jsonResponse(200, report(7, [oneModel])));

    await user.click(period("30 days"));
    expect(period("30 days")).toHaveAttribute("aria-pressed", "true");
    expect(within(section()).getByText("8token")).toBeInTheDocument();
    expect(within(section()).queryByRole("status")).not.toBeInTheDocument();

    await answer(30, jsonResponse(200, report(30, [twoModels])));
    expect(within(section()).getByText("Backup")).toBeInTheDocument();
    expect(within(section()).queryByText("8token")).not.toBeInTheDocument();
  });

  it("ignores an answer for a period that is no longer selected", async () => {
    const user = userEvent.setup();
    const { usage, answer } = heldUsage();
    installFetchStub({ usage });
    renderApp("/history");
    await answer(7, jsonResponse(200, report(7, [])));

    await user.click(period("30 days"));
    await user.click(period("Today"));
    await answer(1, jsonResponse(200, report(1, [oneModel])));
    await answer(30, jsonResponse(200, report(30, [twoModels])));

    expect(within(section()).getByText("8token")).toBeInTheDocument();
    expect(within(section()).queryByText("Backup")).not.toBeInTheDocument();
  });

  it("does not claim the new period is empty before its answer arrives", async () => {
    const user = userEvent.setup();
    const { usage, answer } = heldUsage();
    installFetchStub({ usage });
    renderApp("/history");
    await answer(7, jsonResponse(200, report(7, [])));
    expect(within(section()).getByText("No usage recorded in this period.")).toBeInTheDocument();

    await user.click(period("30 days"));
    expect(within(section()).queryByText("No usage recorded in this period.")).not.toBeInTheDocument();
    expect(within(section()).getByRole("status")).toBeInTheDocument();
  });

  it("refreshes the selected period with the page's Refresh", async () => {
    const user = userEvent.setup();
    const stub = installFetchStub({ usage: (days) => jsonResponse(200, emptyUsage(days)), routingHistory: [failover] });
    renderApp("/history");
    await user.click(await screen.findByRole("button", { name: "Today" }));
    await user.click(await screen.findByRole("button", { name: "Refresh" }));

    await waitFor(() =>
      expect(stub.requests("GET", "/api/usage").map((request) => request.url)).toEqual([
        "/api/usage?days=7",
        "/api/usage?days=1",
        "/api/usage?days=1",
      ]),
    );
    expect(stub.requests("GET", "/api/routing-history")).toHaveLength(2);
  });
});

describe("Usage and history are independent", () => {
  it("shows the history while usage is still loading", async () => {
    installFetchStub({ usage: heldUsage().usage, routingHistory: [failover] });
    renderApp("/history");

    expect(await screen.findByRole("list", { name: "History" })).toBeInTheDocument();
    expect(within(section()).getByRole("status")).toHaveTextContent("Loading");
  });

  it("offers a retry for a usage failure without reloading the history", async () => {
    const user = userEvent.setup();
    let failing = true;
    const stub = installFetchStub({
      usage: (days) =>
        failing
          ? jsonResponse(500, { status: 500, detail: "Usage store unavailable" })
          : jsonResponse(200, report(days, [oneModel])),
      routingHistory: [failover],
    });
    renderApp("/history");

    expect(await within(section()).findByRole("alert")).toHaveTextContent("Usage store unavailable");
    expect(await screen.findByRole("list", { name: "History" })).toBeInTheDocument();

    failing = false;
    await user.click(within(section()).getByRole("button", { name: "Retry" }));
    expect(await findTable()).toHaveTextContent("8token");
    expect(stub.requests("GET", "/api/routing-history")).toHaveLength(1);
  });

  it("shows usage when the history fails", async () => {
    installFetchStub({
      usage: report(7, [oneModel]),
      routingHistory: [{ id: "h-1" }] as unknown as RoutingHistoryEntry[],
    });
    renderApp("/history");

    expect(await findTable()).toHaveTextContent("8token");
    expect(await screen.findByRole("alert")).toHaveTextContent("GET /api/routing-history");
  });

  it("turns a malformed usage payload into the section's error", async () => {
    installFetchStub({ usage: { days: 7, gateways: [{ gatewayName: "8token" }] }, routingHistory: [failover] });
    renderApp("/history");

    expect(await within(section()).findByRole("alert")).toHaveTextContent("GET /api/usage");
    expect(await screen.findByRole("list", { name: "History" })).toBeInTheDocument();
  });
});

describe("Token line of an expanded history entry", () => {
  async function expand(entry: RoutingHistoryEntry) {
    const user = userEvent.setup();
    installFetchStub({ routingHistory: [entry] });
    renderApp("/history");
    await user.click(await screen.findByRole("button", { expanded: false }));
  }

  it("lists every recorded count", async () => {
    await expand(failover);
    expect(
      screen.getByText(`Input ${n(1000)} · Cache read ${n(5000)} · Cache write ${n(200)} · Output ${n(900)}`),
    ).toBeVisible();
  });

  it("leaves out null counts but keeps zero", async () => {
    await expand({ ...failover, cacheReadTokens: null, cacheWriteTokens: 0 });
    expect(screen.getByText(`Input ${n(1000)} · Cache write 0 · Output ${n(900)}`)).toBeVisible();
  });

  it("shows only the output for an old entry without the new fields", async () => {
    const { inputTokens: _i, cacheReadTokens: _r, cacheWriteTokens: _w, ...old } = failover;
    await expand(old as RoutingHistoryEntry);
    expect(screen.getByText(`Output ${n(900)}`)).toBeVisible();
  });

  it("shows no line when nothing was recorded", async () => {
    await expand({ ...failover, tokensUsed: null, inputTokens: null, cacheReadTokens: null, cacheWriteTokens: null });
    expect(screen.getByText("Gateway 1")).toBeVisible();
    expect(screen.queryByText(/Output|Input/, { selector: ".history-row__tokens" })).not.toBeInTheDocument();
  });
});
