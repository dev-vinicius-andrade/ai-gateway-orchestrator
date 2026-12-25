import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";

import { ApiError, apiClient } from "../../api/client";
import type { GatewayConfiguration } from "../../api/types";
import { DashboardPage } from "../../pages/DashboardPage";
import { orderByPriority, summarize } from "./useDashboard";

vi.mock("../../api/client", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../../api/client")>()),
  apiClient: {
    listGatewayConfigurations: vi.fn(),
    getGatewayRoutingStatus: vi.fn(),
  },
}));

const listGatewayConfigurations = vi.mocked(apiClient.listGatewayConfigurations);
const getGatewayRoutingStatus = vi.mocked(apiClient.getGatewayRoutingStatus);

function config(overrides: Partial<GatewayConfiguration> = {}): GatewayConfiguration {
  return {
    id: "gw-1",
    name: "Gateway 1",
    providerType: "anthropic-subscription",
    priority: 1,
    modelId: "claude-fable-5-2",
    fallbackModelIds: [],
    modelMappings: [],
    effortLevel: "medium",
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

function renderDashboard() {
  return render(
    <MemoryRouter initialEntries={["/"]}>
      <Routes>
        <Route path="/" element={<DashboardPage />} />
        <Route path="/gateways/new" element={<div>new gateway page</div>} />
      </Routes>
    </MemoryRouter>,
  );
}

function tileFor(label: string) {
  return screen.getByText(label).closest(".dashboard-tile") as HTMLElement;
}

beforeEach(() => {
  listGatewayConfigurations.mockReset();
  getGatewayRoutingStatus.mockReset();
  getGatewayRoutingStatus.mockResolvedValue({
    gatewayId: "gw-1",
    providerType: "anthropic-subscription",
    status: "unknown",
    checkedAt: null,
    detail: null,
  });
});

describe("WP-4 tester: duplicate priorities everywhere", () => {
  it("breaks updatedAt ties, then falls back to id when updatedAt also ties", () => {
    const input = [
      config({ id: "z", priority: 1, updatedAt: "2026-02-01T00:00:00Z" }),
      config({ id: "a", priority: 1, updatedAt: "2026-02-01T00:00:00Z" }),
      config({ id: "m", priority: 1, updatedAt: "2026-01-01T00:00:00Z" }),
    ];
    const snapshot = [...input];
    // Same priority AND same updatedAt: the id tie-break makes the order
    // identical regardless of the server's return order.
    const expected = ["m", "a", "z"];
    expect(orderByPriority(input).map((c) => c.id)).toEqual(expected);
    expect(
      orderByPriority([...input].reverse()).map((c) => c.id),
    ).toEqual(expected);
    expect(input).toEqual(snapshot);
  });

  it("keeps the tile and the first card in agreement for tied priorities", () => {
    const configs = [
      config({ id: "z", name: "Zed", priority: 1, updatedAt: "2026-02-01T00:00:00Z" }),
      config({ id: "a", name: "Aye", priority: 1, updatedAt: "2026-02-01T00:00:00Z" }),
      config({ id: "m", name: "Emm", priority: 1, updatedAt: "2026-01-01T00:00:00Z" }),
    ];
    // Tile and cards share one ordering: both name "m" (earliest updatedAt),
    // whichever order the server returns.
    expect(summarize(configs).highestPriority?.id).toBe("m");
    expect(summarize([...configs].reverse()).highestPriority?.id).toBe("m");
    expect(orderByPriority(configs)[0].id).toBe("m");
  });

  it("renders 30 tied-priority rows in a deterministic order on the page", async () => {
    const rows = Array.from({ length: 30 }, (_, i) =>
      config({
        id: `gw-${String(i).padStart(2, "0")}`,
        name: `Gateway ${i}`,
        priority: 1,
      }),
    );
    listGatewayConfigurations.mockResolvedValue(rows);
    renderDashboard();

    const list = await screen.findByRole("list", { name: "Dashboard" });
    expect(list.children).toHaveLength(30);
    const expected = [...rows].sort(
      (x, y) =>
        x.priority - y.priority || x.updatedAt.localeCompare(y.updatedAt),
    );
    Array.from(list.children).forEach((row, index) => {
      expect(
        within(row as HTMLElement).getByText(expected[index].name),
      ).toBeInTheDocument();
    });
    expect(tileFor("Gateways")).toHaveTextContent("30");
  });
});

describe("WP-4 tester: routing status contract (live endpoint)", () => {
  it("marks every card with the probed Reachable badge on the page", async () => {
    getGatewayRoutingStatus.mockImplementation((id: string) =>
      Promise.resolve({
        gatewayId: id,
        providerType: "anthropic-subscription",
        status: "reachable",
        checkedAt: "2026-06-01T12:00:00Z",
        detail: null,
      }),
    );
    listGatewayConfigurations.mockResolvedValue([
      config({ id: "a", name: "Alpha" }),
      config({ id: "b", name: "Bravo", priority: 2, ultraMode: true }),
    ]);
    renderDashboard();

    const list = await screen.findByRole("list", { name: "Dashboard" });
    // The list renders before the probes settle; wait for the probed badges.
    expect(await within(list).findAllByText("Reachable")).toHaveLength(2);
  });

  it("probes each gateway id once for its routing status", async () => {
    listGatewayConfigurations.mockResolvedValue([
      config({ id: "a", name: "Alpha" }),
      config({ id: "b", name: "Bravo", priority: 2 }),
    ]);
    renderDashboard();

    await screen.findByRole("list", { name: "Dashboard" });
    await waitFor(() =>
      expect(getGatewayRoutingStatus).toHaveBeenCalledTimes(2),
    );
    expect(getGatewayRoutingStatus).toHaveBeenCalledWith("a");
    expect(getGatewayRoutingStatus).toHaveBeenCalledWith("b");
  });
});

describe("WP-4 tester: network and malformed responses", () => {
  it("shows a recoverable error state on a 500 ApiError response", async () => {
    listGatewayConfigurations.mockRejectedValue(new ApiError(500, { title: "Server Error" }));
    renderDashboard();

    expect(await screen.findByRole("alert")).toHaveTextContent("Server Error");
    expect(screen.getByRole("button", { name: "Retry" })).toBeInTheDocument();
  });

  it("shows the empty state when the server returns an empty list, with CTA to /gateways/new", async () => {
    listGatewayConfigurations.mockResolvedValue([]);
    const user = userEvent.setup();
    renderDashboard();

    expect(await screen.findByText("No gateways yet")).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Add a gateway" }));
    expect(screen.getByText("new gateway page")).toBeInTheDocument();
  });

  it("does not double-fetch while the first request is pending", async () => {
    listGatewayConfigurations.mockImplementation(
      () => new Promise<GatewayConfiguration[]>(() => {}),
    );
    renderDashboard();

    expect(await screen.findByRole("status")).toBeInTheDocument();
    expect(listGatewayConfigurations).toHaveBeenCalledTimes(1);
  });

  it("keeps working after repeated refresh clicks and shows fresh data", async () => {
    const user = userEvent.setup();
    listGatewayConfigurations.mockResolvedValueOnce([config({ id: "a", name: "Alpha", priority: 1 })]);
    listGatewayConfigurations.mockResolvedValue([
      config({ id: "b", name: "Bravo", priority: 1 }),
      config({ id: "a", name: "Alpha", priority: 2 }),
    ]);
    renderDashboard();
    await screen.findByRole("heading", { name: "Alpha" });

    listGatewayConfigurations.mockResolvedValueOnce([
      config({ id: "b", name: "Bravo", priority: 1 }),
      config({ id: "a", name: "Alpha", priority: 2 }),
    ]);
    await user.click(screen.getByRole("button", { name: "Refresh" }));
    await user.click(screen.getByRole("button", { name: "Refresh" }));

    expect(await screen.findByRole("heading", { name: "Bravo" })).toBeInTheDocument();
    expect(tileFor("Gateways")).toHaveTextContent("2");
  });
});
