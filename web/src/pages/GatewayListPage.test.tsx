import { fireEvent, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";

import type { GatewayConfiguration } from "../api/types";
import { GatewayListPage } from "./GatewayListPage";

vi.mock("../hooks/useGatewayConfigs", async (importOriginal) => {
  const actual = await importOriginal<typeof import("../hooks/useGatewayConfigs")>();
  return { ...actual, useGatewayConfigs: vi.fn(actual.useGatewayConfigs) };
});

import { useGatewayConfigs } from "../hooks/useGatewayConfigs";

function config(overrides: Partial<GatewayConfiguration> = {}): GatewayConfiguration {
  return {
    id: "gw-1",
    name: "Primary gateway",
    providerType: "anthropic-subscription",
    priority: 1,
    modelId: "claude-fable-5-2",
    fallbackModelIds: [],
    modelMappings: [],
    effortLevel: "medium",
    ultraMode: false,
    enabled: true,
    providerTypeEnabled: true,
    credentialKeys: [],
    baseUrl: null,
    createdAt: "2026-01-01T00:00:00Z",
    updatedAt: "2026-01-01T00:00:00Z",
    ...overrides,
  };
}

function renderPage() {
  return render(
    <MemoryRouter>
      <GatewayListPage />
    </MemoryRouter>,
  );
}

function mockHook(overrides: Partial<ReturnType<typeof useGatewayConfigs>> = {}) {
  const base: ReturnType<typeof useGatewayConfigs> = {
    items: null,
    isLoading: true,
    loadError: null,
    busy: false,
    busyId: null,
    actionError: null,
    reorderFailure: null,
    missingGatewayNotice: false,
    reload: vi.fn(),
    move: vi.fn(),
    moveTop: vi.fn(),
    retryLastMove: vi.fn(),
    remove: vi.fn().mockResolvedValue(true),
    replaceItem: vi.fn(),
    ...overrides,
  };
  vi.mocked(useGatewayConfigs).mockReturnValue(base);
  return base;
}

beforeEach(() => {
  vi.mocked(useGatewayConfigs).mockReset();
});

describe("GatewayListPage", () => {
  it("shows a spinner while loading", () => {
    mockHook({ isLoading: true, items: null });
    renderPage();
    expect(screen.getByRole("status")).toBeInTheDocument();
  });

  it("shows an error state with retry on load failure", async () => {
    const reload = vi.fn();
    mockHook({ isLoading: false, loadError: new Error("boom"), reload });
    renderPage();

    expect(screen.getByRole("alert")).toHaveTextContent(
      "The gateway API is not reachable",
    );
    expect(screen.getByRole("alert")).toHaveTextContent("boom");
    await userEvent.click(screen.getByRole("button", { name: "Retry" }));
    expect(reload).toHaveBeenCalled();
  });

  it("shows an empty state when there are no gateways", () => {
    mockHook({ isLoading: false, items: [] });
    renderPage();

    expect(screen.getByText("No gateways configured")).toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: "Add a gateway" }),
    ).toBeInTheDocument();
  });

  it("renders rows in priority order with the add-gateway link", () => {
    mockHook({
      isLoading: false,
      items: [config(), config({ id: "gw-2", name: "Backup", priority: 2 })],
    });
    renderPage();

    const list = screen.getByRole("list");
    expect(list.children).toHaveLength(2);
    expect(screen.getByText("Primary gateway")).toBeInTheDocument();
    expect(screen.getByText("Backup")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Add a gateway" })).toHaveAttribute(
      "href",
      "/gateways/new",
    );
  });

  it("shows the model chain with the full chain in a title", () => {
    mockHook({
      isLoading: false,
      items: [
        config({ fallbackModelIds: ["claude-opus-5-5", "claude-haiku-5"] }),
        config({ id: "gw-2", name: "Backup", priority: 2 }),
      ],
    });
    renderPage();

    const chain = "claude-fable-5-2 → claude-opus-5-5 → claude-haiku-5";
    const meta = screen.getByText(`anthropic-subscription · ${chain}`);
    expect(meta).toHaveAttribute("title", chain);
    expect(screen.getByText("anthropic-subscription · claude-fable-5-2")).toHaveAttribute("title", "claude-fable-5-2");
  });

  it("disables boundary reorder buttons", () => {
    mockHook({
      isLoading: false,
      items: [config(), config({ id: "gw-2", name: "Backup", priority: 2 })],
    });
    renderPage();

    expect(screen.getByRole("button", { name: "Move up Primary gateway" })).toBeDisabled();
    expect(screen.getByRole("button", { name: "Move down Primary gateway" })).toBeEnabled();
    expect(screen.getByRole("button", { name: "Move up Backup" })).toBeEnabled();
    expect(screen.getByRole("button", { name: "Move down Backup" })).toBeDisabled();
  });

  it("triggers a move on arrow click", async () => {
    const move = vi.fn();
    mockHook({
      isLoading: false,
      items: [config(), config({ id: "gw-2", name: "Backup", priority: 2 })],
      move,
    });
    renderPage();

    await userEvent.click(screen.getByRole("button", { name: "Move down Primary gateway" }));
    expect(move).toHaveBeenCalledWith("gw-1", "down");
  });

  it("disables all actions while a save is in flight", () => {
    mockHook({
      isLoading: false,
      busy: true,
      items: [config(), config({ id: "gw-2", name: "Backup", priority: 2 })],
    });
    renderPage();

    expect(screen.getByRole("button", { name: "Move down Primary gateway" })).toBeDisabled();
    expect(screen.getByRole("button", { name: "Delete Primary gateway" })).toBeDisabled();
  });

  it("shows the confirm dialog on delete, cancels, then deletes on confirm", async () => {
    const remove = vi.fn().mockResolvedValue(true);
    mockHook({
      isLoading: false,
      items: [config()],
      remove,
    });
    renderPage();

    await userEvent.click(screen.getByRole("button", { name: "Delete Primary gateway" }));
    const dialog = screen.getByRole("dialog");
    expect(dialog).toHaveTextContent("Delete Primary gateway?");

    await userEvent.click(screen.getByRole("button", { name: "Cancel" }));
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(remove).not.toHaveBeenCalled();

    await userEvent.click(screen.getByRole("button", { name: "Delete Primary gateway" }));
    await userEvent.click(screen.getByRole("button", { name: "Delete gateway" }));
    expect(remove).toHaveBeenCalledWith("gw-1");
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
  });

  it("shows an action error alert and the missing-gateway notice", () => {
    mockHook({
      isLoading: false,
      items: [config()],
      actionError: "network down",
      missingGatewayNotice: true,
    });
    renderPage();

    expect(screen.getByRole("alert")).toHaveTextContent("network down");
    expect(screen.getByRole("status")).toHaveTextContent(
      "That gateway was already deleted. The list has been refreshed.",
    );
  });

  it("renders empty items as no rows without crashing", () => {
    mockHook({ isLoading: false, items: null });
    renderPage();
    expect(screen.getByRole("status")).toBeInTheDocument();
  });

  it("shows the saved confirmation when navigated with state after a save", () => {
    mockHook({ isLoading: false, items: [config()] });
    render(
      <MemoryRouter
        initialEntries={[
          { pathname: "/gateways", state: { savedGatewayName: "Primary gateway" } },
        ]}
      >
        <GatewayListPage />
      </MemoryRouter>,
    );

    expect(screen.getByRole("status")).toHaveTextContent("Primary gateway saved.");
  });

  it("offers Retry reorder that re-attempts the failed move", async () => {
    const retryLastMove = vi.fn();
    mockHook({
      isLoading: false,
      items: [config()],
      actionError:
        "Reorder failed — the previous order is restored. (network down)",
      reorderFailure: { id: "gw-1", kind: "move", direction: "down" },
      retryLastMove,
    });
    renderPage();

    expect(screen.getByRole("alert")).toHaveTextContent("Reorder failed");
    await userEvent.click(screen.getByRole("button", { name: "Retry reorder" }));
    expect(retryLastMove).toHaveBeenCalledOnce();
  });

  it("traps Tab inside the delete dialog and restores focus to the delete trigger on close", async () => {
    const remove = vi.fn().mockResolvedValue(true);
    mockHook({ isLoading: false, items: [config()], remove });
    renderPage();

    const trigger = screen.getByRole("button", { name: "Delete Primary gateway" });
    await userEvent.click(trigger);
    const cancel = screen.getByRole("button", { name: "Cancel" });
    const confirm = screen.getByRole("button", { name: "Delete gateway" });

    // Initial focus lands on the first control (Cancel).
    expect(cancel).toHaveFocus();

    // Tab from the last control wraps to the first.
    confirm.focus();
    fireEvent.keyDown(confirm, { key: "Tab" });
    expect(cancel).toHaveFocus();

    // Shift+Tab from the first control wraps to the last.
    cancel.focus();
    fireEvent.keyDown(cancel, { key: "Tab", shiftKey: true });
    expect(confirm).toHaveFocus();

    // Tab while a background element is focused is pulled back inside.
    trigger.focus();
    fireEvent.keyDown(trigger, { key: "Tab" });
    expect(cancel).toHaveFocus();

    // Escape closes the dialog and focus returns to the originating button.
    fireEvent.keyDown(screen.getByRole("dialog"), { key: "Escape" });
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(trigger).toHaveFocus();
    expect(remove).not.toHaveBeenCalled();
  });
});
