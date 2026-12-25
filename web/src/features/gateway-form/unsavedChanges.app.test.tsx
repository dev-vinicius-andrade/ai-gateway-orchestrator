import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";

import type { ModelInfo } from "../../api/types";
import { installFetchStub, renderApp, type GatewayFixture } from "../../testing/appHarness";
import { chooseModel, findModelOption } from "../../testing/modelCombobox";

const models: ModelInfo[] = [
  { id: "model-a", name: "Model A", supportsUltraMode: true },
];

const primary: GatewayFixture = {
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
};

afterEach(() => {
  vi.unstubAllGlobals();
});

async function openEditForm() {
  installFetchStub({ initialConfigs: [primary], models });
  const user = userEvent.setup();
  const { router } = renderApp("/gateways/gw-1/edit");
  await findModelOption("Model A");
  return { user, router };
}

async function makeDirty(user: ReturnType<typeof userEvent.setup>) {
  await user.clear(screen.getByLabelText("Priority"));
  await user.type(screen.getByLabelText("Priority"), "4");
}

function discardDialog() {
  return screen.getByRole("dialog", { name: "Discard changes?" });
}

describe("unsaved changes guard on in-app navigation", () => {
  it("asks before leaving a dirty edit form through a nav link", async () => {
    const { user, router } = await openEditForm();
    await makeDirty(user);

    await user.click(screen.getByRole("link", { name: "History" }));

    const dialog = discardDialog();
    expect(dialog).toHaveTextContent("You have unsaved changes to Primary.");
    expect(within(dialog).getByRole("button", { name: "Keep editing" })).toHaveFocus();
    expect(router.state.location.pathname).toBe("/gateways/gw-1/edit");
  });

  it("Keep editing stays on the form with the typed values intact", async () => {
    const { user, router } = await openEditForm();
    await makeDirty(user);
    await user.click(screen.getByRole("link", { name: "Dashboard" }));

    await user.click(within(discardDialog()).getByRole("button", { name: "Keep editing" }));

    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(router.state.location.pathname).toBe("/gateways/gw-1/edit");
    expect(screen.getByLabelText("Priority")).toHaveValue(4);
  });

  it("Escape keeps editing", async () => {
    const { user, router } = await openEditForm();
    await makeDirty(user);
    await user.click(screen.getByRole("link", { name: "Dashboard" }));
    discardDialog();

    await user.keyboard("{Escape}");

    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(router.state.location.pathname).toBe("/gateways/gw-1/edit");
    expect(screen.getByLabelText("Priority")).toHaveValue(4);
  });

  it("Discard continues to the requested page", async () => {
    const { user, router } = await openEditForm();
    await makeDirty(user);
    await user.click(screen.getByRole("link", { name: "History" }));

    await user.click(within(discardDialog()).getByRole("button", { name: "Discard" }));

    await waitFor(() => expect(router.state.location.pathname).toBe("/history"));
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
  });

  it("navigates without a prompt when nothing changed", async () => {
    const { user, router } = await openEditForm();

    await user.click(screen.getByRole("link", { name: "History" }));

    await waitFor(() => expect(router.state.location.pathname).toBe("/history"));
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
  });

  it("does not prompt on the redirect after a successful save", async () => {
    const { user, router } = await openEditForm();
    await makeDirty(user);

    await user.click(screen.getByRole("button", { name: "Save gateway" }));

    await waitFor(() => expect(router.state.location.pathname).toBe("/gateways"));
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(await screen.findByText("Primary saved.")).toBeInTheDocument();
  });

  it("names 'this gateway' when a new gateway has no name yet", async () => {
    installFetchStub({ initialConfigs: [primary], models });
    const user = userEvent.setup();
    renderApp("/gateways/new");
    await findModelOption("Model A");
    await chooseModel(user, "model-a");

    await user.click(screen.getByRole("link", { name: "Gateways" }));

    expect(discardDialog()).toHaveTextContent("You have unsaved changes to this gateway.");
  });

  it("also asks when the form's Cancel button leaves a dirty form", async () => {
    const { user, router } = await openEditForm();
    await makeDirty(user);

    await user.click(screen.getByRole("button", { name: "Cancel" }));

    expect(discardDialog()).toBeInTheDocument();
    expect(router.state.location.pathname).toBe("/gateways/gw-1/edit");
  });
});

describe("unsaved changes include the fallback models", () => {
  it("adding a fallback model marks the form dirty", async () => {
    const { user, router } = await openEditForm();
    await user.type(screen.getByRole("combobox", { name: "Fallback models" }), "model-b");
    await user.click(screen.getByRole("button", { name: "Add" }));

    await user.click(screen.getByRole("link", { name: "History" }));

    expect(discardDialog()).toBeInTheDocument();
    expect(router.state.location.pathname).toBe("/gateways/gw-1/edit");
  });

  it("removing every added fallback model leaves the form clean", async () => {
    const { user, router } = await openEditForm();
    await user.type(screen.getByRole("combobox", { name: "Fallback models" }), "model-b");
    await user.click(screen.getByRole("button", { name: "Add" }));
    await user.click(screen.getByRole("button", { name: "Remove model-b" }));

    await user.click(screen.getByRole("link", { name: "History" }));

    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    await waitFor(() => expect(router.state.location.pathname).toBe("/history"));
  });
});

describe("unsaved changes include the model mappings", () => {
  async function typeMapping(user: ReturnType<typeof userEvent.setup>) {
    await user.type(screen.getByLabelText("Requested model contains"), "haiku");
    await user.type(screen.getByLabelText("Use model"), "model-b");
  }

  it.each([
    ["an added mapping", true],
    ["unadded text", false],
  ])("%s marks the form dirty", async (_case, added) => {
    const { user, router } = await openEditForm();
    await typeMapping(user);
    if (added) await user.click(screen.getByRole("button", { name: "Add mapping" }));

    await user.click(screen.getByRole("link", { name: "History" }));

    expect(discardDialog()).toBeInTheDocument();
    expect(router.state.location.pathname).toBe("/gateways/gw-1/edit");
  });

  it("removing every added mapping leaves the form clean", async () => {
    const { user, router } = await openEditForm();
    await typeMapping(user);
    await user.click(screen.getByRole("button", { name: "Add mapping" }));
    await user.click(screen.getByRole("button", { name: "Remove mapping haiku" }));

    await user.click(screen.getByRole("link", { name: "History" }));

    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    await waitFor(() => expect(router.state.location.pathname).toBe("/history"));
  });
});
