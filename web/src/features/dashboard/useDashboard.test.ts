import { describe, expect, it } from "vitest";

import type { GatewayConfiguration } from "../../api/types";
import {
  deriveRoutingStatus,
  orderByPriority,
  summarize,
} from "./useDashboard";

function config(name: string, priority: number, ultraMode = false, updatedAt = "2026-01-01T00:00:00Z"): GatewayConfiguration {
  return {
    id: name,
    name,
    providerType: "anthropic-subscription",
    priority,
    modelId: "claude-fable-5-2",
    effortLevel: "medium",
    ultraMode,
    createdAt: "2026-01-01T00:00:00Z",
    updatedAt,
  };
}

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

describe("deriveRoutingStatus", () => {
  it("renders a present configuration as configured", () => {
    expect(deriveRoutingStatus(config("any", 1))).toBe("configured");
  });
});
