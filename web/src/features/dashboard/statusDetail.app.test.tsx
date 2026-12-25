import { screen, within } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";

import type { GatewayConfiguration } from "../../api/types";
import { installFetchStub, renderApp } from "../../testing/appHarness";

function config(id: string, priority: number): GatewayConfiguration {
  return {
    id,
    name: id,
    providerType: "anthropic-subscription",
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
  };
}

function status(id: string, value: string, detail?: string | null) {
  return {
    gatewayId: id,
    providerType: "anthropic-subscription",
    status: value,
    checkedAt: "2026-06-01T12:00:00Z",
    ...(detail === undefined ? {} : { detail }),
  };
}

function cardOf(name: string): HTMLElement {
  return screen.getByRole("heading", { name }).closest("li") as HTMLElement;
}

afterEach(() => {
  vi.unstubAllGlobals();
});

describe("dashboard: routing status detail (App with fake backend)", () => {
  it("shows the reason under non-reachable badges and nothing for reachable or legacy payloads", async () => {
    installFetchStub({
      initialConfigs: [
        config("down", 1),
        config("odd", 2),
        config("up", 3),
        config("legacy", 4),
      ],
      routingStatuses: {
        down: status("down", "unreachable", "HTTP 401: credentials rejected"),
        odd: status("odd", "unknown", "timed out"),
        up: status("up", "reachable", null),
        // Older backend: no `detail` field at all.
        legacy: status("legacy", "unreachable"),
      },
    });
    renderApp("/");

    await screen.findByRole("list", { name: "Dashboard" });

    const down = cardOf("down");
    expect(await within(down).findByText("Unreachable")).toBeInTheDocument();
    expect(within(down).getByText("HTTP 401: credentials rejected")).toHaveClass(
      "dashboard-card__status-detail",
    );

    const odd = cardOf("odd");
    expect(await within(odd).findByText("Unknown")).toBeInTheDocument();
    expect(within(odd).getByText("timed out")).toBeInTheDocument();

    const up = cardOf("up");
    expect(await within(up).findByText("Reachable")).toBeInTheDocument();
    expect(up.querySelector(".dashboard-card__status-detail")).toBeNull();

    const legacy = cardOf("legacy");
    expect(await within(legacy).findByText("Unreachable")).toBeInTheDocument();
    expect(legacy.querySelector(".dashboard-card__status-detail")).toBeNull();
  });
});
