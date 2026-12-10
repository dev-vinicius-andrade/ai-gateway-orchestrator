import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";

import type { ModelInfo } from "../../api/types";
import { installFetchStub, renderApp, type GatewayFixture } from "../../testing/appHarness";

const providerModels: ModelInfo[] = [
  { id: "provider-a", name: "Provider A", supportsUltraMode: true },
];

const gatewayModels: ModelInfo[] = [
  { id: "model-a", name: "Gateway Model A", supportsUltraMode: true },
  { id: "model-b", name: "Gateway Model B", supportsUltraMode: false },
];

function config(overrides: Partial<GatewayFixture> = {}): GatewayFixture {
  return {
    id: "gw-1",
    name: "Primary",
    providerType: "anthropic-subscription",
    priority: 1,
    modelId: "model-a",
    effortLevel: "high",
    ultraMode: false,
    enabled: true,
    providerTypeEnabled: true,
    createdAt: "2026-01-01T00:00:00Z",
    updatedAt: "2026-01-01T00:00:00Z",
    ...overrides,
  };
}

function modelSelect() {
  return screen.getByRole("combobox", { name: "Model" });
}

afterEach(() => {
  vi.unstubAllGlobals();
});

describe("edit form: per-gateway model list", () => {
  it("lists models with the gateway's own credentials, fetched once, without the provider list", async () => {
    const api = installFetchStub({
      initialConfigs: [config()],
      models: providerModels,
      gatewayModels,
    });
    renderApp("/gateways/gw-1/edit");

    await screen.findByRole("option", { name: "Gateway Model A" });
    expect(modelSelect()).toHaveValue("model-a");
    expect(screen.queryByRole("option", { name: "Provider A" })).not.toBeInTheDocument();
    expect(api.requests("GET", "/api/gateway-configurations/gw-1/models")).toHaveLength(1);
    expect(api.requests("GET", "/api/models/")).toHaveLength(0);
  });

  it.each([502, 404])(
    "falls back to the provider-type list when the gateway list answers %i",
    async (status) => {
      const api = installFetchStub({
        initialConfigs: [config({ modelId: "provider-a" })],
        models: providerModels,
        gatewayModelsStatus: status,
      });
      renderApp("/gateways/gw-1/edit");

      await screen.findByRole("option", { name: "Provider A" });
      expect(modelSelect()).toHaveValue("provider-a");
      expect(api.requests("GET", "/api/gateway-configurations/gw-1/models")).toHaveLength(1);
      expect(api.requests("GET", "/api/models/anthropic-subscription")).toHaveLength(1);
    },
  );

  it("falls back to manual entry when both model lists fail, keeping the saved model", async () => {
    installFetchStub({
      initialConfigs: [config({ modelId: "claude-saved" })],
      modelsStatus: 502,
      gatewayModelsStatus: 502,
    });
    renderApp("/gateways/gw-1/edit");

    expect(await screen.findByRole("textbox", { name: "Model" })).toHaveValue("claude-saved");
    // The gateway list's own error explains the manual entry.
    expect(screen.getByText("Could not load models: Listing models for gateway gw-1 failed")).toBeInTheDocument();
  });

  it("keeps the saved model selected when the gateway list does not include it, and saves it unchanged", async () => {
    const api = installFetchStub({
      initialConfigs: [config({ modelId: "legacy-model" })],
      gatewayModels,
    });
    const user = userEvent.setup();
    renderApp("/gateways/gw-1/edit");

    await screen.findByRole("option", { name: "Gateway Model A" });
    expect(modelSelect()).toHaveValue("legacy-model");
    expect(within(modelSelect()).getByRole("option", { name: "legacy-model" })).toBeInTheDocument();

    await user.clear(screen.getByLabelText("Priority"));
    await user.type(screen.getByLabelText("Priority"), "3");
    await user.click(screen.getByRole("button", { name: "Save gateway" }));

    await waitFor(() => expect(api.requests("PUT")).toHaveLength(1));
    expect(api.requests("PUT")[0].body).toEqual({ priority: 3 });
  });

  it("gates the ultra toggle on supportsUltraMode from the gateway list", async () => {
    installFetchStub({ initialConfigs: [config()], gatewayModels });
    const user = userEvent.setup();
    renderApp("/gateways/gw-1/edit");

    await screen.findByRole("option", { name: "Gateway Model A" });
    const toggle = screen.getByRole("checkbox", { name: "Ultra mode" });
    expect(toggle).toBeEnabled();

    await user.selectOptions(modelSelect(), "model-b");
    expect(toggle).toBeDisabled();
    expect(
      screen.getByText("The selected model does not support ultra mode."),
    ).toBeInTheDocument();
  });

  it("the create page previews the list instead of the server-wide provider list", async () => {
    const api = installFetchStub({ models: providerModels, gatewayModels });
    renderApp("/gateways/new");

    await screen.findByRole("option", { name: "Provider A" });
    expect(api.requests("POST", "/api/models/anthropic-subscription/preview")).toHaveLength(1);
    expect(api.requests("GET", "/api/models/")).toHaveLength(0);
    expect(
      api.log.filter((entry) => entry.url.endsWith("/models") && entry.url.includes("gateway-configurations")),
    ).toHaveLength(0);
  });

  it("previews with the gateway id and the typed values once new credentials are typed", async () => {
    const previewed: ModelInfo[] = [{ id: "fresh", name: "Fresh model", supportsUltraMode: false }];
    const api = installFetchStub({
      initialConfigs: [
        config({
          providerType: "api-key",
          credentialKeys: ["baseUrl", "apiKey"],
          baseUrl: "https://old.example.test",
        }),
      ],
      gatewayModels,
      previewModels: previewed,
    });
    const user = userEvent.setup();
    renderApp("/gateways/gw-1/edit");

    await screen.findByRole("option", { name: "Gateway Model A" });
    expect(screen.getByLabelText("baseUrl")).toHaveValue("https://old.example.test");
    expect(api.requests("POST", "/api/models/")).toHaveLength(0);

    await user.type(screen.getByLabelText("apiKey"), "sk-rotated");
    await screen.findByRole("option", { name: "Fresh model" });
    const previews = api.requests("POST", "/api/models/api-key/preview");
    expect(previews).toHaveLength(1);
    expect(previews[0].body).toEqual({ credentials: { apiKey: "sk-rotated" }, gatewayId: "gw-1" });
    // The saved model stays selectable though the new list lacks it.
    expect(modelSelect()).toHaveValue("model-a");
  });

  it("saves per-key credential changes and shows the new state on reopen", async () => {
    const api = installFetchStub({
      initialConfigs: [
        config({
          providerType: "anthropic-api-key",
          credentialKeys: ["apiKey", "baseUrl", "orgId"],
          baseUrl: "https://compatible.example.test",
        }),
      ],
      gatewayModels,
    });
    const user = userEvent.setup();
    const { router } = renderApp("/gateways/gw-1/edit");

    await screen.findByRole("option", { name: "Gateway Model A" });
    await user.click(screen.getByRole("button", { name: "Remove baseUrl" }));
    await user.click(screen.getByRole("button", { name: "Remove orgId" }));
    await user.click(screen.getByRole("button", { name: "Save gateway" }));

    await waitFor(() => expect(api.requests("PUT")).toHaveLength(1));
    expect(api.requests("PUT")[0].body).toEqual({ removeCredentialKeys: ["baseUrl", "orgId"] });
    await waitFor(() => expect(router.state.location.pathname).toBe("/gateways"));
    expect(api.store.get("gw-1")).toMatchObject({ credentialKeys: ["apiKey"], baseUrl: null });
  });
});
