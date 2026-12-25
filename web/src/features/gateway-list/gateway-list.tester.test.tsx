import { act, render, renderHook, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";

import { ApiError, apiClient } from "../../api/client";
import type { GatewayConfiguration } from "../../api/types";
import {
  sortGatewayConfigurations,
  useGatewayConfigs,
  type GatewayConfigClient,
} from "../../hooks/useGatewayConfigs";
import { GatewayListPage } from "../../pages/GatewayListPage";

vi.mock("../../api/client", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../../api/client")>()),
  apiClient: {
    listGatewayConfigurations: vi.fn(),
    updateGatewayConfiguration: vi.fn(),
    deleteGatewayConfiguration: vi.fn(),
  },
}));

const mockList = vi.mocked(apiClient.listGatewayConfigurations);
const mockUpdate = vi.mocked(apiClient.updateGatewayConfiguration);
const mockDelete = vi.mocked(apiClient.deleteGatewayConfiguration);

function config(overrides: Partial<GatewayConfiguration> = {}): GatewayConfiguration {
  return {
    id: "gw-1",
    name: "Gateway 1",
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

function fakeClient(
  list: GatewayConfiguration[],
  options: {
    failUpdates?: Array<{ id: string; error: unknown }>;
    failDeletes?: Array<{ id: string; error: unknown }>;
  } = {},
): GatewayConfigClient & {
  updates: Array<{ id: string; req: { priority?: number } }>;
  deletes: string[];
} {
  const failUpdates = [...(options.failUpdates ?? [])];
  const failDeletes = [...(options.failDeletes ?? [])];
  const updates: Array<{ id: string; req: { priority?: number } }> = [];
  const deletes: string[] = [];
  const server = [...list];
  return {
    updates,
    deletes,
    listGatewayConfigurations: vi.fn(() => Promise.resolve([...server])),
    updateGatewayConfiguration: vi.fn((id: string, req: { priority?: number }) => {
      updates.push({ id, req });
      const failureIndex = failUpdates.findIndex((f) => f.id === id);
      if (failureIndex !== -1) {
        const [failure] = failUpdates.splice(failureIndex, 1);
        return Promise.reject(failure.error);
      }
      const entry = server.find((c) => c.id === id);
      if (entry) entry.priority = req.priority ?? entry.priority;
      return Promise.resolve(config({ id, priority: req.priority }));
    }),
    deleteGatewayConfiguration: vi.fn((id: string) => {
      deletes.push(id);
      const failureIndex = failDeletes.findIndex((f) => f.id === id);
      if (failureIndex !== -1) {
        const [failure] = failDeletes.splice(failureIndex, 1);
        return Promise.reject(failure.error);
      }
      const index = server.findIndex((c) => c.id === id);
      if (index !== -1) server.splice(index, 1);
      return Promise.resolve();
    }),
  };
}

function renderPage() {
  return render(
    <MemoryRouter>
      <GatewayListPage />
    </MemoryRouter>,
  );
}

beforeEach(() => {
  mockList.mockReset();
  mockUpdate.mockReset();
  mockDelete.mockReset();
});

describe("WP-2 tester: deterministic ordering with duplicate priorities", () => {
  it("orders duplicate priorities by updatedAt then id, independent of input order", () => {
    const input = [
      config({ id: "z", priority: 2, updatedAt: "2026-02-01T00:00:00Z" }),
      config({ id: "a", priority: 2, updatedAt: "2026-02-01T00:00:00Z" }),
      config({ id: "m", priority: 2, updatedAt: "2026-01-01T00:00:00Z" }),
      config({ id: "q", priority: 2, updatedAt: "2026-03-01T00:00:00Z" }),
    ];
    const once = sortGatewayConfigurations(input).map((c) => c.id);
    const twice = sortGatewayConfigurations([...input].reverse()).map((c) => c.id);
    expect(once).toEqual(["m", "a", "z", "q"]);
    expect(twice).toEqual(once);
  });

  it("renders 25 rows with many tied priorities in the documented order", async () => {
    const rows = Array.from({ length: 25 }, (_, i) =>
      config({
        id: `gw-${String(i).padStart(2, "0")}`,
        name: `Gateway ${i}`,
        priority: (i % 3) + 1,
      }),
    );
    mockList.mockResolvedValue(rows);
    renderPage();

    const list = await screen.findByRole("list");
    expect(list.children).toHaveLength(25);
    const expected = [...rows].sort(
      (x, y) =>
        x.priority - y.priority ||
        x.updatedAt.localeCompare(y.updatedAt) ||
        x.id.localeCompare(y.id),
    );
    Array.from(list.children).forEach((row, index) => {
      expect(within(row as HTMLElement).getByText(expected[index].name)).toBeInTheDocument();
    });
  });

  it("handles mixed ISO timestamp shapes without crashing and stays deterministic", () => {
    const input = [
      config({ id: "offset", priority: 1, updatedAt: "2026-01-02T03:00:00+02:00" }),
      config({ id: "zulu", priority: 1, updatedAt: "2026-01-02T01:00:00Z" }),
      config({ id: "millis", priority: 1, updatedAt: "2026-01-02T00:59:59.500Z" }),
    ];
    const first = sortGatewayConfigurations(input).map((c) => c.id);
    expect(sortGatewayConfigurations([...input].reverse()).map((c) => c.id)).toEqual(first);
    // Lexical compare: "...00:59:59.500Z" < "...01:00:00Z" < "...03:00:00+02:00".
    expect(first).toEqual(["millis", "zulu", "offset"]);
  });
});

describe("WP-2 tester: malformed payloads (bug demos)", () => {
  it("documents that an item missing updatedAt corrupts the sort (silent reorder or TypeError)", () => {
    const a = config({ id: "a", updatedAt: undefined as unknown as string });
    const b = config({ id: "b" });
    // localeCompare coerces undefined to the string "undefined", so one input
    // order silently re-sorts instead of failing cleanly...
    expect(() => sortGatewayConfigurations([a, b])).not.toThrow();
    // ...while the other order throws TypeError. Thrown inside the hook's
    // load effect (no error boundary in App.tsx), that unmounts the page.
    expect(() => sortGatewayConfigurations([b, a])).toThrow(TypeError);
  });

  it("documents that a non-array list payload is not validated before sorting", () => {
    const broken = { items: [config()] } as unknown as GatewayConfiguration[];
    expect(() => sortGatewayConfigurations(broken)).toThrow(TypeError);
  });
});

describe("WP-2 tester: reorder race (second PUT fails mid-fan-out)", () => {
  it("resyncs to server state and shows an error when the second PUT of a move fails", async () => {
    const client = fakeClient(
      [
        config({ id: "a", priority: 1 }),
        config({ id: "b", priority: 2 }),
        config({ id: "c", priority: 3 }),
      ],
      { failUpdates: [{ id: "a", error: new Error("network down mid-reorder") }] },
    );
    const { result } = renderHook(() => useGatewayConfigs(client));
    await waitFor(() => expect(result.current.items).not.toBeNull());

    await act(() => result.current.move("a", "down"));

    expect(client.updates.map((u) => `${u.id}:${u.req.priority}`)).toEqual(["b:1", "a:2"]);
    await waitFor(() =>
      expect(result.current.actionError).toBe(
        "Reorder failed — the previous order is restored. (network down mid-reorder)",
      ),
    );
    await waitFor(() =>
      expect(client.listGatewayConfigurations).toHaveBeenCalledTimes(2),
    );
    // Server state after the partial failure: b=1 applied, a=1 unchanged, c=3.
    // The a/b tie breaks by identical updatedAt then id, so a stays first.
    await waitFor(() =>
      expect(result.current.items?.map((c) => c.id)).toEqual(["a", "b", "c"]),
    );
    expect(result.current.busy).toBe(false);
  });

  it("renumbers non-contiguous priorities into 1..N and PUTs every changed row", async () => {
    const client = fakeClient([
      config({ id: "a", priority: 10 }),
      config({ id: "b", priority: 25 }),
      config({ id: "c", priority: 50 }),
    ]);
    const { result } = renderHook(() => useGatewayConfigs(client));
    await waitFor(() => expect(result.current.items).not.toBeNull());

    await act(() => result.current.move("c", "up"));

    expect(result.current.items?.map((c) => c.id)).toEqual(["a", "c", "b"]);
    expect(result.current.items?.map((c) => c.priority)).toEqual([1, 2, 3]);
    expect(client.updates).toEqual([
      { id: "a", req: { priority: 1 } },
      { id: "c", req: { priority: 2 } },
      { id: "b", req: { priority: 3 } },
    ]);
  });

  it("ignores a second move issued while the first is still in flight", async () => {
    const updates: Array<{ id: string; req: { priority?: number } }> = [];
    const pending: Array<() => void> = [];
    let gateOpen = false;
    const client: GatewayConfigClient = {
      listGatewayConfigurations: vi.fn(() =>
        Promise.resolve([
          config({ id: "a", priority: 1 }),
          config({ id: "b", priority: 2 }),
          config({ id: "c", priority: 3 }),
        ]),
      ),
      updateGatewayConfiguration: vi.fn((id: string, req: { priority?: number }) => {
        updates.push({ id, req });
        if (gateOpen) {
          return Promise.resolve(config({ id, priority: req.priority }));
        }
        return new Promise<GatewayConfiguration>((resolve) => {
          pending.push(() => resolve(config({ id, priority: req.priority })));
        });
      }),
      deleteGatewayConfiguration: vi.fn(),
    };
    const { result } = renderHook(() => useGatewayConfigs(client));
    await waitFor(() => expect(result.current.items).not.toBeNull());

    let first: Promise<void> | undefined;
    act(() => {
      first = result.current.move("a", "down");
    });
    expect(result.current.busy).toBe(true);

    await act(() => result.current.move("a", "down")); // ignored while busy
    expect(updates).toHaveLength(1);

    gateOpen = true;
    pending.splice(0).forEach((release) => release());
    await act(async () => {
      await first;
    });

    expect(result.current.items?.map((c) => c.id)).toEqual(["b", "a", "c"]);
    expect(updates).toHaveLength(2);
    expect(result.current.busy).toBe(false);
  });

  it("runs the same move flow twice in a row with no leftovers", async () => {
    const client = fakeClient([
      config({ id: "a", priority: 1 }),
      config({ id: "b", priority: 2 }),
    ]);
    const { result } = renderHook(() => useGatewayConfigs(client));
    await waitFor(() => expect(result.current.items).not.toBeNull());

    await act(() => result.current.move("a", "down")); // [b, a]
    await act(() => result.current.move("b", "down")); // [a, b]
    await act(() => result.current.move("b", "up")); // [b, a]

    expect(result.current.items?.map((c) => c.id)).toEqual(["b", "a"]);
    expect(result.current.actionError).toBeNull();
    expect(result.current.busy).toBe(false);
  });
});

describe("WP-2 tester: delete edge cases", () => {
  it("keeps the row and shows the server error on a non-404 delete failure", async () => {
    const client = fakeClient(
      [config({ id: "a" }), config({ id: "b", name: "B" })],
      { failDeletes: [{ id: "a", error: new ApiError(500, { title: "Server Error" }) }] },
    );
    const { result } = renderHook(() => useGatewayConfigs(client));
    await waitFor(() => expect(result.current.items).not.toBeNull());

    await act(() => result.current.remove("a"));

    expect(result.current.actionError).toBe("Server Error");
    expect(result.current.missingGatewayNotice).toBe(false);
    expect(result.current.items?.map((c) => c.id)).toEqual(["a", "b"]);
    expect(client.listGatewayConfigurations).toHaveBeenCalledTimes(1);
  });

  it("clears a stale action error when a later delete succeeds", async () => {
    const client = fakeClient(
      [config({ id: "a" }), config({ id: "b", name: "B" })],
      { failDeletes: [{ id: "a", error: new ApiError(500, { title: "Server Error" }) }] },
    );
    const { result } = renderHook(() => useGatewayConfigs(client));
    await waitFor(() => expect(result.current.items).not.toBeNull());

    await act(() => result.current.remove("a"));
    expect(result.current.actionError).toBe("Server Error");

    await act(() => result.current.remove("b"));
    expect(result.current.actionError).toBeNull();
    expect(result.current.items?.map((c) => c.id)).toEqual(["a"]);
  });

  it("shows an unknown-error load failure when the list request rejects with a non-Error", async () => {
    const client: GatewayConfigClient = {
      ...fakeClient([]),
      listGatewayConfigurations: vi.fn(() => Promise.reject("garbage")),
    };
    const { result } = renderHook(() => useGatewayConfigs(client));

    await waitFor(() => expect(result.current.loadError).not.toBeNull());
    expect(result.current.loadError?.message).toBe("garbage");
  });

  it("stays in the loading state while the list request is pending", () => {
    const client: GatewayConfigClient = {
      ...fakeClient([]),
      listGatewayConfigurations: vi.fn(() => new Promise<GatewayConfiguration[]>(() => {})),
    };
    const { result } = renderHook(() => useGatewayConfigs(client));

    expect(result.current.isLoading).toBe(true);
    expect(result.current.items).toBeNull();
  });
});

describe("WP-2 tester: page-level integration through the real hook", () => {
  it("list page reorders and recovers when a reorder PUT fails (end to end)", async () => {
    const user = userEvent.setup();
    const rows = [
      config({ id: "a", name: "Alpha", priority: 1 }),
      config({ id: "b", name: "Bravo", priority: 2 }),
    ];
    mockList.mockResolvedValue(rows);
    mockUpdate.mockRejectedValue(new Error("network down"));
    renderPage();

    await user.click(await screen.findByRole("button", { name: "Move down Alpha" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("network down");
    // Wait for the refetch to resync the optimistic order to server order.
    await waitFor(() => {
      const list = screen.getByRole("list");
      expect(
        within(list)
          .getAllByText(/^(Alpha|Bravo)$/)
          .map((el) => el.textContent),
      ).toEqual(["Alpha", "Bravo"]);
    });
    expect(mockList).toHaveBeenCalledTimes(2);
    // The PUT loop aborts on the first failure, so only the first PUT (b) fires;
    // the server is left with duplicate priority 1 until the refetch resyncs the UI.
    expect(mockUpdate).toHaveBeenCalledTimes(1);
    expect(mockUpdate).toHaveBeenCalledWith("b", { priority: 1 });
  });

  it("confirms a delete once even if the dialog flow is repeated quickly", async () => {
    const user = userEvent.setup();
    mockList.mockResolvedValue([config({ id: "a", name: "Solo" })]);
    mockDelete.mockResolvedValue(undefined);
    renderPage();

    await user.click(await screen.findByRole("button", { name: "Delete Solo" }));
    await user.click(screen.getByRole("button", { name: "Delete gateway" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(mockDelete).toHaveBeenCalledTimes(1);
    expect(mockDelete).toHaveBeenCalledWith("a");
    expect(mockList).toHaveBeenCalledTimes(2);
  });

  it("cancels the dialog with Escape without deleting", async () => {
    const user = userEvent.setup();
    mockList.mockResolvedValue([config({ id: "a", name: "Solo" })]);
    renderPage();

    await user.click(await screen.findByRole("button", { name: "Delete Solo" }));
    const dialog = screen.getByRole("dialog");
    expect(within(dialog).getByRole("button", { name: "Cancel" })).toBeEnabled();
    expect(within(dialog).getByRole("button", { name: "Delete gateway" })).toBeEnabled();

    await user.keyboard("{Escape}");
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(mockDelete).not.toHaveBeenCalled();
  });

  it("gives every row action an accessible name and labels the priority", async () => {
    mockList.mockResolvedValue([config({ id: "a", name: "Solo", priority: 3 })]);
    renderPage();

    const list = await screen.findByRole("list");
    for (const label of ["Move up Solo", "Move down Solo", "Delete Solo"]) {
      expect(within(list).getByRole("button", { name: label })).toBeInTheDocument();
    }
    expect(within(list).getByLabelText("Priority 3")).toHaveTextContent("3");
  });
});
