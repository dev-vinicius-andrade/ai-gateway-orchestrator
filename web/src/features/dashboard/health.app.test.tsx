import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";

import type { GatewayConfiguration, GatewayHealth, RelayEvent } from "../../api/types";
import { formatClock } from "../sessions/time";
import { HEALTH_UP, installFetchStub, jsonResponse, renderApp } from "../../testing/appHarness";

function config(id: string, priority: number, overrides: Partial<GatewayConfiguration> = {}): GatewayConfiguration {
  return {
    id,
    name: id,
    providerType: "anthropic-api-key",
    priority,
    modelId: "model-a",
    fallbackModelIds: [],
    modelMappings: [],
    effortLevel: "high",
    ultraMode: false,
    enabled: true,
    providerTypeEnabled: true,
    credentialKeys: [],
    baseUrl: null,
    createdAt: "2026-01-01T00:00:00Z",
    updatedAt: "2026-01-01T00:00:00Z",
    ...overrides,
  };
}

const DOWN_UNTIL = "2026-06-01T14:05:00Z";

const DOWN: GatewayHealth = {
  state: "down",
  downUntil: DOWN_UNTIL,
  consecutiveFailures: 0,
  tripCount: 2,
  lastFailureAt: "2026-06-01T14:00:00Z",
  lastFailureReason: "HTTP 529: overloaded",
  lastSuccessAt: null,
};

const TRIAL: GatewayHealth = { ...HEALTH_UP, state: "trial", tripCount: 1, lastFailureReason: "timeout" };
const STREAK: GatewayHealth = { ...HEALTH_UP, consecutiveFailures: 4, lastFailureReason: "HTTP 502: bad gateway" };

function cardOf(name: string): HTMLElement {
  return screen.getByRole("heading", { name }).closest("li") as HTMLElement;
}

function event(id: string, overrides: Partial<RelayEvent> = {}): RelayEvent {
  return {
    id,
    requestId: "req-1",
    sessionKey: "6f1c2a9e-aaaa-bbbb-cccc-dddddddddddd",
    occurredAt: "2026-06-01T12:00:00Z",
    kind: "request-completed",
    gatewayId: "alpha",
    gatewayName: "alpha",
    detail: null,
    model: null,
    inputTokens: null,
    outputTokens: null,
    promptPreview: null,
    ...overrides,
  };
}

afterEach(() => {
  vi.unstubAllGlobals();
});

describe("dashboard: gateway health (App with fake backend)", () => {
  it("shows down with time and trip, trial, failure streak, and nothing for a healthy gateway", async () => {
    installFetchStub({
      initialConfigs: [config("down", 1), config("trial", 2), config("streak", 3), config("fine", 4)],
      gatewayHealth: { down: DOWN, trial: TRIAL, streak: STREAK },
    });
    renderApp("/");
    await screen.findByRole("heading", { name: "down" });

    const down = cardOf("down");
    expect(within(down).getByText("Down", { selector: ".dashboard-health *" })).toBeInTheDocument();
    expect(
      within(down).getByText(`Down until ${formatClock(DOWN_UNTIL, { seconds: false })} (trip 2/3)`),
    ).toBeInTheDocument();
    expect(down).toHaveTextContent("Last failure: HTTP 529: overloaded");
    expect(within(down).getByRole("button", { name: "Bring back now: down" })).toBeEnabled();

    const trial = cardOf("trial");
    expect(within(trial).getByText("Trial")).toBeInTheDocument();
    expect(trial).toHaveTextContent("the next failure marks it down again");
    expect(within(trial).queryByRole("button", { name: /Bring back now/ })).not.toBeInTheDocument();

    const streak = cardOf("streak");
    expect(streak).toHaveTextContent("4 failures in a row");
    expect(streak).toHaveTextContent("HTTP 502: bad gateway");

    expect(cardOf("fine").querySelector(".dashboard-health")).toBeNull();
  });

  it("shows the down status from the probe with its detail", async () => {
    installFetchStub({
      initialConfigs: [config("down", 1)],
      gatewayHealth: { down: DOWN },
      routingStatuses: {
        down: {
          gatewayId: "down",
          providerType: "anthropic-api-key",
          status: "down",
          checkedAt: null,
          detail: "marked down until 14:05:00 UTC after 10 failures: HTTP 529",
        },
      },
    });
    renderApp("/");
    const card = await screen.findByRole("heading", { name: "down" }).then(() => cardOf("down"));
    const badge = await within(card).findByText("Down", { selector: ".dashboard-card__status *" });
    expect(badge).toHaveClass("status-badge--error");
    expect(card).toHaveTextContent("marked down until 14:05:00 UTC after 10 failures: HTTP 529");
  });

  it("brings a down gateway back now and refreshes the dashboard", async () => {
    const stub = installFetchStub({ initialConfigs: [config("down", 1)], gatewayHealth: { down: DOWN } });
    renderApp("/");
    await screen.findByRole("heading", { name: "down" });
    await userEvent.click(within(cardOf("down")).getByRole("button", { name: "Bring back now: down" }));

    await waitFor(() => expect(stub.requests("POST", "/api/gateway-configurations/down/health/reset")).toHaveLength(1));
    const listCalls = () => stub.log.filter((entry) => entry.method === "GET" && entry.url === "/api/gateway-configurations");
    await waitFor(() => expect(listCalls()).toHaveLength(2));
    await waitFor(() => expect(cardOf("down").querySelector(".dashboard-health")).toBeNull());
  });

  it("disables the button while pending and shows the server's error", async () => {
    let release: (response: Response) => void = () => {};
    installFetchStub({ initialConfigs: [config("down", 1)], gatewayHealth: { down: DOWN } });
    const original = globalThis.fetch;
    vi.stubGlobal(
      "fetch",
      vi.fn((input: RequestInfo | URL, init?: RequestInit) =>
        String(input).endsWith("/health/reset")
          ? new Promise<Response>((resolve) => (release = resolve))
          : original(input, init),
      ),
    );
    renderApp("/");
    await screen.findByRole("heading", { name: "down" });
    await userEvent.click(within(cardOf("down")).getByRole("button", { name: "Bring back now: down" }));

    const pending = within(cardOf("down")).getByRole("button", { name: "Bringing back…: down" });
    expect(pending).toBeDisabled();

    release(jsonResponse(404, { status: 404, title: "Not Found", detail: "Gateway down not found" }));
    expect(await within(cardOf("down")).findByRole("alert")).toHaveTextContent("Gateway down not found");
    expect(within(cardOf("down")).getByRole("button", { name: "Bring back now: down" })).toBeEnabled();
  });
});

describe("dashboard: recent activity", () => {
  it("lists the latest events, newest first, linking to their session", async () => {
    installFetchStub({
      initialConfigs: [config("alpha", 1)],
      recentEvents: [
        event("e1", { occurredAt: "2026-06-01T12:00:00Z", kind: "attempt-failed", detail: "HTTP 529" }),
        event("e2", { occurredAt: "2026-06-01T12:00:05Z", kind: "gateway-down", detail: "10 failures" }),
      ],
    });
    const { router } = renderApp("/");
    const panel = await screen.findByRole("region", { name: "Recent activity" });
    const items = await within(panel).findAllByRole("listitem");
    expect(items.map((item) => item.querySelector(".status-badge")?.textContent)).toEqual([
      "Gateway down",
      "Attempt failed",
    ]);
    expect(items[0]).toHaveTextContent("10 failures");

    await userEvent.click(within(items[0]).getByRole("link", { name: "Open session 6f1c2a9e-aaaa-bbbb-cccc-dddddddddddd" }));
    expect(router.state.location.pathname).toBe("/sessions/6f1c2a9e-aaaa-bbbb-cccc-dddddddddddd");
  });

  it("asks for 10 events and says when there is nothing yet", async () => {
    const stub = installFetchStub({ initialConfigs: [config("alpha", 1)] });
    renderApp("/");
    const panel = await screen.findByRole("region", { name: "Recent activity" });
    expect(await within(panel).findByText("No relay activity yet.")).toBeInTheDocument();
    expect(stub.requests("GET", "/api/events/recent")[0].url).toBe("/api/events/recent?limit=10");
  });

  it("says when activity is unavailable without raising an alert", async () => {
    installFetchStub({
      initialConfigs: [config("alpha", 1)],
      recentEvents: () => jsonResponse(500, { status: 500, title: "Error" }),
    });
    renderApp("/");
    const panel = await screen.findByRole("region", { name: "Recent activity" });
    expect(await within(panel).findByText("Recent activity is unavailable right now.")).toBeInTheDocument();
    expect(within(panel).queryByRole("alert")).not.toBeInTheDocument();
  });
});

describe("gateways page: parked gateway", () => {
  it("notes a gateway switched off by the breaker when its latest event is gateway-parked", async () => {
    installFetchStub({
      initialConfigs: [config("parked", 1, { enabled: false }), config("manual", 2, { enabled: false })],
      recentEvents: [
        event("p1", { gatewayId: "parked", kind: "gateway-down", occurredAt: "2026-06-01T11:00:00Z" }),
        event("p2", { gatewayId: "parked", kind: "gateway-parked", occurredAt: "2026-06-01T12:00:00Z" }),
        event("m1", { gatewayId: "manual", kind: "gateway-parked", occurredAt: "2026-06-01T10:00:00Z" }),
        event("m2", { gatewayId: "manual", kind: "gateway-up", occurredAt: "2026-06-01T11:00:00Z" }),
      ],
    });
    renderApp("/gateways");
    const parkedRow = (await screen.findByRole("link", { name: "parked" })).closest("li") as HTMLElement;
    await waitFor(() =>
      expect(parkedRow).toHaveTextContent("Switched off after being marked down 3 times"),
    );
    const manualRow = screen.getByRole("link", { name: "manual" }).closest("li") as HTMLElement;
    expect(manualRow).not.toHaveTextContent("Switched off after being marked down 3 times");
  });
});
