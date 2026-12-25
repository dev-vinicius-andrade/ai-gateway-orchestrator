import { screen, waitFor, within } from "@testing-library/react";
import userEvent, { type UserEvent } from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";

import { ApiError } from "../../api/client";
import type { GatewayConfiguration, ModelInfo } from "../../api/types";
import { chooseModel, findModelOption } from "../../testing/modelCombobox";
import { renderInDataRouter } from "../../testing/renderInDataRouter";
import { GatewayForm, type GatewayFormPayload } from "./GatewayForm";

const models: ModelInfo[] = [
  { id: "model-a", name: "Model A", supportsUltraMode: true },
  { id: "model-b", name: "Model B", supportsUltraMode: false },
  { id: "model-c", name: "Model C", supportsUltraMode: false },
];

const config: GatewayConfiguration = {
  id: "gw-1",
  name: "Anthropic",
  providerType: "anthropic-subscription",
  priority: 2,
  modelId: "model-a",
  fallbackModelIds: [],
  modelMappings: [
    { match: "haiku", modelId: "model-b" },
    { match: "sonnet", modelId: "model-c" },
  ],
  effortLevel: "high",
  ultraMode: true,
  enabled: true,
  providerTypeEnabled: true,
  credentialKeys: ["oauthAccessToken"],
  baseUrl: null,
  createdAt: "2026-01-01T00:00:00Z",
  updatedAt: "2026-01-01T00:00:00Z",
};

const onSubmit = vi.fn<(payload: GatewayFormPayload) => Promise<void>>();

beforeEach(() => {
  onSubmit.mockReset();
  onSubmit.mockResolvedValue(undefined);
});

function renderForm(props: { config?: GatewayConfiguration } = {}) {
  return renderInDataRouter(
    <GatewayForm
      config={props.config}
      fetchModels={() => Promise.resolve(models)}
      previewModels={() => Promise.resolve(models)}
      onSubmit={onSubmit}
      onCancel={() => {}}
    />,
  );
}

function matchInput(): HTMLElement {
  return screen.getByLabelText("Requested model contains");
}

function modelInput(): HTMLElement {
  return screen.getByRole("combobox", { name: "Use model" });
}

function mappingRows(): string[] {
  return within(screen.getByRole("list", { name: "Model mappings in the order checked" }))
    .getAllByRole("listitem")
    .map((row) => row.textContent ?? "");
}

function addButton(): HTMLElement {
  return screen.getByRole("button", { name: "Add mapping" });
}

async function fillMapping(user: UserEvent, match: string, modelId: string) {
  if (match !== "") {
    await user.click(matchInput());
    await user.paste(match);
  }
  if (modelId !== "") {
    await user.click(modelInput());
    await user.paste(modelId);
  }
}

async function addMapping(user: UserEvent, match: string, modelId: string) {
  await fillMapping(user, match, modelId);
  await user.click(addButton());
}

async function openForm(formConfig?: GatewayConfiguration) {
  const user = userEvent.setup();
  renderForm({ config: formConfig });
  await findModelOption("Model A");
  return user;
}

async function save(user: UserEvent) {
  await user.click(screen.getByRole("button", { name: /^(Save|Create) gateway$/ }));
}

async function submittedPayload(): Promise<GatewayFormPayload> {
  await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1));
  return onSubmit.mock.calls[0][0];
}

async function fillValidCreateForm(user: UserEvent) {
  await user.type(screen.getByLabelText("Name"), "My gateway");
  await user.type(screen.getByLabelText("oauthAccessToken"), "sk-ant-oat01-token");
  await chooseModel(user, "model-a");
}

describe("GatewayForm model mappings", () => {
  it("starts empty with the hint, placeholder and empty state", async () => {
    await openForm();

    expect(screen.getByText("No mappings")).toBeInTheDocument();
    expect(matchInput()).toHaveAttribute("placeholder", "haiku");
    expect(matchInput()).toHaveAccessibleDescription(
      "When Claude Code asks for a model whose name contains this text, use another model on this gateway. Example: haiku. The first match wins; anything else uses the model above.",
    );
  });

  it("adds trimmed mappings in order and clears the add row", async () => {
    const user = await openForm();

    await addMapping(user, " haiku ", " model-b ");
    // The primary model is a valid target.
    await addMapping(user, "opus", "model-a");

    expect(screen.queryByText("No mappings")).not.toBeInTheDocument();
    expect(mappingRows()[0]).toMatch(/^1haiku → model-b/);
    expect(mappingRows()[1]).toMatch(/^2opus → model-a/);
    expect(screen.getByTitle("haiku → model-b")).toBeInTheDocument();
    expect(matchInput()).toHaveValue("");
    expect(modelInput()).toHaveValue("");
  });

  it("reorders with labelled buttons disabled at the ends, and removes", async () => {
    const user = await openForm(config);

    expect(screen.getByRole("button", { name: "Move mapping haiku up" })).toBeDisabled();
    expect(screen.getByRole("button", { name: "Move mapping sonnet down" })).toBeDisabled();

    await user.click(screen.getByRole("button", { name: "Move mapping haiku down" }));
    expect(mappingRows()[0]).toMatch(/^1sonnet/);
    await user.click(screen.getByRole("button", { name: "Move mapping haiku up" }));
    expect(mappingRows()[0]).toMatch(/^1haiku/);

    await user.click(screen.getByRole("button", { name: "Remove mapping haiku" }));
    await user.click(screen.getByRole("button", { name: "Remove mapping sonnet" }));
    expect(screen.getByText("No mappings")).toBeInTheDocument();
  });

  describe("Enter key", () => {
    it("adds from the text input instead of submitting", async () => {
      const user = await openForm(config);
      await user.type(modelInput(), "model-a");
      await user.type(matchInput(), "opus{Enter}");

      expect(mappingRows()).toHaveLength(3);
      expect(onSubmit).not.toHaveBeenCalled();
    });

    it("picks the active option while the list is open, then adds", async () => {
      const user = await openForm(config);
      await user.type(matchInput(), "opus");
      await user.type(modelInput(), "model-c{ArrowDown}{Enter}");

      expect(modelInput()).toHaveValue("model-c");
      expect(mappingRows()).toHaveLength(2);

      await user.keyboard("{Enter}");
      expect(mappingRows()[2]).toMatch(/^3opus → model-c/);
      expect(onSubmit).not.toHaveBeenCalled();
    });
  });

  describe("validation", () => {
    it.each([
      ["blank text", "   ", "model-a", "The requested model text cannot be blank.", "match"],
      ["text over 64 characters", "h".repeat(65), "model-a", "The requested model text can be at most 64 characters.", "match"],
      ["repeated text ignoring case", "HAIKU", "model-a", "HAIKU is already mapped.", "match"],
      ["a blank model", "opus", "   ", "The model to use cannot be blank.", "model"],
      ["a model over 256 characters", "opus", "m".repeat(257), "The model to use can be at most 256 characters.", "model"],
    ])("rejects %s", async (_case, match, modelId, message, invalid) => {
      const user = await openForm(config);

      await addMapping(user, match, modelId);

      expect(screen.getByRole("alert")).toHaveTextContent(message);
      const [bad, good] = invalid === "match" ? [matchInput(), modelInput()] : [modelInput(), matchInput()];
      expect(bad).toHaveAttribute("aria-invalid", "true");
      expect(good).not.toHaveAttribute("aria-invalid");
      expect(mappingRows()).toHaveLength(2);
    });

    it("accepts values at the length limits", async () => {
      const user = await openForm(config);

      await addMapping(user, "h".repeat(64), "m".repeat(256));

      expect(screen.queryByRole("alert")).not.toBeInTheDocument();
      expect(mappingRows()).toHaveLength(3);
    });

    it("stops at 10 mappings", async () => {
      const full = Array.from({ length: 10 }, (_, index) => ({ match: `m-${index}`, modelId: "model-b" }));
      const user = await openForm({ ...config, modelMappings: full });

      await addMapping(user, "opus", "model-a");

      expect(screen.getByRole("alert")).toHaveTextContent("Up to 10 model mappings.");
      expect(mappingRows()).toHaveLength(10);
    });

    it("clears the add error once the typed value changes", async () => {
      const user = await openForm(config);

      await addMapping(user, "haiku", "model-a");
      await user.type(matchInput(), "x");

      expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    });

    it.each([
      ["only the requested text", "opus", ""],
      ["only the model", "", "model-a"],
      ["both values", "opus", "model-a"],
    ])("blocks submit while %s is typed but not added", async (_case, match, modelId) => {
      const user = await openForm(config);
      await fillMapping(user, match, modelId);
      await save(user);

      expect(screen.getByRole("alert")).toHaveTextContent("Add this mapping or clear it first");
      expect(matchInput()).toHaveFocus();
      expect(onSubmit).not.toHaveBeenCalled();
    });

    it("submits once the pending text is added", async () => {
      const user = await openForm(config);
      await fillMapping(user, "opus", "model-a");
      await save(user);
      await user.click(addButton());
      expect(screen.queryByRole("alert")).not.toBeInTheDocument();
      await save(user);

      expect((await submittedPayload()).request).toEqual({
        modelMappings: [...config.modelMappings, { match: "opus", modelId: "model-a" }],
      });
    });

    it("submits once the pending text is cleared", async () => {
      const user = await openForm(config);
      await fillMapping(user, "opus", "");
      await save(user);
      await user.clear(matchInput());
      expect(screen.queryByRole("alert")).not.toBeInTheDocument();
      await save(user);

      expect((await submittedPayload()).request).toEqual({});
    });

    it("shows the server's ModelMappings error", async () => {
      onSubmit.mockRejectedValue(
        new ApiError(400, { status: 400, title: "Validation failed", errors: { ModelMappings: ["Too many mappings."] } }),
      );
      const user = await openForm(config);
      await save(user);

      expect(await screen.findByText("Too many mappings.")).toHaveAttribute("role", "alert");
      expect(matchInput()).toHaveAttribute("aria-invalid", "true");
      await waitFor(() => expect(matchInput()).toHaveFocus());
    });
  });

  describe("payloads", () => {
    it("create sends the mappings in order", async () => {
      const user = await openForm();
      await fillValidCreateForm(user);
      await addMapping(user, "haiku", "model-c");
      await addMapping(user, "opus", "model-b");
      await save(user);

      const payload = await submittedPayload();
      expect(payload.kind).toBe("create");
      expect(payload.request.modelMappings).toEqual([
        { match: "haiku", modelId: "model-c" },
        { match: "opus", modelId: "model-b" },
      ]);
    });

    it("create omits modelMappings when there are none", async () => {
      const user = await openForm();
      await fillValidCreateForm(user);
      await save(user);

      expect((await submittedPayload()).request).not.toHaveProperty("modelMappings");
    });

    it("update omits modelMappings when unchanged", async () => {
      const user = await openForm(config);
      await user.clear(screen.getByLabelText("Priority"));
      await user.type(screen.getByLabelText("Priority"), "5");
      await save(user);

      expect((await submittedPayload()).request).toEqual({ priority: 5 });
    });

    it("update sends the new order after a reorder", async () => {
      const user = await openForm(config);
      await user.click(screen.getByRole("button", { name: "Move mapping sonnet up" }));
      await save(user);

      expect((await submittedPayload()).request).toEqual({
        modelMappings: [
          { match: "sonnet", modelId: "model-c" },
          { match: "haiku", modelId: "model-b" },
        ],
      });
    });

    it("update sends [] when cleared", async () => {
      const user = await openForm(config);
      await user.click(screen.getByRole("button", { name: "Remove mapping haiku" }));
      await user.click(screen.getByRole("button", { name: "Remove mapping sonnet" }));
      await save(user);

      expect((await submittedPayload()).request).toEqual({ modelMappings: [] });
    });
  });
});
