import { describe, expect, it } from "vitest";

import type { ModelCatalog, ModelInfo } from "../../api/types";
import { modelOptionGroups, ultraModeAvailable } from "./modelOptions";

const credentialModels: ModelInfo[] = [
  { id: "model-a", name: "Model A", supportsUltraMode: false },
];

const catalog: ModelCatalog = {
  fetchedAt: "2026-12-10T01:00:00+00:00",
  groups: [
    // Out of order on purpose: the built-in group is always shown last.
    {
      source: "built-in",
      gatewayId: null,
      gatewayName: null,
      providerType: "anthropic-subscription",
      models: [{ id: "claude-fable-5-2", name: "Claude Fable 5.2", supportsUltraMode: true }],
      error: null,
    },
    {
      source: "gateway",
      gatewayId: "gw-1",
      gatewayName: "ghost-cli",
      providerType: "api-key",
      models: [{ id: "model-a", name: "model-a", supportsUltraMode: true }],
      error: null,
    },
    {
      source: "gateway",
      gatewayId: "gw-2",
      gatewayName: "8token",
      providerType: "api-key",
      models: [],
      error: "API key gateway returned 401 (Unauthorized)",
    },
  ],
};

describe("modelOptionGroups", () => {
  it("orders credentials, catalog gateways, then the built-in list", () => {
    const groups = modelOptionGroups(credentialModels, { status: "ready", catalog });

    expect(groups.map((group) => group.label)).toEqual([
      "From these credentials",
      "ghost-cli (api-key)",
      "8token (api-key)",
      "Built-in Claude models",
    ]);
    expect(groups[2].error).toBe("API key gateway returned 401 (Unauthorized)");
    expect(groups[1].error).toBeUndefined();
  });

  it("leaves out the credentials group when that list is empty", () => {
    const groups = modelOptionGroups([], { status: "ready", catalog });

    expect(groups[0].label).toBe("ghost-cli (api-key)");
  });

  it("offers only the credentials' list while the catalog is loading, failed or off", () => {
    for (const state of [{ status: "loading" }, { status: "failed", detail: "x" }, { status: "off" }] as const) {
      expect(modelOptionGroups(credentialModels, state).map((group) => group.key)).toEqual(["credentials"]);
    }
  });
});

describe("ultraModeAvailable", () => {
  const groups = modelOptionGroups(credentialModels, { status: "ready", catalog });

  it("follows the capability of a listed model, in any group", () => {
    expect(ultraModeAvailable("claude-fable-5-2", groups, credentialModels)).toBe(true);
    // Listed without ultra by the credentials and with ultra by a gateway.
    expect(ultraModeAvailable("model-a", groups, credentialModels)).toBe(true);
    expect(ultraModeAvailable("model-a", modelOptionGroups(credentialModels, { status: "off" }), credentialModels)).toBe(false);
  });

  it("keeps the existing rule for a typed ID outside every list", () => {
    expect(ultraModeAvailable("custom", groups, credentialModels)).toBe(false);
    expect(ultraModeAvailable("custom", modelOptionGroups([], { status: "ready", catalog }), [])).toBe(true);
  });
});
