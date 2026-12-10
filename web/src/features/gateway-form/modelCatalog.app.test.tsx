import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";

import type { ModelCatalog, ModelInfo } from "../../api/types";
import { installFetchStub, jsonResponse, renderApp, type GatewayFixture } from "../../testing/appHarness";
import { chooseModel, findModelOption, modelCombobox } from "../../testing/modelCombobox";

const credentialModels: ModelInfo[] = [
  { id: "model-a", name: "Model A", supportsUltraMode: true },
];

const catalog: ModelCatalog = {
  fetchedAt: "2026-12-10T01:00:00+00:00",
  groups: [
    {
      source: "gateway",
      gatewayId: "gw-1",
      gatewayName: "ghost-cli",
      providerType: "api-key",
      models: [
        { id: "ghost-ultra", name: "ghost-ultra", supportsUltraMode: true },
        { id: "ghost-plain", name: "ghost-plain", supportsUltraMode: false },
      ],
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
    {
      source: "built-in",
      gatewayId: null,
      gatewayName: null,
      providerType: "anthropic-subscription",
      models: [{ id: "claude-fable-5-2", name: "Claude Fable 5.2", supportsUltraMode: true }],
      error: null,
    },
  ],
};

const saved: GatewayFixture = {
  id: "gw-1",
  name: "ghost-cli",
  providerType: "api-key",
  priority: 1,
  modelId: "ghost-ultra",
  effortLevel: "high",
  ultraMode: false,
  credentialKeys: ["baseUrl", "apiKey"],
  baseUrl: "https://ghost.example.test",
  createdAt: "2026-01-01T00:00:00Z",
  updatedAt: "2026-01-01T00:00:00Z",
};

function catalogRequests(api: ReturnType<typeof installFetchStub>) {
  return api.requests("GET", "/api/models/catalog");
}

function deferredResponse() {
  let resolve: (response: Response) => void = () => {};
  const promise = new Promise<Response>((settle) => {
    resolve = settle;
  });
  return { promise, resolve };
}

afterEach(() => {
  vi.unstubAllGlobals();
});

describe("model combobox on the create form", () => {
  it("suggests the credentials' list, every catalog gateway, then the built-in models", async () => {
    const api = installFetchStub({ models: credentialModels, modelCatalog: catalog });
    const user = userEvent.setup();
    renderApp("/gateways/new");

    await findModelOption("ghost-ultra");
    await findModelOption("Model A");
    await user.click(modelCombobox());

    const listbox = screen.getByRole("listbox", { name: "Models" });
    const groupNames = within(listbox)
      .getAllByRole("group")
      .map((group) => document.getElementById(group.getAttribute("aria-labelledby") ?? "")?.textContent);
    expect(groupNames).toEqual([
      "From these credentials",
      "ghost-cli (api-key)",
      "8token (api-key)",
      "Built-in Claude models",
    ]);
    expect(screen.getByRole("group", { name: "8token (api-key)" })).toHaveTextContent(
      "Could not list models: API key gateway returned 401 (Unauthorized)",
    );
    expect(catalogRequests(api)).toHaveLength(1);
    expect(catalogRequests(api)[0].url).toBe("/api/models/catalog");
  });

  it("saves a model picked from another gateway's list", async () => {
    const api = installFetchStub({ models: credentialModels, modelCatalog: catalog });
    const user = userEvent.setup();
    renderApp("/gateways/new");
    await findModelOption("ghost-plain");

    await user.type(screen.getByLabelText("Name"), "Picked");
    await chooseModel(user, "ghost-plain");
    await user.type(screen.getByLabelText("oauthAccessToken"), "sk-ant-oat01-token");
    await user.click(screen.getByRole("button", { name: "Create gateway" }));

    await waitFor(() => expect(api.requests("POST", "/api/gateway-configurations")).toHaveLength(1));
    expect(api.requests("POST", "/api/gateway-configurations")[0].body).toMatchObject({ modelId: "ghost-plain" });
  });

  it("enables ultra mode by the selected option's capability", async () => {
    installFetchStub({ models: credentialModels, modelCatalog: catalog });
    const user = userEvent.setup();
    renderApp("/gateways/new");
    await findModelOption("ghost-plain");
    const ultra = screen.getByRole("checkbox", { name: "Ultra mode" });

    await chooseModel(user, "ghost-plain");
    expect(ultra).toBeDisabled();
    expect(screen.getByText("The selected model does not support ultra mode.")).toBeInTheDocument();

    await chooseModel(user, "claude-fable-5-2");
    expect(ultra).toBeEnabled();
    expect(screen.queryByText("The selected model does not support ultra mode.")).not.toBeInTheDocument();
  });

  it("filters by typing and keeps a custom ID nothing matches", async () => {
    const api = installFetchStub({ models: credentialModels, modelCatalog: catalog });
    const user = userEvent.setup();
    renderApp("/gateways/new");
    await findModelOption("ghost-ultra");

    await user.type(screen.getByLabelText("Name"), "Custom");
    await user.type(modelCombobox(), "my-own-model");
    expect(screen.getByRole("listbox")).toHaveTextContent(
      "No match: “my-own-model” will be used as a custom model ID.",
    );
    await user.keyboard("{Enter}");
    expect(modelCombobox()).toHaveValue("my-own-model");

    await user.type(screen.getByLabelText("oauthAccessToken"), "sk-ant-oat01-token");
    await user.click(screen.getByRole("button", { name: "Create gateway" }));
    await waitFor(() => expect(api.requests("POST", "/api/gateway-configurations")).toHaveLength(1));
    expect(api.requests("POST", "/api/gateway-configurations")[0].body).toMatchObject({ modelId: "my-own-model" });
  });

  it("shows a loading row while the catalog loads and never blocks typing or saving", async () => {
    const pending = deferredResponse();
    const api = installFetchStub({ models: [], modelCatalog: () => pending.promise });
    const user = userEvent.setup();
    renderApp("/gateways/new");
    await waitFor(() => expect(catalogRequests(api)).toHaveLength(1));

    await user.click(modelCombobox());
    expect(screen.getByRole("listbox")).toHaveTextContent("Loading models…");

    await user.type(modelCombobox(), "claude-typed");
    await user.type(screen.getByLabelText("Name"), "Early");
    await user.type(screen.getByLabelText("oauthAccessToken"), "sk-ant-oat01-token");
    await user.click(screen.getByRole("button", { name: "Create gateway" }));

    await waitFor(() => expect(api.requests("POST", "/api/gateway-configurations")).toHaveLength(1));
    expect(api.requests("POST", "/api/gateway-configurations")[0].body).toMatchObject({ modelId: "claude-typed" });
    pending.resolve(jsonResponse(200, catalog));
  });

  it("explains a failed catalog in the list and still accepts a typed ID", async () => {
    installFetchStub({
      models: [],
      modelCatalog: () => jsonResponse(500, { status: 500, title: "Server error", detail: "catalog unavailable" }),
    });
    const user = userEvent.setup();
    renderApp("/gateways/new");

    await user.click(await screen.findByRole("combobox", { name: "Model" }));
    expect(await screen.findByText("Could not list models: catalog unavailable")).toBeInTheDocument();
    await user.type(modelCombobox(), "claude-typed");
    expect(modelCombobox()).toHaveValue("claude-typed");
  });
});

describe("model combobox on the edit form", () => {
  it("loads the catalog once and reloads it with refresh=true on Refresh", async () => {
    const calls: boolean[] = [];
    const api = installFetchStub({
      initialConfigs: [saved],
      gatewayModels: credentialModels,
      modelCatalog: ({ refresh }) => {
        calls.push(refresh);
        const fresh: ModelCatalog = {
          ...catalog,
          groups: [{ ...catalog.groups[2], models: [{ id: "claude-new", name: "Claude New", supportsUltraMode: false }] }],
        };
        return jsonResponse(200, refresh ? fresh : catalog);
      },
    });
    const user = userEvent.setup();
    renderApp("/gateways/gw-1/edit");

    await findModelOption("ghost-ultra");
    expect(modelCombobox()).toHaveValue("ghost-ultra");
    expect(calls).toEqual([false]);

    await user.click(screen.getByRole("button", { name: "Refresh" }));

    await findModelOption("claude-new");
    expect(calls).toEqual([false, true]);
    expect(catalogRequests(api).map((entry) => entry.url)).toEqual([
      "/api/models/catalog",
      "/api/models/catalog?refresh=true",
    ]);
  });

  it("saves a custom typed model ID in the PUT", async () => {
    const api = installFetchStub({ initialConfigs: [saved], gatewayModels: credentialModels, modelCatalog: catalog });
    const user = userEvent.setup();
    renderApp("/gateways/gw-1/edit");
    await findModelOption("ghost-ultra");

    await user.clear(modelCombobox());
    await user.type(modelCombobox(), "ghost-v2{Escape}");
    await user.click(screen.getByRole("button", { name: "Save gateway" }));

    await waitFor(() => expect(api.requests("PUT")).toHaveLength(1));
    expect(api.requests("PUT")[0].body).toEqual({ modelId: "ghost-v2" });
  });

  it("still requires a model", async () => {
    installFetchStub({ initialConfigs: [saved], gatewayModels: credentialModels, modelCatalog: catalog });
    const user = userEvent.setup();
    renderApp("/gateways/gw-1/edit");
    await findModelOption("ghost-ultra");

    await user.clear(modelCombobox());
    await user.keyboard("{Escape}");
    await user.click(screen.getByRole("button", { name: "Save gateway" }));

    expect(await screen.findByText("Model is required.")).toBeInTheDocument();
    expect(modelCombobox()).toHaveAttribute("aria-invalid", "true");
  });
});
