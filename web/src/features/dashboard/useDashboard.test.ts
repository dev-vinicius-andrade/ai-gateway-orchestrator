import { renderHook, waitFor } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";

import { apiClient } from "../../api/client";
import type {
  GatewayConfiguration,
  GatewayRoutingStatus,
  RoutingStatus,
} from "../../api/types";
import {
  FALLBACK_STATUS,
  orderByPriority,
  summarize,
  useRoutingStatus,
} from "./useDashboard";

vi.mock("../../api/client", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../../api/client")>()),
  apiClient: { getGatewayRoutingStatus: vi.fn() },
}));

const getGatewayRoutingStatus = vi.mocked(apiClient.getGatewayRoutingStatus);

function config(name: string, priority: number, ultraMode = false, updatedAt = "2026-01-01T00:00:00Z"): GatewayConfiguration {
  return {
    id: name,
    name,
    providerType: "anthropic-subscription",
    priority,
    modelId: "claude-fable-5-2",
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

function statusPayload(
  status: RoutingStatus,
  detail: string | null = null,
): GatewayRoutingStatus {
  return {
    gatewayId: "gw-1",
    providerType: "anthropic-subscription",
    status,
    checkedAt: "2026-06-01T12:00:00Z",
    detail,
  };
}

beforeEach(() => {
  getGatewayRoutingStatus.mockReset();
});

describe("summarize", () => {
  it("counts gateways, ultra-enabled gateways and finds the highest priority", () => {
    const configs = [config("beta", 2, false), config("alpha", 1, true), config("gamma", 3, true)];

    const summary = summarize(configs);

    expect(summary.totalGateways).toBe(3);
    expect(summary.ultraEnabledCount).toBe(2);
    expect(summary.highestPriority?.name).toBe("alpha");
  });

  it("returns no highest priority gateway for an empty list", () => {
    const summary = summarize([]);

    expect(summary.totalGateways).toBe(0);
    expect(summary.highestPriority).toBeUndefined();
    expect(summary.ultraEnabledCount).toBe(0);
  });

  it("counts active gateways and picks the highest-priority active one", () => {
    const configs = [
      { ...config("alpha", 1), enabled: false },
      { ...config("beta", 2), providerTypeEnabled: false },
      config("gamma", 3),
      config("delta", 4),
    ];

    const summary = summarize(configs);

    expect(summary.totalGateways).toBe(4);
    expect(summary.activeGateways).toBe(2);
    expect(summary.highestPriority?.name).toBe("gamma");
  });

  it("has no highest priority gateway when none is active", () => {
    const summary = summarize([{ ...config("alpha", 1), enabled: false }]);

    expect(summary.activeGateways).toBe(0);
    expect(summary.highestPriority).toBeUndefined();
  });
});

describe("orderByPriority", () => {
  it("sorts by priority ascending and breaks ties deterministically by updatedAt", () => {
    const configs = [
      config("later-tie", 2, false, "2026-01-02T00:00:00Z"),
      config("low", 3),
      config("first", 1),
      config("earlier-tie", 2, false, "2026-01-01T00:00:00Z"),
    ];

    expect(orderByPriority(configs).map((c) => c.name)).toEqual([
      "first",
      "earlier-tie",
      "later-tie",
      "low",
    ]);
  });

  it("falls back to id when priority and updatedAt both tie", () => {
    const configs = [
      config("zebra", 1, false, "2026-01-01T00:00:00Z"),
      config("alpha", 1, false, "2026-01-01T00:00:00Z"),
    ];

    expect(orderByPriority(configs).map((c) => c.name)).toEqual([
      "alpha",
      "zebra",
    ]);
  });

  it("does not mutate the input array", () => {
    const configs = [config("b", 2), config("a", 1)];

    orderByPriority(configs);

    expect(configs.map((c) => c.name)).toEqual(["b", "a"]);
  });
});

describe("useRoutingStatus", () => {
  it("exposes the live status once the probe resolves", async () => {
    getGatewayRoutingStatus.mockResolvedValue(statusPayload("reachable"));

    const { result } = renderHook(() => useRoutingStatus("gw-1"));

    expect(result.current.status).toBe("loading");
    await waitFor(() =>
      expect(result.current).toEqual({ status: "ready", value: "reachable", detail: null }),
    );
    expect(getGatewayRoutingStatus).toHaveBeenCalledWith("gw-1");
  });

  it("falls back to the neutral status when the probe request fails", async () => {
    getGatewayRoutingStatus.mockRejectedValue(new Error("network down"));

    const { result } = renderHook(() => useRoutingStatus("gw-1"));

    await waitFor(() =>
      expect(result.current).toEqual({ status: "ready", value: FALLBACK_STATUS, detail: null }),
    );
    expect(FALLBACK_STATUS).toBe("unknown");
  });

  it("exposes the probe's detail alongside the status", async () => {
    getGatewayRoutingStatus.mockResolvedValue(
      statusPayload("unreachable", "HTTP 401: credentials rejected"),
    );

    const { result } = renderHook(() => useRoutingStatus("gw-1"));

    await waitFor(() =>
      expect(result.current).toEqual({
        status: "ready",
        value: "unreachable",
        detail: "HTTP 401: credentials rejected",
      }),
    );
  });

  it("re-probes when the gateway id changes", async () => {
    getGatewayRoutingStatus.mockResolvedValue(statusPayload("reachable"));

    const { result, rerender } = renderHook(
      ({ id }: { id: string }) => useRoutingStatus(id),
      { initialProps: { id: "gw-1" } },
    );
    await waitFor(() =>
      expect(result.current).toEqual({ status: "ready", value: "reachable", detail: null }),
    );

    getGatewayRoutingStatus.mockResolvedValue(statusPayload("unreachable"));
    rerender({ id: "gw-2" });

    await waitFor(() =>
      expect(result.current).toEqual({ status: "ready", value: "unreachable", detail: null }),
    );
    expect(getGatewayRoutingStatus).toHaveBeenLastCalledWith("gw-2");
  });
});
