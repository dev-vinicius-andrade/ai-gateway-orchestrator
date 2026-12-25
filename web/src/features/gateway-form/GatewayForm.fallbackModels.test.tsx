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
  fallbackModelIds: ["model-b", "model-c"],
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

function addInput(): HTMLElement {
  return screen.getByRole("combobox", { name: "Fallback models" });
}

function fallbackList(): HTMLElement {
  return screen.getByRole("list", { name: "Fallback models in the order tried" });
}

function fallbackRows(): string[] {
  return within(fallbackList())
    .getAllByRole("listitem")
    .map((row) => row.textContent ?? "");
}

async function addFallback(user: UserEvent, modelId: string) {
  await user.type(addInput(), modelId);
  await user.click(screen.getByRole("button", { name: "Add" }));
}

async function fillValidCreateForm(user: UserEvent) {
  await findModelOption("Model A");
  await user.type(screen.getByLabelText("Name"), "My gateway");
  await user.type(screen.getByLabelText("oauthAccessToken"), "sk-ant-oat01-token");
  await chooseModel(user, "model-a");
}

describe("GatewayForm fallback models", () => {
  it("starts empty with the hint and the empty state", async () => {
    renderForm();
    await findModelOption("Model A");

    expect(screen.getByText("No fallback models")).toBeInTheDocument();
    expect(
      screen.getByText(
        "Tried in order on this gateway when the model above is refused (403/404/429/unknown model). Then the next gateway.",
      ),
    ).toBeInTheDocument();
  });

  it("adds typed and picked models in order with their positions", async () => {
    const user = userEvent.setup();
    renderForm();
    await findModelOption("Model A");

    await addFallback(user, "my-custom-model");
    await user.click(addInput());
    const option = within(screen.getByRole("listbox", { name: "Models", hidden: false }))
      .getAllByRole("option")
      .find((candidate) => within(candidate).queryByText("model-b", { exact: true }) !== null);
    await user.click(option!);
    await user.click(screen.getByRole("button", { name: "Add" }));

    expect(screen.queryByText("No fallback models")).not.toBeInTheDocument();
    expect(fallbackRows()[0]).toMatch(/^1my-custom-model/);
    expect(fallbackRows()[1]).toMatch(/^2model-b/);
    expect(addInput()).toHaveValue("");
  });

  it("adds with Enter instead of submitting the form", async () => {
    const user = userEvent.setup();
    renderForm();
    await findModelOption("Model A");

    await user.type(addInput(), "typed-model");
    await user.keyboard("{Escape}");
    await user.keyboard("{Enter}");

    expect(fallbackRows()).toHaveLength(1);
    expect(onSubmit).not.toHaveBeenCalled();
  });

  it("reorders with labelled up / down buttons disabled at the ends, and removes", async () => {
    const user = userEvent.setup();
    renderForm({ config });
    await findModelOption("Model A");

    expect(screen.getByRole("button", { name: "Move model-b up" })).toBeDisabled();
    expect(screen.getByRole("button", { name: "Move model-c down" })).toBeDisabled();
    expect(screen.getByRole("button", { name: "Move model-b down" })).toBeEnabled();

    await user.click(screen.getByRole("button", { name: "Move model-b down" }));
    expect(fallbackRows()[0]).toMatch(/^1model-c/);
    expect(fallbackRows()[1]).toMatch(/^2model-b/);

    await user.click(screen.getByRole("button", { name: "Move model-b up" }));
    expect(fallbackRows()[0]).toMatch(/^1model-b/);

    await user.click(screen.getByRole("button", { name: "Remove model-b" }));
    await user.click(screen.getByRole("button", { name: "Remove model-c" }));
    expect(screen.getByText("No fallback models")).toBeInTheDocument();
  });

  describe("validation", () => {
    it("rejects a blank entry", async () => {
      const user = userEvent.setup();
      renderForm({ config });
      await findModelOption("Model A");

      await addFallback(user, "   ");

      expect(screen.getByRole("alert")).toHaveTextContent("A fallback model cannot be blank.");
      expect(fallbackRows()).toHaveLength(2);
    });

    it("rejects a case-insensitive duplicate", async () => {
      const user = userEvent.setup();
      renderForm({ config });
      await findModelOption("Model A");

      await addFallback(user, "MODEL-B");

      expect(screen.getByRole("alert")).toHaveTextContent("MODEL-B is already in the fallback list.");
      expect(addInput()).toHaveAttribute("aria-invalid", "true");
      expect(fallbackRows()).toHaveLength(2);
    });

    it("rejects the primary model", async () => {
      const user = userEvent.setup();
      renderForm({ config });
      await findModelOption("Model A");

      await addFallback(user, "Model-A");

      expect(screen.getByRole("alert")).toHaveTextContent(
        "Model-A is already the primary model. Pick a different fallback.",
      );
    });

    it("rejects an ID longer than 256 characters", async () => {
      const user = userEvent.setup();
      renderForm();
      await findModelOption("Model A");

      await user.click(addInput());
      await user.paste("m".repeat(257));
      await user.click(screen.getByRole("button", { name: "Add" }));

      expect(screen.getByRole("alert")).toHaveTextContent("A fallback model ID can be at most 256 characters.");
      expect(screen.getByText("No fallback models")).toBeInTheDocument();
    });

    it("stops at 10 entries", async () => {
      const user = userEvent.setup();
      const full = Array.from({ length: 10 }, (_, index) => `fallback-${index + 1}`);
      renderForm({ config: { ...config, fallbackModelIds: full } });
      await findModelOption("Model A");

      await addFallback(user, "fallback-11");

      expect(screen.getByRole("alert")).toHaveTextContent("Up to 10 fallback models.");
      expect(fallbackRows()).toHaveLength(10);
    });

    it("clears the add error once the typed value changes", async () => {
      const user = userEvent.setup();
      renderForm({ config });
      await findModelOption("Model A");

      await addFallback(user, "model-b");
      await user.type(addInput(), "x");

      expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    });

    it("blocks submit when the primary model becomes one of the fallbacks", async () => {
      const user = userEvent.setup();
      renderForm({ config });
      await findModelOption("Model A");

      await user.clear(screen.getByRole("combobox", { name: "Model" }));
      await user.type(screen.getByRole("combobox", { name: "Model" }), "model-c");
      await user.keyboard("{Escape}");
      await user.click(screen.getByRole("button", { name: "Save gateway" }));

      expect(await screen.findByRole("alert")).toHaveTextContent(
        "model-c is already the primary model. Pick a different fallback.",
      );
      expect(onSubmit).not.toHaveBeenCalled();
    });

    it("shows the server's FallbackModelIds error under the list", async () => {
      const user = userEvent.setup();
      onSubmit.mockRejectedValue(
        new ApiError(400, { status: 400, title: "Validation failed", errors: { FallbackModelIds: ["Too many fallback models."] } }),
      );
      renderForm({ config });
      await findModelOption("Model A");

      await addFallback(user, "model-d");
      await user.click(screen.getByRole("button", { name: "Save gateway" }));

      await waitFor(() => expect(addInput()).toHaveAttribute("aria-invalid", "true"));
      expect(screen.getAllByRole("alert").some((alert) => alert.textContent === "Too many fallback models.")).toBe(true);
    });
  });

  describe("payloads", () => {
    it("create sends the fallback models in order", async () => {
      const user = userEvent.setup();
      renderForm();
      await fillValidCreateForm(user);
      await addFallback(user, "model-c");
      await addFallback(user, "model-b");

      await user.click(screen.getByRole("button", { name: "Create gateway" }));

      await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1));
      const payload = onSubmit.mock.calls[0][0];
      expect(payload.kind).toBe("create");
      expect(payload.request).toMatchObject({ modelId: "model-a", fallbackModelIds: ["model-c", "model-b"] });
    });

    it("create omits fallbackModelIds when the list is empty", async () => {
      const user = userEvent.setup();
      renderForm();
      await fillValidCreateForm(user);

      await user.click(screen.getByRole("button", { name: "Create gateway" }));

      await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1));
      expect(onSubmit.mock.calls[0][0].request).not.toHaveProperty("fallbackModelIds");
    });

    it("update omits fallbackModelIds when the list is unchanged", async () => {
      const user = userEvent.setup();
      renderForm({ config });
      await findModelOption("Model A");
      await user.clear(screen.getByLabelText("Priority"));
      await user.type(screen.getByLabelText("Priority"), "5");

      await user.click(screen.getByRole("button", { name: "Save gateway" }));

      await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1));
      expect(onSubmit).toHaveBeenCalledWith({ kind: "update", request: { priority: 5 } });
    });

    it("update sends the new order after a reorder", async () => {
      const user = userEvent.setup();
      renderForm({ config });
      await findModelOption("Model A");
      await user.click(screen.getByRole("button", { name: "Move model-c up" }));

      await user.click(screen.getByRole("button", { name: "Save gateway" }));

      await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1));
      expect(onSubmit).toHaveBeenCalledWith({ kind: "update", request: { fallbackModelIds: ["model-c", "model-b"] } });
    });

    it("update sends [] when the list is cleared", async () => {
      const user = userEvent.setup();
      renderForm({ config });
      await findModelOption("Model A");
      await user.click(screen.getByRole("button", { name: "Remove model-b" }));
      await user.click(screen.getByRole("button", { name: "Remove model-c" }));

      await user.click(screen.getByRole("button", { name: "Save gateway" }));

      await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1));
      expect(onSubmit).toHaveBeenCalledWith({ kind: "update", request: { fallbackModelIds: [] } });
    });
  });
});
