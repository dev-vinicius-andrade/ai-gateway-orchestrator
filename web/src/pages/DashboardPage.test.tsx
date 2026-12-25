import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";

import { apiClient } from "../api/client";
import type {
  GatewayConfiguration,
  GatewayRoutingStatus,
} from "../api/types";
import { DashboardPage } from "./DashboardPage";

vi.mock("../api/client", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../api/client")>()),
  apiClient: {
    listGatewayConfigurations: vi.fn(),
    getGatewayRoutingStatus: vi.fn(),
  },
}));

const listGatewayConfigurations = vi.mocked(apiClient.listGatewayConfigurations);
const getGatewayRoutingStatus = vi.mocked(apiClient.getGatewayRoutingStatus);

function config(
  name: string,
  priority: number,
  ultraMode = false,
  updatedAt = "2026-01-01T00:00:00Z",
): GatewayConfiguration {
  return {
    id: name,
    name,
    providerType: "anthropic-subscription",
    priority,
    modelId: "test-model",
    fallbackModelIds: [],
    modelMappings: [],
    effortLevel: "medium",
    ultraMode,
    enabled: true,
    providerTypeEnabled: true,
    credentialKeys: [],
    baseUrl: null,
    createdAt: "2026-01-01T00:00:00Z",
    updatedAt,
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
  // Default: probe reports unknown, so every card keeps a neutral badge.
  getGatewayRoutingStatus.mockResolvedValue({
    gatewayId: "gw-1",
    providerType: "anthropic-subscription",
    status: "unknown",
    checkedAt: null,
    detail: null,
  });
});

describe("DashboardPage", () => {
  it("renders summary tiles and gateway cards ordered by priority", async () => {
    listGatewayConfigurations.mockResolvedValue([
      config("bravo", 2),
      config("charlie", 3, true, "2026-01-03T00:00:00Z"),
      config("alpha", 1, true),
    ]);

    renderDashboard();

    // Wait for ready-state content first: the loading-state h1 is replaced
    // once data arrives, so asserting it immediately can capture a detached
    // node before React swaps the tree.
    await screen.findByText("Gateways");
    expect(screen.getByRole("heading", { name: "Dashboard" })).toBeInTheDocument();
    expect(tileFor("Gateways")).toHaveTextContent("3");
    expect(tileFor("Highest priority")).toHaveTextContent("alpha");
    expect(tileFor("Highest priority")).toHaveTextContent("Priority 1");
    expect(tileFor("Ultra enabled")).toHaveTextContent("2");

    const list = screen.getByRole("list", { name: "Dashboard" });
    expect(
      within(list)
        .getAllByRole("heading")
        .map((heading) => heading.textContent),
    ).toEqual(["alpha", "bravo", "charlie"]);
    // Default status stub reports unknown -> neutral badge on every card
    // once the probes resolve.
    expect(await within(list).findAllByText("Unknown")).toHaveLength(3);
  });

  it("shows a spinner while loading", () => {
    listGatewayConfigurations.mockImplementation(
      () => new Promise<GatewayConfiguration[]>(() => {}),
    );

    renderDashboard();

    expect(screen.getByRole("status")).toBeInTheDocument();
  });

  it("shows the empty state and navigates to add a gateway", async () => {
    listGatewayConfigurations.mockResolvedValue([]);
    const user = userEvent.setup();

    renderDashboard();

    expect(await screen.findByText("No gateways yet")).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Add a gateway" }));
    expect(screen.getByText("new gateway page")).toBeInTheDocument();
  });

  it("shows the error state and recovers when retry succeeds", async () => {
    listGatewayConfigurations.mockRejectedValueOnce(new Error("network down"));
    listGatewayConfigurations.mockResolvedValueOnce([config("alpha", 1)]);
    const user = userEvent.setup();

    renderDashboard();

    expect(await screen.findByRole("alert")).toBeInTheDocument();
    expect(screen.getByText("network down")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Retry" })).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Retry" }));
    expect(await screen.findByRole("heading", { name: "alpha" })).toBeInTheDocument();
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });

  it("refetches on demand and updates tiles and cards", async () => {
    listGatewayConfigurations.mockResolvedValueOnce([config("alpha", 1)]);
    const user = userEvent.setup();

    renderDashboard();

    expect(await screen.findByRole("heading", { name: "alpha" })).toBeInTheDocument();
    expect(tileFor("Ultra enabled")).toHaveTextContent("0");

    listGatewayConfigurations.mockResolvedValueOnce([
      config("alpha", 1, true),
      config("bravo", 2),
    ]);
    await user.click(screen.getByRole("button", { name: "Refresh" }));

    expect(await screen.findByRole("heading", { name: "bravo" })).toBeInTheDocument();
    expect(tileFor("Gateways")).toHaveTextContent("2");
    expect(tileFor("Ultra enabled")).toHaveTextContent("1");
  });

  it("shows the reachable badge (positive tone) once the probe resolves", async () => {
    listGatewayConfigurations.mockResolvedValue([config("alpha", 1)]);
    getGatewayRoutingStatus.mockResolvedValue({
      gatewayId: "alpha",
      providerType: "anthropic-subscription",
      status: "reachable",
      checkedAt: "2026-06-01T12:00:00Z",
      detail: null,
    });

    renderDashboard();

    const list = await screen.findByRole("list", { name: "Dashboard" });
    // The list renders before the probe settles; wait for the probed badge.
    expect(await within(list).findByText("Reachable")).toHaveClass("status-badge--ok");
  });

  it("shows the unreachable badge (negative tone) when the probe reports a failure", async () => {
    listGatewayConfigurations.mockResolvedValue([config("alpha", 1)]);
    getGatewayRoutingStatus.mockResolvedValue({
      gatewayId: "alpha",
      providerType: "anthropic-subscription",
      status: "unreachable",
      checkedAt: "2026-06-01T12:00:00Z",
      detail: null,
    });

    renderDashboard();

    const list = await screen.findByRole("list", { name: "Dashboard" });
    // The list renders before the probe settles; wait for the probed badge.
    expect(await within(list).findByText("Unreachable")).toHaveClass("status-badge--error");
  });

  it.each([
    ["unreachable", "Unreachable", "HTTP 401: credentials rejected"],
    ["unknown", "Unknown", "no provider for type 'x'"],
  ] as const)(
    "shows the probe detail under the %s badge as mono secondary text",
    async (status, badgeText, detail) => {
      listGatewayConfigurations.mockResolvedValue([config("alpha", 1)]);
      getGatewayRoutingStatus.mockResolvedValue({
        gatewayId: "alpha",
        providerType: "anthropic-subscription",
        status,
        checkedAt: "2026-06-01T12:00:00Z",
        detail,
      });

      renderDashboard();

      const list = await screen.findByRole("list", { name: "Dashboard" });
      const badge = await within(list).findByText(badgeText);
      const detailLine = within(list).getByText(detail);
      expect(detailLine).toHaveClass("dashboard-card__status-detail");
      // Directly under the badge, inside the same status group.
      expect(badge.nextElementSibling).toBe(detailLine);
    },
  );

  it("shows no detail line for a reachable gateway", async () => {
    listGatewayConfigurations.mockResolvedValue([config("alpha", 1)]);
    getGatewayRoutingStatus.mockResolvedValue({
      gatewayId: "alpha",
      providerType: "anthropic-subscription",
      status: "reachable",
      checkedAt: "2026-06-01T12:00:00Z",
      detail: "should never render",
    });

    renderDashboard();

    const list = await screen.findByRole("list", { name: "Dashboard" });
    await within(list).findByText("Reachable");
    expect(within(list).queryByText("should never render")).not.toBeInTheDocument();
    expect(list.querySelector(".dashboard-card__status-detail")).toBeNull();
  });

  it("shows no detail line when the probe carries no detail", async () => {
    listGatewayConfigurations.mockResolvedValue([config("alpha", 1)]);
    getGatewayRoutingStatus.mockResolvedValue({
      gatewayId: "alpha",
      providerType: "anthropic-subscription",
      status: "unreachable",
      checkedAt: "2026-06-01T12:00:00Z",
      detail: null,
    });

    renderDashboard();

    const list = await screen.findByRole("list", { name: "Dashboard" });
    await within(list).findByText("Unreachable");
    expect(list.querySelector(".dashboard-card__status-detail")).toBeNull();
  });

  it("keeps a Checking… placeholder while the probe request is in flight", async () => {
    listGatewayConfigurations.mockResolvedValue([config("alpha", 1)]);
    getGatewayRoutingStatus.mockImplementation(
      () => new Promise<GatewayRoutingStatus>(() => {}),
    );

    renderDashboard();

    const list = await screen.findByRole("list", { name: "Dashboard" });
    expect(within(list).getByText("Checking…")).toHaveClass("status-badge--neutral");
    expect(within(list).queryByText("Unknown")).not.toBeInTheDocument();
  });
});
