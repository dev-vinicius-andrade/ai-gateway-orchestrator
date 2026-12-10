import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes, useLocation } from "react-router-dom";
import { afterEach, describe, expect, it, vi } from "vitest";

import type { ModelInfo } from "../api/types";
import { GatewayListPage } from "../pages/GatewayListPage";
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

function threeGateways(): GatewayFixture[] {
  return [
    config(),
    config({ id: "gw-2", name: "Backup", priority: 2 }),
    config({ id: "gw-3", name: "Fallback", priority: 3 }),
  ];
}

async function fillCreateForm(user: ReturnType<typeof userEvent.setup>, name: string) {
  await screen.findByRole("option", { name: "Model A" });
  await user.type(screen.getByLabelText("Name"), name);
  await user.selectOptions(screen.getByRole("combobox", { name: "Model" }), "model-a");
  await user.type(screen.getByLabelText("oauthAccessToken"), "sk-ant-oat01-token");
}

function row(name: string): HTMLElement {
  const link = screen.getByRole("link", { name });
  const item = link.closest("li");
  if (item === null) throw new Error(`no row for ${name}`);
  return item;
}

afterEach(() => {
  vi.unstubAllGlobals();
});

/**
 * Two native clicks in one task, outside act(): React has not re-rendered
 * (and disabled the button) between them, like a fast double click.
 */
function clickTwiceInOneTask(button: HTMLElement) {
  button.click();
  button.click();
}

describe("double submit guard (same tick)", () => {
  it("sends one POST when Create gateway is clicked twice in the same tick", async () => {
    const api = installFetchStub({ models });
    const user = userEvent.setup();
    renderApp("/gateways/new");
    await fillCreateForm(user, "Twice");

    api.hangNextRequest();
    const create = screen.getByRole("button", { name: "Create gateway" });
    clickTwiceInOneTask(create);

    await waitFor(() => expect(api.requests("POST", "/api/gateway-configurations")).toHaveLength(1));
    expect(api.requests("POST", "/api/gateway-configurations")).toHaveLength(1);
  });

  it("sends one PUT when Save gateway is clicked twice in the same tick", async () => {
    const api = installFetchStub({ initialConfigs: [config()], models });
    renderApp("/gateways/gw-1/edit");
    await screen.findByRole("option", { name: "Model A" });

    api.hangNextRequest();
    const save = screen.getByRole("button", { name: "Save gateway" });
    clickTwiceInOneTask(save);

    await waitFor(() => expect(api.requests("PUT")).toHaveLength(1));
  });

  it("sends one prompt when Send is clicked twice in the same tick", async () => {
    const api = installFetchStub();
    const user = userEvent.setup();
    renderApp("/playground");
    await user.type(screen.getByLabelText("Message"), "ping");

    api.hangNextRequest();
    const send = screen.getByRole("button", { name: "Send" });
    clickTwiceInOneTask(send);

    await waitFor(() => expect(api.requests("POST", "/api/prompts")).toHaveLength(1));
  });
});

describe("gateway list: mouse access to edit", () => {
  it("makes each gateway name a link to its edit page", async () => {
    installFetchStub({ initialConfigs: threeGateways(), models });
    const user = userEvent.setup();
    renderApp("/gateways");

    const link = await screen.findByRole("link", { name: "Backup" });
    expect(link).toHaveAttribute("href", "/gateways/gw-2/edit");
    expect(screen.getByText(/Select a gateway's name to edit it/)).toBeInTheDocument();

    await user.click(link);
    expect(await screen.findByRole("heading", { name: "Edit gateway" })).toBeInTheDocument();
  });

  it("still opens the edit page with Enter on a focused row", async () => {
    installFetchStub({ initialConfigs: threeGateways(), models });
    const user = userEvent.setup();
    renderApp("/gateways");

    await screen.findByRole("link", { name: "Backup" });
    row("Backup").focus();
    await user.keyboard("{Enter}");
    expect(await screen.findByRole("heading", { name: "Edit gateway" })).toBeInTheDocument();
  });
});

describe("gateway list: focus after reorder and delete", () => {
  it("keeps focus on the same arrow of the moved row", async () => {
    installFetchStub({ initialConfigs: threeGateways(), models });
    const user = userEvent.setup();
    renderApp("/gateways");

    await user.click(await screen.findByRole("button", { name: "Move down Primary" }));

    await waitFor(() =>
      expect(screen.getByRole("button", { name: "Move down Primary" })).toHaveFocus(),
    );
    const names = within(screen.getByRole("list")).getAllByRole("link").map((link) => link.textContent);
    expect(names).toEqual(["Backup", "Primary", "Fallback"]);
  });

  it("moves focus to the other arrow when the pressed one becomes disabled", async () => {
    installFetchStub({ initialConfigs: threeGateways(), models });
    const user = userEvent.setup();
    renderApp("/gateways");

    await user.click(await screen.findByRole("button", { name: "Move up Backup" }));

    await waitFor(() =>
      expect(screen.getByRole("button", { name: "Move down Backup" })).toHaveFocus(),
    );
    expect(screen.getByRole("button", { name: "Move up Backup" })).toBeDisabled();
  });

  it("focuses the next row after a confirmed delete and shows a deleted banner", async () => {
    installFetchStub({ initialConfigs: threeGateways(), models });
    const user = userEvent.setup();
    renderApp("/gateways");

    await user.click(await screen.findByRole("button", { name: "Delete Backup" }));
    await user.click(screen.getByRole("button", { name: "Delete gateway" }));

    await waitFor(() => expect(screen.queryByRole("link", { name: "Backup" })).not.toBeInTheDocument());
    await waitFor(() => expect(row("Fallback")).toHaveFocus());
    expect(screen.getByRole("status")).toHaveTextContent("Backup deleted.");
  });

  it("focuses the list heading after deleting the last row", async () => {
    installFetchStub({ initialConfigs: threeGateways(), models });
    const user = userEvent.setup();
    renderApp("/gateways");

    await user.click(await screen.findByRole("button", { name: "Delete Fallback" }));
    await user.click(screen.getByRole("button", { name: "Delete gateway" }));

    await waitFor(() =>
      expect(screen.getByRole("heading", { name: "Routing order" })).toHaveFocus(),
    );
  });
});

describe("gateway list: saved banner", () => {
  function LocationStateProbe() {
    const location = useLocation();
    return <output data-testid="location-state">{JSON.stringify(location.state)}</output>;
  }

  it("clears the router state once shown and drops the banner on the next action", async () => {
    installFetchStub({ initialConfigs: threeGateways(), models });
    const user = userEvent.setup();
    render(
      <MemoryRouter initialEntries={[{ pathname: "/gateways", state: { savedGatewayName: "Primary" } }]}>
        <Routes>
          <Route
            path="/gateways"
            element={
              <>
                <GatewayListPage />
                <LocationStateProbe />
              </>
            }
          />
        </Routes>
      </MemoryRouter>,
    );

    expect(await screen.findByText("Primary saved.")).toBeInTheDocument();
    await waitFor(() => expect(screen.getByTestId("location-state")).toHaveTextContent("null"));
    expect(screen.getByText("Primary saved.")).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Move down Primary" }));
    expect(screen.queryByText("Primary saved.")).not.toBeInTheDocument();
  });
});

describe("new gateway default priority", () => {
  it("defaults to the highest existing priority + 1 without refetching the list", async () => {
    const api = installFetchStub({
      initialConfigs: [config(), config({ id: "gw-2", name: "Backup", priority: 3 })],
      models,
    });
    const user = userEvent.setup();
    renderApp("/gateways");

    await user.click(await screen.findByRole("link", { name: "Add a gateway" }));

    expect(await screen.findByLabelText("Priority")).toHaveValue(4);
    expect(api.requests("GET", "/api/gateway-configurations").filter((entry) => entry.url === "/api/gateway-configurations")).toHaveLength(1);
  });

  it("fetches the list when opened directly", async () => {
    installFetchStub({
      initialConfigs: [config({ priority: 2 })],
      models,
    });
    renderApp("/gateways/new");

    expect(await screen.findByLabelText("Priority")).toHaveValue(3);
  });

  it("defaults to 1 when there are no gateways", async () => {
    installFetchStub({ models });
    renderApp("/gateways/new");

    expect(await screen.findByLabelText("Priority")).toHaveValue(1);
  });
});

describe("gateway form: field errors", () => {
  it("wires aria-invalid and aria-describedby and focuses the first invalid field", async () => {
    installFetchStub({ models });
    const user = userEvent.setup();
    renderApp("/gateways/new");
    await screen.findByRole("option", { name: "Model A" });

    await user.clear(screen.getByLabelText("Priority"));
    await user.click(screen.getByRole("button", { name: "Create gateway" }));

    const name = screen.getByLabelText("Name");
    expect(name).toHaveFocus();
    expect(name).toHaveAttribute("aria-invalid", "true");
    expect(name).toHaveAccessibleDescription("Name is required.");

    const priority = screen.getByLabelText("Priority");
    expect(priority).toHaveAttribute("aria-invalid", "true");
    expect(priority).toHaveAccessibleDescription("Priority must be a whole number of 1 or greater.");

    const model = screen.getByRole("combobox", { name: "Model" });
    expect(model).toHaveAttribute("aria-invalid", "true");
    expect(model).toHaveAccessibleDescription("Model is required.");
  });

  it("describes a valid field with its hint and no aria-invalid", async () => {
    installFetchStub({ models });
    renderApp("/gateways/new");

    const priority = await screen.findByLabelText("Priority");
    expect(priority).not.toHaveAttribute("aria-invalid");
    expect(priority).toHaveAccessibleDescription("1 is the highest priority; whole numbers only.");
  });
});

describe("gateway form: provider-specific credential rows", () => {
  it("shows the anthropic-subscription credential field from the server schema", async () => {
    installFetchStub({ models });
    renderApp("/gateways/new");
    await screen.findByRole("option", { name: "Model A" });

    const token = screen.getByLabelText("oauthAccessToken");
    expect(token).toHaveAttribute("type", "password");
    expect(token).toHaveAttribute("placeholder", "e.g. sk-ant-oat01-...");
    expect(token).toHaveAccessibleDescription("Token printed by `claude setup-token`.");
    expect(screen.queryByLabelText("Key")).not.toBeInTheDocument();
  });

  it("shows the anthropic-api-key credential fields", async () => {
    installFetchStub({ models: [] });
    const user = userEvent.setup();
    renderApp("/gateways/new");
    await screen.findByRole("textbox", { name: "Model" });

    await user.selectOptions(screen.getByLabelText("Provider type"), "anthropic-api-key");
    expect(screen.getByLabelText("apiKey")).toHaveAttribute("type", "password");
    expect(screen.getByLabelText("baseUrl")).toHaveAttribute("type", "url");
    expect(screen.getByLabelText("baseUrl").closest(".credential-field")).toHaveTextContent("optional");
  });

  it("shows api-key credential fields, warns on an extra key without blocking submit", async () => {
    const api = installFetchStub({ models: [] });
    const user = userEvent.setup();
    renderApp("/gateways/new");
    await screen.findByRole("textbox", { name: "Model" });

    await user.selectOptions(screen.getByLabelText("Provider type"), "api-key");
    expect(screen.getByText("Fill in baseUrl and apiKey to load the model list.")).toBeInTheDocument();
    expect(screen.getByRole("textbox", { name: "Model" })).toHaveAttribute("placeholder", "e.g. gpt-4o-mini");

    await user.type(screen.getByLabelText("Name"), "OpenAI");
    await user.type(screen.getByRole("textbox", { name: "Model" }), "gpt-4o-mini");
    await user.type(screen.getByLabelText("baseUrl"), "https://api.openai.com");
    await user.type(screen.getByLabelText("apiKey"), "sk-secret");
    await user.click(screen.getByRole("button", { name: "Add credential" }));
    await user.type(screen.getByLabelText("Key"), "token");
    await user.type(screen.getByLabelText("Value"), "secret");
    expect(screen.getByText("api-key does not use token. It will still be saved.")).toBeInTheDocument();
    // The preview answered with an empty list: manual entry stays.
    expect(
      await screen.findByText("No model list available — enter the model ID manually (e.g. gpt-4o-mini)."),
    ).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Create gateway" }));
    await waitFor(() => expect(api.requests("POST", "/api/gateway-configurations")).toHaveLength(1));
    expect(api.requests("POST", "/api/gateway-configurations")[0].body).toMatchObject({
      credentials: { baseUrl: "https://api.openai.com", apiKey: "sk-secret", token: "secret" },
    });
  });
});

describe("gateway form: credential rows focus and names", () => {
  it("focuses the new row's key on Add and the next key or Add credential on Remove", async () => {
    installFetchStub({ models });
    const user = userEvent.setup();
    renderApp("/gateways/new");
    await screen.findByRole("option", { name: "Model A" });

    expect(screen.queryByLabelText("Key")).not.toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Add credential" }));
    expect(screen.getByLabelText("Key")).toHaveFocus();
    await user.type(screen.getByLabelText("Key"), "orgId");
    await user.click(screen.getByRole("button", { name: "Add credential" }));
    const keys = screen.getAllByLabelText("Key");
    expect(keys[1]).toHaveFocus();

    await user.click(screen.getByRole("button", { name: "Remove credential orgId" }));
    expect(screen.getAllByLabelText("Key")[0]).toHaveFocus();

    await user.click(screen.getByRole("button", { name: "Remove credential row 1" }));
    expect(screen.queryByLabelText("Key")).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Add credential" })).toHaveFocus();
  });
});

describe("unsaved changes", () => {
  function beforeUnloadPrevented(): boolean {
    const event = new Event("beforeunload", { cancelable: true });
    window.dispatchEvent(event);
    return event.defaultPrevented;
  }

  it("asks the browser to confirm leaving only once the form is dirty", async () => {
    installFetchStub({ models });
    const user = userEvent.setup();
    const { unmount } = renderApp("/gateways/new");
    await screen.findByRole("option", { name: "Model A" });

    expect(beforeUnloadPrevented()).toBe(false);
    await user.type(screen.getByLabelText("Name"), "Draft");
    expect(beforeUnloadPrevented()).toBe(true);

    unmount();
    expect(beforeUnloadPrevented()).toBe(false);
  });

  it("does not warn after a successful save", async () => {
    installFetchStub({ models });
    const user = userEvent.setup();
    renderApp("/gateways/new");
    await fillCreateForm(user, "Saved");

    await user.click(screen.getByRole("button", { name: "Create gateway" }));
    expect(await screen.findByText("Saved saved.")).toBeInTheDocument();
    expect(beforeUnloadPrevented()).toBe(false);
  });
});

describe("unknown provider types from older rows", () => {
  it("lists and edits a gateway whose provider type the UI does not know", async () => {
    const legacy = config({ id: "gw-9", name: "Legacy", providerType: "openai-legacy" });
    const api = installFetchStub({ initialConfigs: [legacy], models: [] });
    const user = userEvent.setup();
    renderApp("/gateways");

    expect(await screen.findByText(/openai-legacy/)).toBeInTheDocument();
    await user.click(screen.getByRole("link", { name: "Legacy" }));

    expect(await screen.findByLabelText("Provider type")).toHaveDisplayValue("openai-legacy");
    await screen.findByRole("textbox", { name: "Model" });
    await user.clear(screen.getByLabelText("Name"));
    await user.type(screen.getByLabelText("Name"), "Legacy renamed");
    await user.click(screen.getByRole("button", { name: "Save gateway" }));

    await waitFor(() => expect(api.requests("PUT")).toHaveLength(1));
    expect(api.requests("PUT")[0].body).toEqual({ name: "Legacy renamed" });
  });

  it("offers only the two known provider types on create", async () => {
    installFetchStub({ models });
    renderApp("/gateways/new");

    const select = await screen.findByLabelText("Provider type");
    const options = within(select).getAllByRole("option").map((option) => option.textContent);
    expect(options).toEqual(["anthropic-subscription", "anthropic-api-key", "api-key"]);
  });
});
