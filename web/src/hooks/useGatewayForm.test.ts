import { act, renderHook } from "@testing-library/react";
import { describe, expect, it } from "vitest";

import type { GatewayConfiguration } from "../api/types";
import { useGatewayForm } from "./useGatewayForm";

const config: GatewayConfiguration = {
  id: "gw-1",
  name: "Anthropic",
  providerType: "anthropic-subscription",
  priority: 2,
  modelId: "claude-fable-5-2",
  fallbackModelIds: [],
  modelMappings: [],
  effortLevel: "high",
  ultraMode: true,
  enabled: true,
  providerTypeEnabled: true,
  credentialKeys: [],
  baseUrl: null,
  createdAt: "2026-01-01T00:00:00Z",
  updatedAt: "2026-01-01T00:00:00Z",
};

describe("useGatewayForm", () => {
  it("createRequest sends the full create payload including credentials", () => {
    const { result } = renderHook(() => useGatewayForm());

    act(() => {
      result.current.setField("name", "  My gateway  ");
      result.current.setField("providerType", "api-key");
      result.current.setField("priority", "3");
      result.current.setField("modelId", " model-a ");
      result.current.setField("effortLevel", "low");
      result.current.setField("ultraMode", true);
      result.current.setField("credentials", { apiKey: "secret" });
    });

    expect(result.current.createRequest()).toEqual({
      name: "My gateway",
      providerType: "api-key",
      priority: 3,
      modelId: "model-a",
      effortLevel: "low",
      ultraMode: true,
      enabled: true,
      credentials: { apiKey: "secret" },
    });
  });

  it("createRequest carries enabled: false once switched off", () => {
    const { result } = renderHook(() => useGatewayForm());
    act(() => {
      result.current.setField("enabled", false);
    });
    expect(result.current.createRequest().enabled).toBe(false);
  });

  it("updateRequest sends only changed fields", () => {
    const { result } = renderHook(() => useGatewayForm());

    act(() => {
      result.current.setField("name", config.name);
      result.current.setField("priority", String(config.priority));
      result.current.setField("modelId", config.modelId);
      result.current.setField("effortLevel", config.effortLevel);
      result.current.setField("ultraMode", config.ultraMode);
    });

    expect(result.current.updateRequest(config)).toEqual({});

    act(() => {
      result.current.setField("priority", "5");
      result.current.setField("ultraMode", false);
    });

    expect(result.current.updateRequest(config)).toEqual({
      priority: 5,
      ultraMode: false,
    });
  });

  it("updateRequest omits credentials unless the user entered new values", () => {
    const { result } = renderHook(() => useGatewayForm());

    act(() => {
      result.current.setField("name", config.name);
      result.current.setField("priority", String(config.priority));
      result.current.setField("modelId", config.modelId);
      result.current.setField("effortLevel", config.effortLevel);
      result.current.setField("ultraMode", config.ultraMode);
    });

    expect(result.current.updateRequest(config).credentials).toBeUndefined();

    act(() => {
      result.current.setField("credentials", { apiKey: "new-secret" });
    });

    expect(result.current.updateRequest(config).credentials).toEqual({
      apiKey: "new-secret",
    });
  });

  it("validates required fields, priority and enum membership", () => {
    const { result } = renderHook(() => useGatewayForm());

    let errors: Record<string, string> = {};
    act(() => {
      errors = result.current.validate();
    });

    act(() => {
      result.current.setField("priority", "");
    });
    act(() => {
      errors = result.current.validate();
    });

    expect(Object.keys(errors)).toEqual(expect.arrayContaining(["name", "modelId", "priority"]));

    act(() => {
      result.current.setField("name", "x");
      result.current.setField("modelId", "m");
      result.current.setField("priority", "0");
    });
    act(() => {
      errors = result.current.validate();
    });
    expect(errors.priority).toBeDefined();

    act(() => {
      result.current.setField("priority", "2.5");
    });
    act(() => {
      errors = result.current.validate();
    });
    expect(errors.priority).toBeDefined();

    act(() => {
      result.current.setField("priority", "2");
    });
    act(() => {
      errors = result.current.validate();
    });
    expect(errors).toEqual({});
  });

  it("clears a field error when the field changes", () => {
    const { result } = renderHook(() => useGatewayForm());

    act(() => {
      result.current.validate();
    });
    expect(result.current.errors.name).toBeDefined();

    act(() => {
      result.current.setField("name", "now valid");
    });
    expect(result.current.errors.name).toBeUndefined();
  });

  it("createRequest sends the schema values of the current type only, non-blank", () => {
    const { result } = renderHook(() => useGatewayForm());

    act(() => {
      result.current.setField("schemaCredentials", { apiKey: "k", baseUrl: "  ", oauthAccessToken: "old-type" });
      result.current.setField("credentials", { orgId: "o" });
    });

    expect(result.current.createRequest(["baseUrl", "apiKey"]).credentials).toEqual({ apiKey: "k", orgId: "o" });
  });

  it("updateRequest sends typed values, skips the unchanged prefilled baseUrl, and lists removals", () => {
    const stored = { ...config, providerType: "anthropic-api-key", credentialKeys: ["apiKey", "baseUrl", "orgId"], baseUrl: "https://x.test" };
    const { result } = renderHook(() =>
      useGatewayForm(
        {
          name: stored.name,
          providerType: stored.providerType,
          priority: String(stored.priority),
          modelId: stored.modelId,
          fallbackModelIds: [],
          modelMappings: [],
          mappingDraft: { match: "", modelId: "" },
          effortLevel: stored.effortLevel,
          ultraMode: stored.ultraMode,
          enabled: stored.enabled,
          credentials: {},
          schemaCredentials: { baseUrl: "https://x.test" },
          removeCredentialKeys: [],
        },
        { providerLocked: true },
      ),
    );
    const keys = ["apiKey", "baseUrl"];
    expect(result.current.updateRequest(stored, keys)).toEqual({});

    act(() => {
      result.current.setField("schemaCredentials", { baseUrl: "https://x.test", apiKey: "new" });
      result.current.setField("removeCredentialKeys", ["orgId"]);
    });
    expect(result.current.updateRequest(stored, keys)).toEqual({
      credentials: { apiKey: "new" },
      removeCredentialKeys: ["orgId"],
    });

    act(() => {
      result.current.setField("removeCredentialKeys", ["baseUrl"]);
      result.current.setField("schemaCredentials", { baseUrl: "https://typed-then-removed.test", apiKey: "" });
    });
    expect(result.current.updateRequest(stored, keys)).toEqual({ removeCredentialKeys: ["baseUrl"] });
  });
});
