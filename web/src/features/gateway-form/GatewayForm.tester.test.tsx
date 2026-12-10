import { fireEvent, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";

import { ApiError } from "../../api/client";
import type { GatewayConfiguration, ModelInfo } from "../../api/types";
import { renderInDataRouter } from "../../testing/renderInDataRouter";
import { GatewayForm, type GatewayFormPayload } from "./GatewayForm";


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

beforeEach(() => {
  vi.clearAllMocks();
});

function Harness(props: {
  config?: GatewayConfiguration;
  models?: ModelInfo[];
  onSubmit(payload: GatewayFormPayload): Promise<void>;
}) {
  return (
    <GatewayForm
      config={props.config}
      fetchModels={async () => props.models ?? models}
      previewModels={async () => props.models ?? models}
      onSubmit={props.onSubmit}
      onCancel={noop}
    />
  );
}

async function waitForModels() {
  await screen.findByRole("option", { name: "Model A" });
}

describe("GatewayForm tester: credentials write-only guarantees", () => {
  it("edit without touching credentials sends NO credentials field and no providerType", async () => {
    const user = userEvent.setup();
    const onSubmit = vi.fn().mockResolvedValue(undefined);
    renderInDataRouter(<Harness config={config} onSubmit={onSubmit} />);

    await waitForModels();
    await user.click(screen.getByRole("button", { name: "Save gateway" }));

    await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1));
    const request = onSubmit.mock.calls[0][0].request as Record<string, unknown>;
    expect("credentials" in request).toBe(false);
    expect("providerType" in request).toBe(false);
    expect(request).toEqual({});
  });

  it("entering then clearing a credential row sends no credentials", async () => {
    const user = userEvent.setup();
    const onSubmit = vi.fn().mockResolvedValue(undefined);
    renderInDataRouter(<Harness config={config} onSubmit={onSubmit} />);

    await waitForModels();
    await user.click(screen.getByRole("button", { name: "Add credential" }));
    await user.type(screen.getByLabelText("Key"), "apiKey");
    await user.type(screen.getByLabelText("Value"), "test-key-123");
    await user.clear(screen.getByLabelText("Key"));
    await user.clear(screen.getByLabelText("Value"));
    await user.click(screen.getByRole("button", { name: "Save gateway" }));

    await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1));
    const request = onSubmit.mock.calls[0][0].request as Record<string, unknown>;
    expect("credentials" in request).toBe(false);
  });

  it("a key with an empty value is incomplete: submit is blocked, stored credentials kept, row error shown", async () => {
    const user = userEvent.setup();
    const onSubmit = vi.fn().mockResolvedValue(undefined);
    renderInDataRouter(<Harness config={config} onSubmit={onSubmit} />);

    await waitForModels();
    await user.click(screen.getByRole("button", { name: "Add credential" }));
    await user.type(screen.getByLabelText("Key"), "apiKey");
    expect(
      screen.getByText("Enter both a key and a value, or clear the row."),
    ).toBeInTheDocument();

    // The submit stays disabled until the row is completed or cleared, so a
    // half-entered credential replacement can never be silently dropped.
    const save = screen.getByRole("button", { name: "Save gateway" });
    expect(save).toBeDisabled();
    await user.click(save);
    expect(onSubmit).not.toHaveBeenCalled();
  });

  it("a value-only row (no key) is incomplete: submit is blocked with a row error", async () => {
    const user = userEvent.setup();
    const onSubmit = vi.fn().mockResolvedValue(undefined);
    renderInDataRouter(<Harness config={config} onSubmit={onSubmit} />);

    await waitForModels();
    await user.click(screen.getByRole("button", { name: "Add credential" }));
    await user.type(screen.getByLabelText("Value"), "test-key-123");
    expect(
      screen.getByText("Enter both a key and a value, or clear the row."),
    ).toBeInTheDocument();

    const save = screen.getByRole("button", { name: "Save gateway" });
    expect(save).toBeDisabled();
    await user.click(save);
    expect(onSubmit).not.toHaveBeenCalled();
  });

  it("a whitespace-only key with a value is incomplete: submit is blocked with a row error", async () => {
    const user = userEvent.setup();
    const onSubmit = vi.fn().mockResolvedValue(undefined);
    renderInDataRouter(<Harness config={config} onSubmit={onSubmit} />);

    await waitForModels();
    await user.click(screen.getByRole("button", { name: "Add credential" }));
    await user.type(screen.getByLabelText("Key"), "   ");
    await user.type(screen.getByLabelText("Value"), "test-key-123");
    expect(
      screen.getByText("Enter both a key and a value, or clear the row."),
    ).toBeInTheDocument();

    const save = screen.getByRole("button", { name: "Save gateway" });
    expect(save).toBeDisabled();
    await user.click(save);
    expect(onSubmit).not.toHaveBeenCalled();
  });

  it("a repeated credential key blocks submit with a row error until it is renamed", async () => {
    const user = userEvent.setup();
    const onSubmit = vi.fn().mockResolvedValue(undefined);
    renderInDataRouter(<Harness config={config} onSubmit={onSubmit} />);

    await waitForModels();
    await user.click(screen.getByRole("button", { name: "Add credential" }));
    await user.click(screen.getByRole("button", { name: "Add credential" }));
    const keys = screen.getAllByLabelText("Key");
    const values = screen.getAllByLabelText("Value");
    await user.type(keys[0], "apiKey");
    await user.type(values[0], "first");
    await user.type(keys[1], "apiKey ");
    await user.type(values[1], "second");

    expect(
      screen.getByText("Each key can be used once. Rename or remove the repeated row."),
    ).toBeInTheDocument();
    const save = screen.getByRole("button", { name: "Save gateway" });
    expect(save).toBeDisabled();
    await user.click(save);
    expect(onSubmit).not.toHaveBeenCalled();

    await user.clear(keys[1]);
    await user.type(keys[1], "orgId");
    expect(
      screen.queryByText("Each key can be used once. Rename or remove the repeated row."),
    ).not.toBeInTheDocument();
    await user.click(save);

    await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1));
    const request = onSubmit.mock.calls[0][0].request as Record<string, unknown>;
    expect(request.credentials).toEqual({ apiKey: "first", orgId: "second" });
  });

  it("removing the repeated row clears the duplicate error", async () => {
    const user = userEvent.setup();
    const onSubmit = vi.fn().mockResolvedValue(undefined);
    renderInDataRouter(<Harness config={config} onSubmit={onSubmit} />);

    await waitForModels();
    await user.click(screen.getByRole("button", { name: "Add credential" }));
    await user.click(screen.getByRole("button", { name: "Add credential" }));
    const keys = screen.getAllByLabelText("Key");
    const values = screen.getAllByLabelText("Value");
    await user.type(keys[0], "apiKey");
    await user.type(values[0], "first");
    await user.type(keys[1], "apiKey");
    await user.type(values[1], "second");
    expect(screen.getByRole("button", { name: "Save gateway" })).toBeDisabled();

    // Both rows carry the key "apiKey"; the second is the repeated one.
    await user.click(screen.getAllByRole("button", { name: "Remove credential apiKey" })[1]);
    expect(screen.getByRole("button", { name: "Save gateway" })).toBeEnabled();
  });

  it("unicode, emoji, HTML, SQL and traversal in credential keys/values travel as plain text", async () => {
    const user = userEvent.setup();
    const onSubmit = vi.fn().mockResolvedValue(undefined);
    renderInDataRouter(<Harness config={config} onSubmit={onSubmit} />);

    await waitForModels();
    await user.click(screen.getByRole("button", { name: "Add credential" }));
    await user.type(screen.getByLabelText("Key"), "clé_sécurité");
    await user.type(screen.getByLabelText("Value"), "<script>alert(1)</script>");
    await user.click(screen.getByRole("button", { name: "Add credential" }));
    await user.type(screen.getAllByLabelText("Key")[1], "injection");
    fireEvent.change(screen.getAllByLabelText("Value")[1], {
      target: { value: "x'); DROP TABLE gateways; -- 🤖 {{template}} ../etc/passwd" },
    });
    await user.click(screen.getByRole("button", { name: "Save gateway" }));

    await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1));
    const request = onSubmit.mock.calls[0][0].request as Record<string, unknown>;
    expect(request.credentials).toEqual({
      "clé_sécurité": "<script>alert(1)</script>",
      injection: "x'); DROP TABLE gateways; -- 🤖 {{template}} ../etc/passwd",
    });
  });

  it("the create payload carries the typed schema values and no blank ones", async () => {
    const user = userEvent.setup();
    const onSubmit = vi.fn().mockResolvedValue(undefined);
    renderInDataRouter(<Harness onSubmit={onSubmit} />);

    await waitForModels();
    await user.type(screen.getByLabelText("Name"), "Token only");
    await user.selectOptions(screen.getByRole("combobox", { name: "Model" }), "model-a");
    await user.type(screen.getByLabelText("oauthAccessToken"), "sk-ant-oat01-token");
    await user.click(screen.getByRole("button", { name: "Create gateway" }));

    await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1));
    const payload = onSubmit.mock.calls[0][0];
    expect(payload.kind).toBe("create");
    expect((payload.request as Record<string, unknown>).credentials).toEqual({
      oauthAccessToken: "sk-ant-oat01-token",
    });
    expect("providerType" in (payload.request as object)).toBe(true);
  });
});

describe("GatewayForm tester: client validation", () => {
  async function expectPriorityRejected(priority: string) {
    const user = userEvent.setup();
    const onSubmit = vi.fn().mockResolvedValue(undefined);
    renderInDataRouter(<Harness onSubmit={onSubmit} />);

    await waitForModels();
    await user.type(screen.getByLabelText("Name"), "Valid name");
    await user.clear(screen.getByLabelText("Priority"));
    await user.type(screen.getByLabelText("Priority"), priority);
    await user.selectOptions(screen.getByRole("combobox", { name: "Model" }), "model-a");
    await user.click(screen.getByRole("button", { name: "Create gateway" }));

    expect(await screen.findByText("Priority must be a whole number of 1 or greater.")).toBeInTheDocument();
    expect(onSubmit).not.toHaveBeenCalled();
  }

  it("rejects priority 0", async () => {
    await expectPriorityRejected("0");
  });
  it("rejects priority -1", async () => {
    await expectPriorityRejected("-1");
  });
  it("rejects priority 1.5", async () => {
    await expectPriorityRejected("1.5");
  });
  it("rejects non-numeric priority", async () => {
    await expectPriorityRejected("abc");
  });
  it("rejects an overflowing priority (Infinity)", async () => {
    await expectPriorityRejected("1e999");
  });

  it("accepts a huge but finite priority", async () => {
    const user = userEvent.setup();
    const onSubmit = vi.fn().mockResolvedValue(undefined);
    renderInDataRouter(<Harness onSubmit={onSubmit} />);

    await waitForModels();
    await user.type(screen.getByLabelText("Name"), "Big");
    await user.clear(screen.getByLabelText("Priority"));
    await user.type(screen.getByLabelText("Priority"), "999999");
    await user.type(screen.getByLabelText("oauthAccessToken"), "tok");
    await user.selectOptions(screen.getByRole("combobox", { name: "Model" }), "model-a");
    await user.click(screen.getByRole("button", { name: "Create gateway" }));

    await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1));
    expect((onSubmit.mock.calls[0][0].request as Record<string, unknown>).priority).toBe(999999);
  });

  it("rejects a whitespace-only name and trims on submit", async () => {
    const user = userEvent.setup();
    const onSubmit = vi.fn().mockResolvedValue(undefined);
    renderInDataRouter(<Harness onSubmit={onSubmit} />);

    await waitForModels();
    await user.type(screen.getByLabelText("Name"), "   ");
    await user.type(screen.getByLabelText("oauthAccessToken"), "tok");
    await user.selectOptions(screen.getByRole("combobox", { name: "Model" }), "model-a");
    await user.click(screen.getByRole("button", { name: "Create gateway" }));

    expect(await screen.findByText("Name is required.")).toBeInTheDocument();
    expect(onSubmit).not.toHaveBeenCalled();

    await user.clear(screen.getByLabelText("Name"));
    await user.type(screen.getByLabelText("Name"), "  padded  ");
    await user.click(screen.getByRole("button", { name: "Create gateway" }));

    await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1));
    expect((onSubmit.mock.calls[0][0].request as Record<string, unknown>).name).toBe("padded");
  });
});

describe("GatewayForm tester: server error rendering", () => {
  it("maps a camelCase MVC errors key onto the matching field", async () => {
    const user = userEvent.setup();
    const onSubmit = vi.fn().mockRejectedValue(
      new ApiError(400, {
        title: "Validation failed",
        errors: { modelId: ["Unknown model for this provider."] },
      }),
    );
    renderInDataRouter(<Harness config={config} onSubmit={onSubmit} />);

    await waitForModels();
    await user.click(screen.getByRole("button", { name: "Save gateway" }));

    expect(await screen.findByText("Unknown model for this provider.")).toBeInTheDocument();
  });

  it("maps a PascalCase errors key case-insensitively (Name)", async () => {
    const user = userEvent.setup();
    const onSubmit = vi.fn().mockRejectedValue(
      new ApiError(400, {
        title: "Validation failed",
        errors: { Name: ["Name is too long."] },
      }),
    );
    renderInDataRouter(<Harness config={config} onSubmit={onSubmit} />);

    await waitForModels();
    await user.click(screen.getByRole("button", { name: "Save gateway" }));

    expect(await screen.findByText("Name is too long.")).toBeInTheDocument();
  });

  it("a 502 with an empty problem shows the status fallback alert", async () => {
    const user = userEvent.setup();
    const onSubmit = vi.fn().mockRejectedValue(new ApiError(502, {}));
    renderInDataRouter(<Harness config={config} onSubmit={onSubmit} />);

    await waitForModels();
    await user.click(screen.getByRole("button", { name: "Save gateway" }));

    const alert = await screen.findByRole("alert");
    expect(alert).toHaveTextContent("Request failed with status 502");
    expect(screen.getByLabelText("Name")).toHaveValue("Anthropic");
  });
});

describe("GatewayForm tester: unknown stored modelId and ultra mode", () => {
  it("keeps an unknown stored modelId as a selectable option and preserves ultraMode via the diff PUT", async () => {
    const user = userEvent.setup();
    const onSubmit = vi.fn().mockResolvedValue(undefined);
    renderInDataRouter(
      <Harness
        config={{ ...config, modelId: "legacy-model", ultraMode: true }}
        models={models}
        onSubmit={onSubmit}
      />,
    );

    const select = await screen.findByRole("combobox", { name: "Model" });
    expect(select).toHaveValue("legacy-model");
    expect(screen.getByRole("option", { name: "legacy-model" })).toBeInTheDocument();

    const toggle = screen.getByRole("checkbox", { name: "Ultra mode" });
    expect(toggle).toBeDisabled();
    expect(screen.getByText("The selected model does not support ultra mode.")).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Save gateway" }));
    await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1));
    const request = onSubmit.mock.calls[0][0].request as Record<string, unknown>;
    expect(request.ultraMode).toBeUndefined();
    expect(request.modelId).toBeUndefined();
  });

  it("gates the ultra toggle on supportsUltraMode when a list is present", async () => {
    const user = userEvent.setup();
    renderInDataRouter(<Harness onSubmit={vi.fn()} />);

    await waitForModels();
    expect(screen.getByRole("checkbox", { name: "Ultra mode" })).toBeDisabled();
    await user.selectOptions(screen.getByRole("combobox", { name: "Model" }), "model-a");
    expect(screen.getByRole("checkbox", { name: "Ultra mode" })).toBeEnabled();
    await user.selectOptions(screen.getByRole("combobox", { name: "Model" }), "model-b");
    expect(screen.getByRole("checkbox", { name: "Ultra mode" })).toBeDisabled();
  });
});

describe("GatewayForm tester: accessibility (static)", () => {
  it("exposes labels, roles and disabled-submit state for keyboard users", async () => {
    const user = userEvent.setup();
    renderInDataRouter(<Harness onSubmit={vi.fn()} />);

    await screen.findByRole("combobox", { name: "Model" });
    for (const label of ["Name", "Provider type", "Priority", "Model", "Effort level", "Ultra mode", "oauthAccessToken"]) {
      expect(screen.getByLabelText(label), `label: ${label}`).toBeInTheDocument();
    }
    expect(screen.getByRole("button", { name: "Add credential" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Show oauthAccessToken" })).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Create gateway" }));
    const alerts = screen.getAllByRole("alert");
    expect(alerts.length).toBeGreaterThanOrEqual(2);
  });

  it("associates the Model field label with its control once models are loaded", async () => {
    renderInDataRouter(<Harness onSubmit={vi.fn()} />);

    const select = await screen.findByRole("combobox", { name: "Model" });
    expect(document.querySelector("label[for='model']")).not.toBeNull();
    expect(document.getElementById("model")).toBe(select);
  });
});
