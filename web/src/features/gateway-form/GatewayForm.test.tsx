import { useState } from "react";

import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";

import { ApiError } from "../../api/client";
import type { Credentials, GatewayConfiguration, ModelInfo, ProviderTypeInfo } from "../../api/types";
import { renderInDataRouter } from "../../testing/renderInDataRouter";
import { GatewayForm, type GatewayFormPayload } from "./GatewayForm";
import { chooseModel, findModelOption } from "../../testing/modelCombobox";

const previewMock = vi.fn<(providerType: string, credentials: Credentials) => Promise<ModelInfo[]>>();
const storedModelsMock = vi.fn<(providerType: string) => Promise<ModelInfo[]>>();

const models: ModelInfo[] = [
  { id: "model-a", name: "Model A", supportsUltraMode: true },
  { id: "model-b", name: "Model B", supportsUltraMode: false },
];

const config: GatewayConfiguration = {
  id: "gw-1",
  name: "Anthropic",
  providerType: "anthropic-subscription",
  priority: 2,
  modelId: "model-a",
  fallbackModelIds: [],
  modelMappings: [],
  effortLevel: "high",
  ultraMode: true,
  enabled: true,
  providerTypeEnabled: true,
  credentialKeys: ["oauthAccessToken"],
  baseUrl: null,
  createdAt: "2026-01-01T00:00:00Z",
  updatedAt: "2026-01-01T00:00:00Z",
};

const noop = (): void => {};

function providerTypesDisablingSubscription(): Promise<ProviderTypeInfo[]> {
  return Promise.resolve([
    { providerType: "anthropic-subscription", enabled: false, credentials: null },
    { providerType: "anthropic-api-key", enabled: true, credentials: null },
    { providerType: "api-key", enabled: true, credentials: null },
  ]);
}

beforeEach(() => {
  previewMock.mockReset();
  previewMock.mockResolvedValue(models);
  storedModelsMock.mockReset();
  storedModelsMock.mockResolvedValue(models);
});

function Harness(props: {
  config?: GatewayConfiguration;
  onSubmit(payload: GatewayFormPayload): Promise<void>;
}) {
  const [submitting, setSubmitting] = useState(false);
  return (
    <GatewayForm
      config={props.config}
      fetchModels={(type) => storedModelsMock(type)}
      previewModels={(type, credentials) => previewMock(type, credentials)}
      onSubmit={async (payload) => {
        setSubmitting(true);
        await props.onSubmit(payload);
        setSubmitting(false);
      }}
      onCancel={noop}
      submitting={submitting}
    />
  );
}

async function waitForModels() {
  await findModelOption("Model A");
}

async function fillValidCreateForm(user: ReturnType<typeof userEvent.setup>) {
  await waitForModels();
  await user.type(screen.getByLabelText("Name"), "My gateway");
  await user.type(screen.getByLabelText("oauthAccessToken"), "sk-ant-oat01-token");
  await user.type(screen.getByLabelText("Priority"), "3");
  await chooseModel(user, "model-a");
}

describe("GatewayForm (create)", () => {
  it("submits the full create request including credentials and providerType", async () => {
    const user = userEvent.setup();
    const onSubmit = vi.fn().mockResolvedValue(undefined);
    renderInDataRouter(<Harness onSubmit={onSubmit} />);

    await waitForModels();
    await user.type(screen.getByLabelText("Name"), "My gateway");
    await user.clear(screen.getByLabelText("Priority"));
    await user.type(screen.getByLabelText("Priority"), "3");
    await chooseModel(user, "model-a");
    await user.selectOptions(screen.getByLabelText("Provider type"), "api-key");
    await user.type(screen.getByLabelText("baseUrl"), "https://api.example.test");
    await user.type(screen.getByLabelText("apiKey"), "secret");
    await user.click(screen.getByRole("button", { name: "Create gateway" }));

    await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1));
    expect(onSubmit).toHaveBeenCalledWith({
      kind: "create",
      request: {
        name: "My gateway",
        providerType: "api-key",
        priority: 3,
        modelId: "model-a",
        effortLevel: "medium",
        ultraMode: false,
        enabled: true,
        credentials: { baseUrl: "https://api.example.test", apiKey: "secret" },
      },
    });
  });

  it("starts with Enabled on and submits enabled: false once switched off", async () => {
    const user = userEvent.setup();
    const onSubmit = vi.fn().mockResolvedValue(undefined);
    renderInDataRouter(<Harness onSubmit={onSubmit} />);

    await fillValidCreateForm(user);
    const enabled = screen.getByRole("checkbox", { name: "Enabled" });
    expect(enabled).toBeChecked();
    await user.click(enabled);
    await user.click(screen.getByRole("button", { name: "Create gateway" }));

    await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1));
    expect(onSubmit.mock.calls[0][0].request.enabled).toBe(false);
  });

  it("labels provider types the server turns off and keeps them selectable", async () => {
    const user = userEvent.setup();
    renderInDataRouter(
      <GatewayForm
        previewModels={(type, credentials) => previewMock(type, credentials)}
        fetchProviderTypes={providerTypesDisablingSubscription}
        onSubmit={vi.fn().mockResolvedValue(undefined)}
        onCancel={noop}
      />,
    );

    const option = await screen.findByRole("option", {
      name: "anthropic-subscription (disabled on server)",
    });
    expect(option).not.toBeDisabled();
    expect(screen.getByRole("option", { name: "api-key" })).toBeInTheDocument();
    await user.selectOptions(screen.getByLabelText("Provider type"), "anthropic-api-key");
    await user.selectOptions(screen.getByLabelText("Provider type"), "anthropic-subscription");
    expect(screen.getByLabelText("Provider type")).toHaveValue("anthropic-subscription");
  });

  it("forces Enabled off for a type the server turns off and restores it for an enabled type", async () => {
    const user = userEvent.setup();
    const onSubmit = vi.fn().mockResolvedValue(undefined);
    renderInDataRouter(
      <GatewayForm
        previewModels={(type, credentials) => previewMock(type, credentials)}
        fetchProviderTypes={providerTypesDisablingSubscription}
        onSubmit={onSubmit}
        onCancel={noop}
      />,
    );

    await screen.findByRole("option", { name: "anthropic-subscription (disabled on server)" });
    const enabled = screen.getByRole("checkbox", { name: "Enabled" });
    expect(enabled).not.toBeChecked();
    expect(enabled).toBeDisabled();
    expect(enabled).toHaveAccessibleDescription(
      "anthropic-subscription is disabled in the server configuration. The gateway is created switched off.",
    );

    await user.selectOptions(screen.getByLabelText("Provider type"), "anthropic-api-key");
    expect(enabled).toBeChecked();
    expect(enabled).toBeEnabled();
    expect(enabled).not.toHaveAttribute("aria-describedby");
    expect(screen.queryByText(/is disabled in the server configuration/)).not.toBeInTheDocument();

    await user.selectOptions(screen.getByLabelText("Provider type"), "anthropic-subscription");
    await fillValidCreateForm(user);
    await user.click(screen.getByRole("button", { name: "Create gateway" }));

    await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1));
    expect(onSubmit.mock.calls[0][0].request).toMatchObject({
      providerType: "anthropic-subscription",
      enabled: false,
    });
  });

  it("shows plain provider type names when the provider types request fails", async () => {
    const fetchProviderTypes = vi.fn().mockRejectedValue(new TypeError("Failed to fetch"));
    renderInDataRouter(
      <GatewayForm
        previewModels={(type, credentials) => previewMock(type, credentials)}
        fetchProviderTypes={fetchProviderTypes}
        onSubmit={vi.fn().mockResolvedValue(undefined)}
        onCancel={noop}
      />,
    );

    await waitFor(() => expect(fetchProviderTypes).toHaveBeenCalled());
    await waitForModels();
    expect(screen.getByRole("option", { name: "anthropic-subscription" })).toBeInTheDocument();
    expect(screen.queryByText(/disabled on server/)).not.toBeInTheDocument();
  });

  it("shows validation errors and does not submit when fields are missing", async () => {
    const user = userEvent.setup();
    const onSubmit = vi.fn().mockResolvedValue(undefined);
    renderInDataRouter(<Harness onSubmit={onSubmit} />);

    await user.click(screen.getByRole("button", { name: "Create gateway" }));

    expect(await screen.findByText("Name is required.")).toBeInTheDocument();
    expect(screen.getByText("Model is required.")).toBeInTheDocument();
    expect(onSubmit).not.toHaveBeenCalled();
  });

  it("disables ultra mode for a model that does not support it", async () => {
    const user = userEvent.setup();
    renderInDataRouter(<Harness onSubmit={vi.fn()} />);

    await waitForModels();
    await chooseModel(user, "model-b");

    const toggle = screen.getByRole("checkbox", { name: "Ultra mode" });
    expect(toggle).toBeDisabled();
    expect(screen.getByText("The selected model does not support ultra mode.")).toBeInTheDocument();
  });

  it("leaves ultra mode free when the model list falls back to manual entry", async () => {
    previewMock.mockRejectedValue(new Error("down"));
    renderInDataRouter(<Harness onSubmit={vi.fn()} />);

    const toggle = await screen.findByRole("checkbox", { name: "Ultra mode" });
    expect(toggle).toBeEnabled();
  });

  it("surfaces ProblemDetails errors map on the matching field", async () => {
    const user = userEvent.setup();
    const onSubmit = vi.fn().mockRejectedValue(
      new ApiError(400, {
        title: "Validation failed",
        errors: { Priority: ["Priority must be at least 1."] },
      }),
    );
    renderInDataRouter(<Harness onSubmit={onSubmit} />);

    await fillValidCreateForm(user);
    await user.click(screen.getByRole("button", { name: "Create gateway" }));

    expect(await screen.findByText("Priority must be at least 1.")).toBeInTheDocument();
  });
});

describe("GatewayForm (edit)", () => {
  it("renders providerType read-only and prefills fields from the config", () => {
    renderInDataRouter(<Harness config={config} onSubmit={vi.fn()} />);

    const provider = screen.getByLabelText("Provider type") as HTMLSelectElement;
    expect(provider).toBeDisabled();
    expect(provider).toHaveValue("anthropic-subscription");
    expect(screen.getByLabelText("Name")).toHaveValue("Anthropic");
    expect(screen.getByLabelText("Priority")).toHaveValue(2);
  });

  it("shows the write-only credentials note and starts empty", () => {
    renderInDataRouter(<Harness config={config} onSubmit={vi.fn()} />);

    expect(
      screen.getByText("Stored secrets are never shown. Leave a field empty to keep its saved value."),
    ).toBeInTheDocument();
    expect(screen.queryByText(/Saving replaces all stored credentials/)).not.toBeInTheDocument();
    expect(screen.getByLabelText("oauthAccessToken")).toHaveValue("");
    expect(screen.queryByLabelText("Key")).not.toBeInTheDocument();
  });

  it("PUTs only the changed fields and omits credentials untouched", async () => {
    const user = userEvent.setup();
    const onSubmit = vi.fn().mockResolvedValue(undefined);
    renderInDataRouter(<Harness config={config} onSubmit={onSubmit} />);

    await waitForModels();
    await user.clear(screen.getByLabelText("Priority"));
    await user.type(screen.getByLabelText("Priority"), "5");
    await user.click(screen.getByRole("button", { name: "Save gateway" }));

    await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1));
    expect(onSubmit).toHaveBeenCalledWith({
      kind: "update",
      request: { priority: 5 },
    });
  });

  it("shows the stored Enabled value and sends enabled when it changes", async () => {
    const user = userEvent.setup();
    const onSubmit = vi.fn().mockResolvedValue(undefined);
    renderInDataRouter(<Harness config={{ ...config, enabled: false }} onSubmit={onSubmit} />);

    await waitForModels();
    const enabled = screen.getByRole("checkbox", { name: "Enabled" });
    expect(enabled).not.toBeChecked();
    await user.click(enabled);
    await user.click(screen.getByRole("button", { name: "Save gateway" }));

    await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1));
    expect(onSubmit).toHaveBeenCalledWith({ kind: "update", request: { enabled: true } });
  });

  it("labels the locked provider type when the server turns it off", () => {
    renderInDataRouter(
      <Harness config={{ ...config, providerTypeEnabled: false }} onSubmit={vi.fn()} />,
    );
    expect(
      screen.getByRole("option", { name: "anthropic-subscription (disabled on server)" }),
    ).toBeInTheDocument();
  });

  it("locks Enabled off for a stored-off gateway whose type the server turns off", async () => {
    const user = userEvent.setup();
    const onSubmit = vi.fn().mockResolvedValue(undefined);
    renderInDataRouter(
      <Harness config={{ ...config, enabled: false, providerTypeEnabled: false }} onSubmit={onSubmit} />,
    );

    await waitForModels();
    const enabled = screen.getByRole("checkbox", { name: "Enabled" });
    expect(enabled).not.toBeChecked();
    expect(enabled).toBeDisabled();
    expect(enabled).toHaveAccessibleDescription(
      "anthropic-subscription is disabled in the server configuration. This gateway cannot be switched on until the server enables the type.",
    );

    await user.clear(screen.getByLabelText("Priority"));
    await user.type(screen.getByLabelText("Priority"), "4");
    await user.click(screen.getByRole("button", { name: "Save gateway" }));

    await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1));
    expect(onSubmit).toHaveBeenCalledWith({ kind: "update", request: { priority: 4 } });
  });

  it("lets a stored-on gateway of a type the server turns off be switched off", async () => {
    const user = userEvent.setup();
    const onSubmit = vi.fn().mockResolvedValue(undefined);
    renderInDataRouter(<Harness config={{ ...config, providerTypeEnabled: false }} onSubmit={onSubmit} />);

    await waitForModels();
    const enabled = screen.getByRole("checkbox", { name: "Enabled" });
    expect(enabled).toBeChecked();
    expect(enabled).toBeEnabled();
    expect(enabled).toHaveAccessibleDescription(/anthropic-subscription is disabled in the server configuration/);

    await user.click(enabled);
    await user.click(screen.getByRole("button", { name: "Save gateway" }));

    await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1));
    expect(onSubmit).toHaveBeenCalledWith({ kind: "update", request: { enabled: false } });
  });

  it("shows the server's ProblemDetails detail when it refuses to switch the gateway on", async () => {
    const user = userEvent.setup();
    const onSubmit = vi.fn().mockRejectedValue(
      new ApiError(400, {
        title: "Invalid gateway configuration",
        detail: "anthropic-subscription is disabled in the server configuration.",
      }),
    );
    renderInDataRouter(<Harness config={{ ...config, enabled: false }} onSubmit={onSubmit} />);

    await waitForModels();
    await user.click(screen.getByRole("checkbox", { name: "Enabled" }));
    await user.click(screen.getByRole("button", { name: "Save gateway" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "anthropic-subscription is disabled in the server configuration.",
    );
  });

  it("includes credentials in the update only when new values were entered", async () => {
    const user = userEvent.setup();
    const onSubmit = vi.fn().mockResolvedValue(undefined);
    renderInDataRouter(<Harness config={config} onSubmit={onSubmit} />);

    await waitForModels();
    await user.type(screen.getByLabelText("oauthAccessToken"), "replaced");
    await user.click(screen.getByRole("button", { name: "Save gateway" }));

    await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1));
    expect(onSubmit).toHaveBeenCalledWith({
      kind: "update",
      request: { credentials: { oauthAccessToken: "replaced" } },
    });
  });

  it("shows the form-level error for a ProblemDetails without an errors map", async () => {
    const user = userEvent.setup();
    const onSubmit = vi.fn().mockRejectedValue(
      new ApiError(409, { title: "Conflict", detail: "Name already exists" }),
    );
    renderInDataRouter(<Harness config={config} onSubmit={onSubmit} />);

    await waitForModels();
    await user.click(screen.getByRole("button", { name: "Save gateway" }));

    expect(await screen.findByText("Name already exists")).toBeInTheDocument();
  });
});
