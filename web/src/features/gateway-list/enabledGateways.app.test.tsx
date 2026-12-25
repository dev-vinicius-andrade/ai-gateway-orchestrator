import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";

import type { GatewayConfiguration } from "../../api/types";
import { installFetchStub, renderApp } from "../../testing/appHarness";

type Fixture = Omit<GatewayConfiguration, "enabled" | "providerTypeEnabled" | "credentialKeys" | "baseUrl"> &
  Partial<Pick<GatewayConfiguration, "enabled" | "providerTypeEnabled" | "credentialKeys" | "baseUrl">>;

/** Legacy-shaped fixture: no enable flags unless the test sets them. */
function gateway(id: string, name: string, priority: number, extra: Partial<Fixture> = {}): Fixture {
  return {
    id,
    name,
    providerType: "anthropic-api-key",
    priority,
    modelId: "claude-opus-5-5",
    fallbackModelIds: [],
    modelMappings: [],
    effortLevel: "high",
    ultraMode: false,
    createdAt: "2026-01-01T00:00:00Z",
    updatedAt: "2026-01-01T00:00:00Z",
    ...extra,
  };
}

const TYPE_OFF_NOTE =
  "anthropic-subscription is disabled in the server configuration (Gateways__EnabledProviderTypes). This gateway is not used even when enabled.";
const TYPE_OFF_LOCKED_NOTE =
  "anthropic-subscription is disabled in the server configuration (Gateways__EnabledProviderTypes). This gateway cannot be switched on until the server enables the type.";

function rowOf(name: string): HTMLElement {
  return screen.getByRole("link", { name }).closest("li") as HTMLElement;
}

function switchFor(name: string): HTMLElement {
  return screen.getByRole("switch", { name: `Enabled: ${name}` });
}

/** Waits until the row status probes settled so the next request is the PATCH. */
async function openGatewayList() {
  renderApp("/gateways");
  await screen.findByRole("heading", { name: "Routing order" });
  await waitFor(() => expect(screen.queryByText("Checking…")).not.toBeInTheDocument());
}

afterEach(() => {
  vi.unstubAllGlobals();
});

describe("gateway list: enable switch", () => {
  it("treats fixtures without the new fields as enabled and active", async () => {
    installFetchStub({ initialConfigs: [gateway("a", "Alpha", 1)] });
    await openGatewayList();

    expect(switchFor("Alpha")).toBeChecked();
    const row = rowOf("Alpha");
    expect(row).not.toHaveClass("gateway-list__item--off");
    expect(within(row).queryByText("Off")).not.toBeInTheDocument();
    expect(within(row).queryByText("Type off on server")).not.toBeInTheDocument();
  });

  it("switches a gateway off and on through PATCH and updates the row from the response", async () => {
    const user = userEvent.setup();
    const stub = installFetchStub({ initialConfigs: [gateway("a", "Alpha", 1)] });
    await openGatewayList();

    await user.click(switchFor("Alpha"));

    await waitFor(() => expect(within(rowOf("Alpha")).getByText("Off")).toBeInTheDocument());
    expect(switchFor("Alpha")).not.toBeChecked();
    expect(rowOf("Alpha")).toHaveClass("gateway-list__item--off");
    expect(stub.requests("PATCH")).toEqual([
      { method: "PATCH", url: "/api/gateway-configurations/a/enabled", body: { enabled: false } },
    ]);
    expect(stub.store.get("a")?.enabled).toBe(false);

    await user.click(switchFor("Alpha"));

    await waitFor(() => expect(switchFor("Alpha")).toBeChecked());
    expect(within(rowOf("Alpha")).queryByText("Off")).not.toBeInTheDocument();
    expect(stub.requests("PATCH").at(-1)?.body).toEqual({ enabled: true });
  });

  it("disables the switch and shows the requested value while the PATCH is pending", async () => {
    const user = userEvent.setup();
    const stub = installFetchStub({ initialConfigs: [gateway("a", "Alpha", 1)] });
    await openGatewayList();

    stub.hangNextRequest();
    await user.click(switchFor("Alpha"));

    expect(switchFor("Alpha")).toBeDisabled();
    expect(switchFor("Alpha")).not.toBeChecked();
    expect(stub.requests("PATCH")).toHaveLength(1);
  });

  it("reverts the switch and shows the ProblemDetails detail on that row when the PATCH fails", async () => {
    const user = userEvent.setup();
    installFetchStub({
      initialConfigs: [gateway("a", "Alpha", 1), gateway("b", "Beta", 2)],
      enabledStatus: 404,
      enabledProblem: { status: 404, title: "Not Found", detail: "Gateway a not found" },
    });
    await openGatewayList();

    await user.click(switchFor("Alpha"));

    const alert = await within(rowOf("Alpha")).findByRole("alert");
    expect(alert).toHaveTextContent("Gateway a not found");
    expect(switchFor("Alpha")).toBeChecked();
    expect(switchFor("Alpha")).toBeEnabled();
    expect(within(rowOf("Beta")).queryByRole("alert")).not.toBeInTheDocument();
  });

  it("shows the generic network error when the PATCH cannot reach the server", async () => {
    const user = userEvent.setup();
    installFetchStub({ initialConfigs: [gateway("a", "Alpha", 1, { enabled: false })], rejectEnabled: true });
    await openGatewayList();

    await user.click(switchFor("Alpha"));

    expect(await within(rowOf("Alpha")).findByRole("alert")).toHaveTextContent(
      "The gateway API is not reachable",
    );
    expect(switchFor("Alpha")).not.toBeChecked();
  });

  it("mutes a disabled row and labels it Off", async () => {
    installFetchStub({ initialConfigs: [gateway("a", "Alpha", 1, { enabled: false })] });
    await openGatewayList();

    const row = rowOf("Alpha");
    expect(row).toHaveClass("gateway-list__item--off");
    expect(within(row).getByText("Off")).toHaveClass("status-badge--neutral");
    expect(switchFor("Alpha")).not.toBeChecked();
  });

  it("warns when the server turns the provider type off; an on gateway can be switched off, then locks", async () => {
    const user = userEvent.setup();
    const stub = installFetchStub({
      initialConfigs: [
        gateway("a", "Alpha", 1, { providerType: "anthropic-subscription", providerTypeEnabled: false }),
      ],
    });
    await openGatewayList();

    const row = rowOf("Alpha");
    expect(within(row).getByText("Type off on server")).toHaveClass("status-badge--warn");
    expect(within(row).getByText(TYPE_OFF_NOTE)).toBeInTheDocument();
    expect(row).not.toHaveClass("gateway-list__item--off");
    expect(switchFor("Alpha")).toBeEnabled();
    expect(switchFor("Alpha")).toHaveAccessibleDescription(TYPE_OFF_NOTE);

    await user.click(switchFor("Alpha"));
    await waitFor(() => expect(stub.store.get("a")?.enabled).toBe(false));
    expect(within(rowOf("Alpha")).getByText("Off")).toBeInTheDocument();
    expect(within(rowOf("Alpha")).getByText("Type off on server")).toBeInTheDocument();
    await waitFor(() => expect(switchFor("Alpha")).toBeDisabled());
    expect(switchFor("Alpha")).not.toBeChecked();
    expect(switchFor("Alpha")).toHaveAccessibleDescription(TYPE_OFF_LOCKED_NOTE);
    expect(stub.requests("PATCH")).toHaveLength(1);
  });

  it("locks the switch of an off gateway whose provider type the server turns off", async () => {
    installFetchStub({
      initialConfigs: [
        gateway("a", "Alpha", 1, {
          providerType: "anthropic-subscription",
          providerTypeEnabled: false,
          enabled: false,
        }),
        gateway("b", "Beta", 2, { enabled: false }),
      ],
    });
    await openGatewayList();

    expect(switchFor("Alpha")).toBeDisabled();
    expect(switchFor("Alpha")).not.toBeChecked();
    expect(within(rowOf("Alpha")).getByText(TYPE_OFF_LOCKED_NOTE)).toBeInTheDocument();
    expect(switchFor("Alpha")).toHaveAccessibleDescription(TYPE_OFF_LOCKED_NOTE);
    expect(switchFor("Beta")).toBeEnabled();
    expect(switchFor("Beta")).not.toHaveAttribute("aria-describedby");
  });

  it("shows the server's ProblemDetails detail when it refuses to switch a gateway on", async () => {
    const user = userEvent.setup();
    installFetchStub({
      initialConfigs: [gateway("a", "Alpha", 1, { enabled: false })],
      enabledStatus: 400,
      enabledProblem: {
        status: 400,
        title: "Invalid gateway configuration",
        detail: "anthropic-api-key is disabled in the server configuration.",
      },
    });
    await openGatewayList();

    await user.click(switchFor("Alpha"));

    expect(await within(rowOf("Alpha")).findByRole("alert")).toHaveTextContent(
      "anthropic-api-key is disabled in the server configuration.",
    );
    expect(switchFor("Alpha")).not.toBeChecked();
  });
});

describe("new gateway form: server provider type flags", () => {
  it("labels types the server turns off and creates their gateways switched off", async () => {
    const user = userEvent.setup();
    const stub = installFetchStub({
      providerTypes: [
        { providerType: "anthropic-subscription", enabled: false },
        { providerType: "anthropic-api-key", enabled: true },
        { providerType: "api-key", enabled: true },
      ],
    });
    renderApp("/gateways/new");

    expect(
      await screen.findByRole("option", { name: "anthropic-subscription (disabled on server)" }),
    ).toBeInTheDocument();
    expect(screen.getByRole("option", { name: "api-key" })).toBeInTheDocument();
    const enabled = screen.getByRole("checkbox", { name: "Enabled" });
    expect(enabled).not.toBeChecked();
    expect(enabled).toBeDisabled();
    expect(enabled).toHaveAccessibleDescription(
      "anthropic-subscription is disabled in the server configuration. The gateway is created switched off.",
    );

    await user.type(screen.getByLabelText("Name"), "Sub");
    await user.type(await screen.findByLabelText("Model"), "claude-fable-5-2");
    await user.type(screen.getByLabelText("oauthAccessToken"), "sk-ant-oat01-token");
    await user.click(screen.getByRole("button", { name: "Create gateway" }));

    await screen.findByText("Sub saved.");
    expect(stub.requests("POST", "/api/gateway-configurations")[0].body).toMatchObject({
      providerType: "anthropic-subscription",
      enabled: false,
    });
    expect(within(rowOf("Sub")).getByText("Type off on server")).toBeInTheDocument();
    expect(switchFor("Sub")).toBeDisabled();
  });

  it("shows the server's ProblemDetails detail when it refuses the create", async () => {
    const user = userEvent.setup();
    installFetchStub({
      postStatus: 400,
      postProblem: {
        status: 400,
        title: "Invalid gateway configuration",
        detail: "anthropic-subscription is disabled in the server configuration.",
      },
    });
    renderApp("/gateways/new");

    await user.type(await screen.findByLabelText("Name"), "Sub");
    await user.type(await screen.findByLabelText("Model"), "claude-fable-5-2");
    await user.type(screen.getByLabelText("oauthAccessToken"), "sk-ant-oat01-token");
    await user.click(screen.getByRole("button", { name: "Create gateway" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "anthropic-subscription is disabled in the server configuration.",
    );
  });

  it("shows plain type names when the provider types request fails", async () => {
    installFetchStub({ providerTypesStatus: 500 });
    renderApp("/gateways/new");

    expect(await screen.findByRole("option", { name: "anthropic-subscription" })).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByText(/disabled on server/)).not.toBeInTheDocument());
  });
});

describe("dashboard: inactive gateways", () => {
  it("shows the disabled status with its detail and the highest active gateway", async () => {
    installFetchStub({
      initialConfigs: [
        gateway("a", "Alpha", 1, { enabled: false }),
        gateway("b", "Beta", 2, { providerTypeEnabled: false }),
        gateway("c", "Gamma", 3),
      ],
      routingStatuses: {
        a: { gatewayId: "a", providerType: "anthropic-api-key", status: "disabled", checkedAt: null, detail: "turned off for this gateway" },
      },
    });
    renderApp("/");

    await screen.findByRole("list", { name: "Dashboard" });
    const alpha = screen.getByRole("heading", { name: "Alpha" }).closest("li") as HTMLElement;
    expect(await within(alpha).findByText("Disabled")).toHaveClass("status-badge--neutral");
    expect(within(alpha).getByText("turned off for this gateway")).toBeInTheDocument();

    const highest = screen.getByText("Highest priority").closest(".dashboard-tile") as HTMLElement;
    expect(within(highest).getByText("Gamma")).toBeInTheDocument();
    expect(within(highest).getByText("Priority 3")).toBeInTheDocument();

    const total = screen.getByText("Gateways", { selector: ".dashboard-tile__label" })
      .closest(".dashboard-tile") as HTMLElement;
    expect(within(total).getByText("1 active, tried in priority order, 1 first.")).toBeInTheDocument();
  });

  it("says No active gateway when every gateway is off", async () => {
    installFetchStub({ initialConfigs: [gateway("a", "Alpha", 1, { enabled: false })] });
    renderApp("/");

    await screen.findByRole("list", { name: "Dashboard" });
    const highest = screen.getByText("Highest priority").closest(".dashboard-tile") as HTMLElement;
    expect(within(highest).getByText("No active gateway")).toBeInTheDocument();
    expect(within(highest).queryByText("Alpha")).not.toBeInTheDocument();
    expect(screen.getByText("0 active, tried in priority order, 1 first.")).toBeInTheDocument();
  });
});

describe("compatibility: inactive gateways", () => {
  it("badges inactive gateways and still lets their checks run", async () => {
    const user = userEvent.setup();
    const stub = installFetchStub({
      initialConfigs: [
        gateway("a", "Alpha", 1, { enabled: false }),
        gateway("b", "Beta", 2, { providerTypeEnabled: false }),
        gateway("c", "Gamma", 3),
      ],
    });
    renderApp("/compatibility");

    const alpha = await screen.findByRole("listitem", { name: "Alpha" });
    expect(within(alpha).getByText("Off")).toBeInTheDocument();
    const beta = screen.getByRole("listitem", { name: "Beta" });
    expect(within(beta).getByText("Type off on server")).toBeInTheDocument();
    const gamma = screen.getByRole("listitem", { name: "Gamma" });
    expect(within(gamma).queryByText("Off")).not.toBeInTheDocument();
    expect(within(gamma).queryByText("Type off on server")).not.toBeInTheDocument();

    const run = within(alpha).getByRole("button", { name: "Run checks" });
    expect(run).toBeEnabled();
    await user.click(run);
    await waitFor(() =>
      expect(stub.requests("POST", "/api/gateway-configurations/a/compatibility")).toHaveLength(1),
    );
  });
});
