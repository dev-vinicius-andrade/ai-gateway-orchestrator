import { act, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";

import { ApiError } from "../../api/client";
import type { Credentials, GatewayConfiguration, ModelInfo, ProviderTypeInfo } from "../../api/types";
import { renderInDataRouter } from "../../testing/renderInDataRouter";
import { GatewayForm, type GatewayFormPayload } from "./GatewayForm";

const models: ModelInfo[] = [
  { id: "model-a", name: "Model A", supportsUltraMode: true },
  { id: "model-b", name: "Model B", supportsUltraMode: false },
];

const previewMock = vi.fn<(providerType: string, credentials: Credentials) => Promise<ModelInfo[]>>();
const storedModelsMock = vi.fn<(providerType: string) => Promise<ModelInfo[]>>();
const noop = (): void => {};

beforeEach(() => {
  previewMock.mockReset();
  previewMock.mockResolvedValue(models);
  storedModelsMock.mockReset();
  storedModelsMock.mockResolvedValue(models);
});

function gateway(overrides: Partial<GatewayConfiguration> = {}): GatewayConfiguration {
  return {
    id: "gw-1",
    name: "Compatible",
    providerType: "anthropic-api-key",
    priority: 1,
    modelId: "model-a",
    effortLevel: "high",
    ultraMode: false,
    enabled: true,
    providerTypeEnabled: true,
    credentialKeys: ["apiKey", "baseUrl"],
    baseUrl: "https://compatible.example.test",
    createdAt: "2026-01-01T00:00:00Z",
    updatedAt: "2026-01-01T00:00:00Z",
    ...overrides,
  };
}

function renderForm(
  props: {
    config?: GatewayConfiguration;
    onSubmit?(payload: GatewayFormPayload): Promise<void>;
    fetchProviderTypes?: () => Promise<ProviderTypeInfo[]>;
  } = {},
) {
  const onSubmit = vi.fn(props.onSubmit ?? (() => Promise.resolve()));
  renderInDataRouter(
    <GatewayForm
      config={props.config}
      fetchModels={(type) => storedModelsMock(type)}
      previewModels={(type, credentials) => previewMock(type, credentials)}
      fetchProviderTypes={props.fetchProviderTypes}
      onSubmit={onSubmit}
      onCancel={noop}
    />,
  );
  return { onSubmit, user: userEvent.setup() };
}

function deferred<T>() {
  let resolve!: (value: T) => void;
  const promise = new Promise<T>((done) => {
    resolve = done;
  });
  return { promise, resolve };
}

describe("credential rows from the provider schema (create)", () => {
  it("renders one fixed row per schema field with label, help text and input kind", async () => {
    const { user } = renderForm();
    await user.selectOptions(screen.getByLabelText("Provider type"), "api-key");

    const baseUrl = screen.getByLabelText("baseUrl");
    expect(baseUrl).toHaveAttribute("type", "url");
    expect(baseUrl).toHaveAttribute("placeholder", "e.g. https://api.openai.com");
    expect(baseUrl).toHaveAccessibleDescription("Base URL of the OpenAI-compatible service, without /v1.");

    const apiKey = screen.getByLabelText("apiKey");
    expect(apiKey).toHaveAttribute("type", "password");
    expect(apiKey).toHaveAttribute("placeholder", "e.g. sk-...");
    expect(apiKey).toHaveAccessibleDescription("API key of that service.");

    // Schema order: baseUrl first for api-key.
    expect(baseUrl.compareDocumentPosition(apiKey) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(screen.queryByText("optional")).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /^Remove/ })).not.toBeInTheDocument();
    expect(screen.queryByLabelText("Key")).not.toBeInTheDocument();
  });

  it("tags optional fields", async () => {
    const { user } = renderForm();
    await user.selectOptions(screen.getByLabelText("Provider type"), "anthropic-api-key");

    expect(screen.getByLabelText("baseUrl").closest(".credential-field")).toHaveTextContent("optional");
    expect(screen.getByLabelText("apiKey").closest(".credential-field")).not.toHaveTextContent("optional");
  });

  it("shows and hides a secret value with a pressed-state toggle", async () => {
    const { user } = renderForm();
    const token = screen.getByLabelText("oauthAccessToken");
    const toggle = screen.getByRole("button", { name: "Show oauthAccessToken" });
    expect(toggle).toHaveAttribute("aria-pressed", "false");
    expect(toggle).toHaveTextContent("Show");

    await user.click(toggle);
    expect(token).toHaveAttribute("type", "text");
    const hide = screen.getByRole("button", { name: "Hide oauthAccessToken" });
    expect(hide).toHaveAttribute("aria-pressed", "true");
    expect(hide).toHaveTextContent("Hide");

    await user.click(hide);
    expect(token).toHaveAttribute("type", "password");
  });

  it("keeps values typed for a key with the same name when the type changes", async () => {
    const { user } = renderForm();
    await user.selectOptions(screen.getByLabelText("Provider type"), "api-key");
    await user.type(screen.getByLabelText("apiKey"), "sk-kept");
    await user.type(screen.getByLabelText("baseUrl"), "https://kept.example.test");

    await user.selectOptions(screen.getByLabelText("Provider type"), "anthropic-api-key");
    expect(screen.getByLabelText("apiKey")).toHaveValue("sk-kept");
    expect(screen.getByLabelText("baseUrl")).toHaveValue("https://kept.example.test");

    await user.selectOptions(screen.getByLabelText("Provider type"), "anthropic-subscription");
    expect(screen.queryByLabelText("apiKey")).not.toBeInTheDocument();
    expect(screen.getByLabelText("oauthAccessToken")).toHaveValue("");
  });

  it("requires every required field on submit, then clears the error as the user types", async () => {
    const { user, onSubmit } = renderForm();
    await user.type(screen.getByLabelText("Name"), "Gateway");
    await user.selectOptions(screen.getByLabelText("Provider type"), "api-key");
    await user.type(screen.getByRole("textbox", { name: "Model" }), "gpt-4o-mini");
    await user.type(screen.getByLabelText("baseUrl"), "https://api.example.test");
    await user.click(screen.getByRole("button", { name: "Create gateway" }));

    expect(await screen.findByText("Enter apiKey.")).toBeInTheDocument();
    expect(screen.queryByText("Enter baseUrl.")).not.toBeInTheDocument();
    expect(screen.getByLabelText("apiKey")).toHaveAttribute("aria-invalid", "true");
    expect(screen.getByLabelText("apiKey")).toHaveFocus();
    expect(onSubmit).not.toHaveBeenCalled();

    await user.type(screen.getByLabelText("apiKey"), "k");
    expect(screen.queryByText("Enter apiKey.")).not.toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Create gateway" }));
    await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1));
  });

  it("does not let a free row reuse a schema key", async () => {
    const { user } = renderForm();
    await user.click(screen.getByRole("button", { name: "Add credential" }));
    await user.type(screen.getByLabelText("Key"), "oauthAccessToken");
    await user.type(screen.getByLabelText("Value"), "x");

    expect(
      screen.getByText("Each key can be used once. Rename or remove the repeated row."),
    ).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Create gateway" })).toBeDisabled();
  });

  it("sends free rows next to the schema values", async () => {
    const { user, onSubmit } = renderForm();
    await screen.findByRole("option", { name: "Model A" });
    await user.type(screen.getByLabelText("Name"), "Gateway");
    await user.selectOptions(screen.getByRole("combobox", { name: "Model" }), "model-a");
    await user.type(screen.getByLabelText("oauthAccessToken"), "tok");
    await user.click(screen.getByRole("button", { name: "Add credential" }));
    await user.type(screen.getByLabelText("Key"), "orgId");
    await user.type(screen.getByLabelText("Value"), "org-1");
    await user.click(screen.getByRole("button", { name: "Create gateway" }));

    await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1));
    const payload = onSubmit.mock.calls[0][0];
    expect(payload.kind === "create" && payload.request.credentials).toEqual({ oauthAccessToken: "tok", orgId: "org-1" });
  });

  it("uses the server's schema when it loads", async () => {
    const fetchProviderTypes = () =>
      Promise.resolve<ProviderTypeInfo[]>([
        {
          providerType: "anthropic-subscription",
          enabled: true,
          credentials: [
            { key: "sessionToken", required: false, secret: true, example: "st-1", description: "From the server." },
          ],
        },
      ]);
    renderForm({ fetchProviderTypes });

    expect(await screen.findByLabelText("sessionToken")).toHaveAccessibleDescription("From the server.");
    expect(screen.queryByLabelText("oauthAccessToken")).not.toBeInTheDocument();
  });

  it("falls back to the built-in schema when the provider types request fails", async () => {
    const fetchProviderTypes = vi.fn(() => Promise.reject(new TypeError("Failed to fetch")));
    renderForm({ fetchProviderTypes });

    await waitFor(() => expect(fetchProviderTypes).toHaveBeenCalled());
    expect(screen.getByLabelText("oauthAccessToken")).toHaveAttribute("type", "password");
  });
});

describe("model list from the typed credentials (create)", () => {
  it("lists the subscription's built-in models right away, without credentials", async () => {
    renderForm();

    await screen.findByRole("option", { name: "Model A" });
    expect(previewMock).toHaveBeenCalledTimes(1);
    expect(previewMock).toHaveBeenCalledWith("anthropic-subscription", {});
  });

  it("waits for every required field, then previews once with the typed values", async () => {
    const { user } = renderForm();
    await screen.findByRole("option", { name: "Model A" });
    previewMock.mockClear();
    await user.selectOptions(screen.getByLabelText("Provider type"), "api-key");

    expect(screen.getByRole("textbox", { name: "Model" })).toBeInTheDocument();
    expect(screen.getByText("Fill in baseUrl and apiKey to load the model list.")).toBeInTheDocument();
    await user.type(screen.getByLabelText("baseUrl"), "https://api.example.test");
    expect(screen.getByText("Fill in apiKey to load the model list.")).toBeInTheDocument();
    expect(previewMock).not.toHaveBeenCalled();

    await user.type(screen.getByLabelText("apiKey"), "sk-typed");
    await screen.findByRole("option", { name: "Model A" });
    // Debounced: one call for the whole typed key, not one per keystroke.
    expect(previewMock).toHaveBeenCalledTimes(1);
    expect(previewMock).toHaveBeenCalledWith("api-key", {
      baseUrl: "https://api.example.test",
      apiKey: "sk-typed",
    });
  });

  it("includes filled optional fields in the preview", async () => {
    const { user } = renderForm();
    await user.selectOptions(screen.getByLabelText("Provider type"), "anthropic-api-key");
    await user.type(screen.getByLabelText("baseUrl"), "https://compatible.example.test");
    await user.type(screen.getByLabelText("apiKey"), "k");

    await waitFor(() =>
      expect(previewMock).toHaveBeenLastCalledWith("anthropic-api-key", {
        apiKey: "k",
        baseUrl: "https://compatible.example.test",
      }),
    );
  });

  it("waits for the debounce before asking", async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    try {
      const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime });
      renderInDataRouter(
        <GatewayForm
          previewModels={(type, credentials) => previewMock(type, credentials)}
          onSubmit={() => Promise.resolve()}
          onCancel={noop}
        />,
      );
      await user.selectOptions(screen.getByLabelText("Provider type"), "anthropic-api-key");
      previewMock.mockClear();
      await user.type(screen.getByLabelText("apiKey"), "k");

      act(() => {
        vi.advanceTimersByTime(500);
      });
      expect(previewMock).not.toHaveBeenCalled();
      await act(async () => {
        vi.advanceTimersByTime(150);
      });
      expect(previewMock).toHaveBeenCalledTimes(1);
    } finally {
      vi.useRealTimers();
    }
  });

  it("ignores a stale answer that arrives after a newer one", async () => {
    const first = deferred<ModelInfo[]>();
    previewMock.mockImplementation((_type, credentials) =>
      credentials.apiKey === "old" ? first.promise : Promise.resolve([{ id: "new-model", name: "New model", supportsUltraMode: false }]),
    );
    const { user } = renderForm();
    await user.selectOptions(screen.getByLabelText("Provider type"), "anthropic-api-key");
    await user.type(screen.getByLabelText("apiKey"), "old");
    await waitFor(() => expect(previewMock).toHaveBeenCalledWith("anthropic-api-key", { apiKey: "old" }));

    await user.clear(screen.getByLabelText("apiKey"));
    await user.type(screen.getByLabelText("apiKey"), "new");
    await screen.findByRole("option", { name: "New model" });
    await act(async () => {
      first.resolve(models);
    });

    expect(screen.getByRole("option", { name: "New model" })).toBeInTheDocument();
    expect(screen.queryByRole("option", { name: "Model A" })).not.toBeInTheDocument();
  });

  it("explains a failed list, offers manual entry and still saves", async () => {
    previewMock.mockRejectedValue(
      new ApiError(502, { status: 502, title: "Bad Gateway", detail: "HTTP 401: credentials rejected" }),
    );
    const { user, onSubmit } = renderForm();

    expect(await screen.findByText("Could not load models: HTTP 401: credentials rejected")).toBeInTheDocument();
    await user.type(screen.getByLabelText("Name"), "Gateway");
    await user.type(screen.getByRole("textbox", { name: "Model" }), "claude-manual");
    await user.type(screen.getByLabelText("oauthAccessToken"), "tok");
    await user.click(screen.getByRole("button", { name: "Create gateway" }));

    await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1));
    const payload = onSubmit.mock.calls[0][0];
    expect(payload.kind === "create" && payload.request.modelId).toBe("claude-manual");
  });

  it("keeps a typed model that the loaded list does not include", async () => {
    const { user } = renderForm();
    await user.selectOptions(screen.getByLabelText("Provider type"), "anthropic-api-key");
    await user.type(screen.getByRole("textbox", { name: "Model" }), "my-model");
    await user.type(screen.getByLabelText("apiKey"), "k");

    const select = await screen.findByRole("combobox", { name: "Model" });
    expect(select).toHaveValue("my-model");
    expect(within(select).getByRole("option", { name: "my-model" })).toBeInTheDocument();
    expect(within(select).getByRole("option", { name: "Model A" })).toBeInTheDocument();
  });
});

describe("credential rows on the edit form", () => {
  it("prefills baseUrl, marks stored secrets saved and keeps them when left empty", async () => {
    const { user, onSubmit } = renderForm({ config: gateway() });

    expect(screen.getByLabelText("baseUrl")).toHaveValue("https://compatible.example.test");
    const apiKey = screen.getByLabelText("apiKey");
    expect(apiKey).toHaveValue("");
    expect(apiKey).toHaveAttribute("placeholder", "Saved — leave empty to keep");
    expect(apiKey.closest(".credential-field")).toHaveTextContent("saved");
    expect(
      screen.getByText("Stored secrets are never shown. Leave a field empty to keep its saved value."),
    ).toBeInTheDocument();

    await screen.findByRole("option", { name: "Model A" });
    await user.clear(screen.getByLabelText("Priority"));
    await user.type(screen.getByLabelText("Priority"), "4");
    await user.click(screen.getByRole("button", { name: "Save gateway" }));
    await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1));
    expect(onSubmit).toHaveBeenCalledWith({ kind: "update", request: { priority: 4 } });
  });

  it("sends only the typed values: a new key and a changed baseUrl", async () => {
    const { user, onSubmit } = renderForm({ config: gateway() });
    await user.type(screen.getByLabelText("apiKey"), "sk-new");
    await user.clear(screen.getByLabelText("baseUrl"));
    await user.type(screen.getByLabelText("baseUrl"), "https://moved.example.test");
    await user.click(screen.getByRole("button", { name: "Save gateway" }));

    await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1));
    expect(onSubmit).toHaveBeenCalledWith({
      kind: "update",
      request: { credentials: { apiKey: "sk-new", baseUrl: "https://moved.example.test" } },
    });
  });

  it("marks a stored optional key for removal, with undo", async () => {
    const { user, onSubmit } = renderForm({ config: gateway() });
    expect(screen.queryByRole("button", { name: "Remove apiKey" })).not.toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Remove baseUrl" }));
    expect(screen.getByText("Will be removed on save")).toBeInTheDocument();
    expect(screen.queryByLabelText("baseUrl")).not.toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Undo removing baseUrl" }));
    expect(screen.getByLabelText("baseUrl")).toHaveValue("https://compatible.example.test");
    expect(screen.queryByText("Will be removed on save")).not.toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Remove baseUrl" }));
    await user.click(screen.getByRole("button", { name: "Save gateway" }));
    await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1));
    expect(onSubmit).toHaveBeenCalledWith({ kind: "update", request: { removeCredentialKeys: ["baseUrl"] } });
  });

  it("lists stored keys outside the schema as saved rows that can be removed", async () => {
    const { user, onSubmit } = renderForm({
      config: gateway({ credentialKeys: ["apiKey", "baseUrl", "orgId"] }),
    });

    const row = screen.getByText("orgId").closest(".credential-field") as HTMLElement;
    expect(row).toHaveTextContent("••••••");
    expect(row).toHaveTextContent("saved");
    expect(within(row).queryByRole("textbox")).not.toBeInTheDocument();

    await user.click(within(row).getByRole("button", { name: "Remove orgId" }));
    expect(row).toHaveTextContent("Will be removed on save");
    await user.click(within(row).getByRole("button", { name: "Undo removing orgId" }));
    expect(row).toHaveTextContent("••••••");
    await user.click(within(row).getByRole("button", { name: "Remove orgId" }));
    await user.type(screen.getByLabelText("apiKey"), "sk-new");
    await user.click(screen.getByRole("button", { name: "Save gateway" }));

    await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1));
    expect(onSubmit).toHaveBeenCalledWith({
      kind: "update",
      request: { credentials: { apiKey: "sk-new" }, removeCredentialKeys: ["orgId"] },
    });
  });

  it("requires a required key only when it is not stored", async () => {
    const { user, onSubmit } = renderForm({
      config: gateway({ providerType: "api-key", credentialKeys: ["baseUrl"] }),
    });
    await user.click(screen.getByRole("button", { name: "Save gateway" }));

    expect(await screen.findByText("Enter apiKey.")).toBeInTheDocument();
    expect(screen.queryByText("Enter baseUrl.")).not.toBeInTheDocument();
    expect(onSubmit).not.toHaveBeenCalled();
  });

  it("loads the stored-credential list first, then previews typed credentials", async () => {
    const { user } = renderForm({ config: gateway() });

    await screen.findByRole("option", { name: "Model A" });
    expect(storedModelsMock).toHaveBeenCalledWith("anthropic-api-key");
    expect(previewMock).not.toHaveBeenCalled();

    await user.type(screen.getByLabelText("apiKey"), "sk-new");
    await waitFor(() => expect(previewMock).toHaveBeenCalledTimes(1));
    // The prefilled baseUrl is stored already: only the typed key travels.
    expect(previewMock).toHaveBeenCalledWith("anthropic-api-key", { apiKey: "sk-new" });
  });
});
