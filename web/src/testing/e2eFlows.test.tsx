import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";

import type { ModelInfo } from "../api/types";
import { installFetchStub, renderApp, type GatewayFixture } from "./appHarness";

const models: ModelInfo[] = [
  { id: "model-a", name: "Model A", supportsUltraMode: true },
  { id: "model-b", name: "Model B", supportsUltraMode: false },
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

async function fillGatewayForm(user: ReturnType<typeof userEvent.setup>, name: string) {
  await screen.findByRole("option", { name: "Model A" });
  await user.type(screen.getByLabelText("Name"), name);
  await user.selectOptions(screen.getByRole("combobox", { name: "Model" }), "model-a");
  await user.type(screen.getByLabelText("oauthAccessToken"), "sk-ant-oat01-token");
}

afterEach(() => {
  vi.unstubAllGlobals();
});

describe("end-to-end flows (App under MemoryRouter with stubbed fetch)", () => {
  it("creates a gateway from the list page and lands back on the list", async () => {
    const api = installFetchStub({ models });
    const user = userEvent.setup();
    renderApp("/gateways");

    await screen.findByText("No gateways configured");
    await user.click(screen.getByRole("button", { name: "Add a gateway" }));

    await fillGatewayForm(user, "E2E gateway");
    await user.click(screen.getByRole("button", { name: "Create gateway" }));

    await waitFor(() =>
      expect(api.requests("POST", "/api/gateway-configurations")).toHaveLength(1),
    );
    const post = api.requests("POST", "/api/gateway-configurations")[0];
    expect(post.body).toMatchObject({ name: "E2E gateway", providerType: "anthropic-subscription" });
    await screen.findByText("E2E gateway");
    expect(screen.getByText("1", { selector: ".gateway-list__priority" })).toBeInTheDocument();
  });

  it("supports creating twice in a row with no leftover state", async () => {
    installFetchStub({ models });
    const user = userEvent.setup();
    renderApp("/gateways");

    for (const [index, name] of ["First", "Second"].entries()) {
      // First pass hits the empty state (button); after that the header link.
      const addGateway = await screen.findByRole(
        index === 0 ? "button" : "link",
        { name: "Add a gateway" },
      );
      await user.click(addGateway);
      await fillGatewayForm(user, name);
      await user.click(screen.getByRole("button", { name: "Create gateway" }));
      await screen.findByText(name);
    }
    expect(screen.getAllByText(/First|Second/).length).toBeGreaterThanOrEqual(2);
  });

  it("edits a gateway via deep link, PUTs only the changed field and navigates back", async () => {
    const api = installFetchStub({ initialConfigs: [config()], models });
    const user = userEvent.setup();
    renderApp("/gateways/gw-1/edit");

    await screen.findByRole("button", { name: "Save gateway" });
    expect(screen.getByLabelText("Provider type")).toBeDisabled();
    await screen.findByRole("option", { name: "Model A" });
    await user.clear(screen.getByLabelText("Priority"));
    await user.type(screen.getByLabelText("Priority"), "4");
    await user.click(screen.getByRole("button", { name: "Save gateway" }));

    await waitFor(() => expect(api.requests("PUT")).toHaveLength(1));
    expect(api.requests("PUT")[0].body).toEqual({ priority: 4 });
    await screen.findByText("Primary");
  });

  it("reorders from the list and PUTs only changed priorities", async () => {
    const api = installFetchStub({
      initialConfigs: [config(), config({ id: "gw-2", name: "Backup", priority: 2 })],
      models,
    });
    const user = userEvent.setup();
    renderApp("/gateways");

    await user.click(await screen.findByRole("button", { name: "Move up Backup" }));

    await waitFor(() => expect(api.requests("PUT")).toHaveLength(2));
    expect(api.requests("PUT").map((entry) => entry.body)).toEqual([
      { priority: 1 },
      { priority: 2 },
    ]);
    await waitFor(() =>
      expect(
        screen.getAllByLabelText(/Priority/).map((el) => el.textContent),
      ).toEqual(["1", "2"]),
    );
  });

  it("deletes with confirmation, cancel keeps the item", async () => {
    const api = installFetchStub({ initialConfigs: [config()] });
    const user = userEvent.setup();
    renderApp("/gateways");

    await user.click(await screen.findByRole("button", { name: "Delete Primary" }));
    expect(screen.getByRole("dialog", { name: "Delete Primary?" })).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Cancel" }));
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Delete Primary" }));
    await user.click(screen.getByRole("button", { name: "Delete gateway" }));

    await waitFor(() => expect(api.requests("DELETE")).toHaveLength(1));
    await screen.findByText("No gateways configured");
  });

  it("shows a recoverable error state with retry for an unknown edit id", async () => {
    const api = installFetchStub({ models });
    const user = userEvent.setup();
    renderApp("/gateways/does-not-exist/edit");

    expect(await screen.findByRole("alert")).toHaveTextContent(/not found/i);
    await user.click(screen.getByRole("button", { name: "Retry" }));
    expect(api.requests("GET", "/api/gateway-configurations/does-not-exist")).toHaveLength(2);
  });

  it("falls back to manual model entry when the model list fails and still saves", async () => {
    const api = installFetchStub({ previewStatus: 502 });
    const user = userEvent.setup();
    renderApp("/gateways/new");

    expect(await screen.findByText("Could not load models: HTTP 401: credentials rejected")).toBeInTheDocument();
    const manual = screen.getByRole("textbox", { name: "Model" });
    await user.type(screen.getByLabelText("Name"), "Offline provider");
    await user.type(manual, "claude-manual");
    await user.type(screen.getByLabelText("oauthAccessToken"), "sk-ant-oat01-token");
    expect(screen.getByRole("checkbox", { name: "Ultra mode" })).toBeEnabled();
    await user.click(screen.getByRole("button", { name: "Create gateway" }));

    await waitFor(() => expect(api.requests("POST", "/api/gateway-configurations")).toHaveLength(1));
    expect(api.requests("POST", "/api/gateway-configurations")[0].body).toMatchObject({ modelId: "claude-manual" });
  });

  it("renders a server 400 errors map on the matching field (PascalCase keys)", async () => {
    installFetchStub({
      models,
      postStatus: 400,
      postProblem: {
        status: 400,
        title: "One or more validation errors occurred.",
        errors: { Priority: ["Priority must be at least 1."] },
      },
    });
    const user = userEvent.setup();
    renderApp("/gateways/new");

    await fillGatewayForm(user, "Bad priority");
    await user.click(screen.getByRole("button", { name: "Create gateway" }));

    expect(await screen.findByText("Priority must be at least 1.")).toBeInTheDocument();
  });

  it("shows the 409 conflict detail as a form-level alert and keeps the user on the form", async () => {
    installFetchStub({
      models,
      postStatus: 409,
      postProblem: { status: 409, title: "Conflict", detail: "A gateway with this name already exists" },
    });
    const user = userEvent.setup();
    renderApp("/gateways/new");

    await fillGatewayForm(user, "Duplicate");
    await user.click(screen.getByRole("button", { name: "Create gateway" }));

    const alert = await screen.findByRole("alert");
    expect(alert).toHaveTextContent("A gateway with this name already exists");
    expect(screen.getByRole("button", { name: "Create gateway" })).toBeInTheDocument();
  });

  it("surfaces the ProblemDetails detail when a config is deleted while its edit form is open", async () => {
    const api = installFetchStub({ initialConfigs: [config()], models });
    const user = userEvent.setup();
    renderApp("/gateways/gw-1/edit");
    await screen.findByRole("button", { name: "Save gateway" });

    api.store.delete("gw-1");
    await screen.findByRole("option", { name: "Model A" });
    await user.click(screen.getByRole("button", { name: "Save gateway" }));

    const alert = await screen.findByRole("alert");
    expect(alert).toHaveTextContent(/not found/i);
    expect(screen.getByRole("button", { name: "Save gateway" })).toBeInTheDocument();
  });

  it("double-clicking Create gateway with a slow POST sends one POST (button disabled in flight)", async () => {
    const api = installFetchStub({ models });
    const user = userEvent.setup();
    renderApp("/gateways/new");

    await fillGatewayForm(user, "Doubled");
    // Hold the first POST open like a slow network would.
    api.hangNextRequest();
    await user.click(screen.getByRole("button", { name: "Create gateway" }));
    const saving = screen.getByRole("button", { name: "Saving…" });
    expect(saving).toBeDisabled();
    await user.click(saving);

    expect(api.requests("POST", "/api/gateway-configurations")).toHaveLength(1);
  });

  it("edit page disables Save while a slow PUT is in flight (guarded)", async () => {
    const api = installFetchStub({ initialConfigs: [config()], models });
    const user = userEvent.setup();
    renderApp("/gateways/gw-1/edit");

    await screen.findByRole("button", { name: "Save gateway" });
    await screen.findByRole("option", { name: "Model A" });
    api.hangNextRequest();
    const save = screen.getByRole("button", { name: "Save gateway" });
    await user.click(save);

    expect(screen.getByRole("button", { name: "Saving…" })).toBeDisabled();
    expect(api.requests("PUT")).toHaveLength(1);
  });

  it("edit page shows the status fallback message when the PUT fails with an opaque error body", async () => {
    installFetchStub({ initialConfigs: [config()], models, putStatus: 502, putProblem: {} });
    const user = userEvent.setup();
    renderApp("/gateways/gw-1/edit");

    await screen.findByRole("button", { name: "Save gateway" });
    await screen.findByRole("option", { name: "Model A" });
    await user.click(screen.getByRole("button", { name: "Save gateway" }));

    const alert = await screen.findByRole("alert");
    expect(alert).toHaveTextContent("Request failed with status 502");
    expect(screen.getByLabelText("Name")).toHaveValue("Primary");
  });

  it("changing provider type on create previews the model list once, only with the required credentials", async () => {
    const api = installFetchStub({ models });
    const user = userEvent.setup();
    renderApp("/gateways/new");

    await screen.findByRole("option", { name: "Model A" });
    // The subscription lists its built-in models right away, without credentials.
    expect(api.requests("POST", "/api/models/anthropic-subscription/preview")).toHaveLength(1);
    expect(api.requests("POST", "/api/models/anthropic-subscription/preview")[0].body).toEqual({
      credentials: {},
      gatewayId: null,
    });

    await user.selectOptions(screen.getByLabelText("Provider type"), "api-key");
    expect(screen.getByText("Fill in baseUrl and apiKey to load the model list.")).toBeInTheDocument();
    await user.type(screen.getByLabelText("baseUrl"), "https://api.example.test");
    await user.type(screen.getByLabelText("apiKey"), "sk-typed");

    await screen.findByRole("option", { name: "Model A" });
    expect(api.requests("POST", "/api/models/api-key/preview")).toHaveLength(1);
    expect(api.requests("POST", "/api/models/api-key/preview")[0].body).toEqual({
      credentials: { baseUrl: "https://api.example.test", apiKey: "sk-typed" },
      gatewayId: null,
    });
    // The server-wide provider list is never used on create.
    expect(api.requests("GET", "/api/models/")).toHaveLength(0);
  });

  it("user can navigate away via Cancel while a slow PUT is in flight (no lock-up)", async () => {
    const api = installFetchStub({ initialConfigs: [config()], models });
    const user = userEvent.setup();
    renderApp("/gateways/gw-1/edit");

    await screen.findByRole("button", { name: "Save gateway" });
    await screen.findByRole("option", { name: "Model A" });
    api.hangNextRequest();
    await user.click(screen.getByRole("button", { name: "Save gateway" }));
    expect(api.requests("PUT")).toHaveLength(1);

    await user.click(screen.getByRole("button", { name: "Cancel" }));
    await screen.findByText("Primary");
  });

  it("a network failure on create shows an alert and keeps the form state", async () => {
    installFetchStub({ models, rejectPost: true });
    const user = userEvent.setup();
    renderApp("/gateways/new");

    const rejections: unknown[] = [];
    const onWindow = (event: PromiseRejectionEvent) => {
      rejections.push(event.reason);
    };
    window.addEventListener("unhandledrejection", onWindow);

    try {
      await fillGatewayForm(user, "Network down");
      await user.click(screen.getByRole("button", { name: "Create gateway" }));

      // The page catches the network failure and surfaces it; nothing unhandled.
      const alert = await screen.findByRole("alert");
      expect(alert).toHaveTextContent("Could not reach the server");
      expect(screen.getByLabelText("Name")).toHaveValue("Network down");
      expect(screen.getByRole("button", { name: "Create gateway" })).toBeEnabled();
      await new Promise((resolve) => setTimeout(resolve, 0));
      expect(rejections).toEqual([]);
    } finally {
      window.removeEventListener("unhandledrejection", onWindow);
    }
  });

  it("keeps the dashboard, list and back-navigation working with data present", async () => {
    installFetchStub({
      initialConfigs: [config(), config({ id: "gw-2", name: "Backup", priority: 2 })],
      models,
    });
    const user = userEvent.setup();
    renderApp("/");

    await screen.findAllByText("Primary");
    expect(screen.getByText("Backup")).toBeInTheDocument();
    await user.click(screen.getByRole("link", { name: "Gateways" }));
    await screen.findByText("Routing order");
    await user.click(screen.getByRole("link", { name: "Dashboard" }));
    expect((await screen.findAllByText("Primary")).length).toBeGreaterThanOrEqual(1);
  });
});
