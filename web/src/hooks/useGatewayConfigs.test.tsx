import { act, renderHook, waitFor } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";

import type { GatewayConfiguration } from "../api/types";
import { ApiError } from "../api/client";
import {
  sortGatewayConfigurations,
  useGatewayConfigs,
  type GatewayConfigClient,
} from "./useGatewayConfigs";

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
  list: GatewayConfiguration[] = [],
): GatewayConfigClient & {
  updates: Array<{ id: string; req: { priority?: number } }>;
  deletes: string[];
} {
  const updates: Array<{ id: string; req: { priority?: number } }> = [];
  const deletes: string[] = [];
  return {
    updates,
    deletes,
    listGatewayConfigurations: vi.fn(() => Promise.resolve(list)),
    updateGatewayConfiguration: vi.fn((id: string, req: { priority?: number }) => {
      updates.push({ id, req });
      return Promise.resolve(config({ id }));
    }),
    deleteGatewayConfiguration: vi.fn((id: string) => {
      deletes.push(id);
      const index = list.findIndex((entry) => entry.id === id);
      if (index !== -1) list.splice(index, 1);
      return Promise.resolve();
    }),
  };
}

describe("sortGatewayConfigurations", () => {
  it("sorts by priority ascending", () => {
    const sorted = sortGatewayConfigurations([
      config({ id: "b", priority: 3 }),
      config({ id: "a", priority: 1 }),
    ]);
    expect(sorted.map((c) => c.id)).toEqual(["a", "b"]);
  });

  it("breaks priority ties by updatedAt then id", () => {
    const sorted = sortGatewayConfigurations([
      config({ id: "z", updatedAt: "2026-03-01T00:00:00Z" }),
      config({ id: "m", updatedAt: "2026-02-01T00:00:00Z" }),
      config({ id: "a", updatedAt: "2026-02-01T00:00:00Z" }),
    ]);
    expect(sorted.map((c) => c.id)).toEqual(["a", "m", "z"]);
  });

  it("does not mutate the input array", () => {
    const input = [config({ priority: 2 }), config({ id: "b", priority: 1 })];
    sortGatewayConfigurations(input);
    expect(input.map((c) => c.priority)).toEqual([2, 1]);
  });
});

describe("useGatewayConfigs", () => {
  it("loads and sorts items by priority", async () => {
    const client = fakeClient([
      config({ id: "low", priority: 5 }),
      config({ id: "high", priority: 1 }),
    ]);
    const { result } = renderHook(() => useGatewayConfigs(client));

    await waitFor(() => expect(result.current.items).not.toBeNull());
    expect(result.current.items?.map((c) => c.id)).toEqual(["high", "low"]);
    expect(result.current.loadError).toBeNull();
  });

  it("moves a row down and PUTs only changed priorities", async () => {
    const client = fakeClient([
      config({ id: "a", priority: 1 }),
      config({ id: "b", priority: 2 }),
      config({ id: "c", priority: 3 }),
    ]);
    const { result } = renderHook(() => useGatewayConfigs(client));
    await waitFor(() => expect(result.current.items).not.toBeNull());

    await act(() => result.current.move("a", "down"));

    expect(result.current.items?.map((c) => c.id)).toEqual(["b", "a", "c"]);
    expect(result.current.items?.map((c) => c.priority)).toEqual([1, 2, 3]);
    expect(client.updates).toEqual([
      { id: "b", req: { priority: 1 } },
      { id: "a", req: { priority: 2 } },
    ]);
  });

  it("reverts the optimistic order and surfaces an error when a PUT fails", async () => {
    const client = fakeClient([
      config({ id: "a", priority: 1 }),
      config({ id: "b", priority: 2 }),
    ]);
    vi.mocked(client.updateGatewayConfiguration).mockRejectedValueOnce(
      new Error("network down"),
    );
    const { result } = renderHook(() => useGatewayConfigs(client));
    await waitFor(() => expect(result.current.items).not.toBeNull());

    await act(() => result.current.move("a", "down"));

    await waitFor(() =>
      expect(result.current.actionError).toBe(
        "Reorder failed — the previous order is restored. (network down)",
      ),
    );
    await waitFor(() =>
      expect(result.current.items?.map((c) => c.id)).toEqual(["a", "b"]),
    );
    expect(client.listGatewayConfigurations).toHaveBeenCalledTimes(2);
    expect(result.current.busy).toBe(false);
  });

  it("moves a row to the top and PUTs every changed priority", async () => {
    const client = fakeClient([
      config({ id: "a", priority: 1 }),
      config({ id: "b", priority: 2 }),
      config({ id: "c", priority: 3 }),
    ]);
    const { result } = renderHook(() => useGatewayConfigs(client));
    await waitFor(() => expect(result.current.items).not.toBeNull());

    await act(() => result.current.moveTop("c"));

    expect(result.current.items?.map((c) => c.id)).toEqual(["c", "a", "b"]);
    expect(result.current.items?.map((c) => c.priority)).toEqual([1, 2, 3]);
    expect(client.updates).toEqual([
      { id: "c", req: { priority: 1 } },
      { id: "a", req: { priority: 2 } },
      { id: "b", req: { priority: 3 } },
    ]);
  });

  it("retryLastMove re-issues the last failed move", async () => {
    const client = fakeClient([
      config({ id: "a", priority: 1 }),
      config({ id: "b", priority: 2 }),
    ]);
    vi.mocked(client.updateGatewayConfiguration).mockRejectedValueOnce(
      new Error("network down"),
    );
    const { result } = renderHook(() => useGatewayConfigs(client));
    await waitFor(() => expect(result.current.items).not.toBeNull());

    await act(() => result.current.move("a", "down"));
    await waitFor(() => expect(result.current.reorderFailure).not.toBeNull());
    // The failure refetch resyncs the UI to server order before a retry.
    await waitFor(() =>
      expect(result.current.items?.map((c) => c.id)).toEqual(["a", "b"]),
    );

    await act(() => result.current.retryLastMove());

    // mockRejectedValueOnce bypasses the recording impl on the failed call,
    // so the log holds only the retry's PUTs: b→1 then a→2.
    expect(client.updates).toEqual([
      { id: "b", req: { priority: 1 } },
      { id: "a", req: { priority: 2 } },
    ]);
    await waitFor(() =>
      expect(result.current.items?.map((c) => c.id)).toEqual(["b", "a"]),
    );
    expect(result.current.actionError).toBeNull();
  });

  it("serializes concurrent moves (one busy at a time)", async () => {
    const client = fakeClient([
      config({ id: "a", priority: 1 }),
      config({ id: "b", priority: 2 }),
      config({ id: "c", priority: 3 }),
    ]);
    const { result } = renderHook(() => useGatewayConfigs(client));
    await waitFor(() => expect(result.current.items).not.toBeNull());

    await act(() => result.current.move("a", "down"));
    await act(() => result.current.move("a", "down"));

    expect(result.current.items?.map((c) => c.id)).toEqual(["b", "c", "a"]);
  });

  it("deletes an item and refreshes", async () => {
    const client = fakeClient([
      config({ id: "a", priority: 1 }),
      config({ id: "b", priority: 2 }),
    ]);
    const { result } = renderHook(() => useGatewayConfigs(client));
    await waitFor(() => expect(result.current.items).not.toBeNull());

    await act(() => result.current.remove("a"));

    expect(client.deletes).toEqual(["a"]);
    await waitFor(() =>
      expect(result.current.items?.map((c) => c.id)).toEqual(["b"]),
    );
  });

  it("surfaces a graceful notice and refreshes on a 404 delete", async () => {
    const client = fakeClient([config({ id: "a", priority: 1 })]);
    vi.mocked(client.deleteGatewayConfiguration).mockRejectedValueOnce(
      new ApiError(404, { title: "Not Found" }),
    );
    const { result } = renderHook(() => useGatewayConfigs(client));
    await waitFor(() => expect(result.current.items).not.toBeNull());

    await act(() => result.current.remove("a"));

    expect(result.current.missingGatewayNotice).toBe(true);
    expect(result.current.actionError).toBeNull();
    await waitFor(() =>
      expect(client.listGatewayConfigurations).toHaveBeenCalledTimes(2),
    );
  });

  it("surfaces non-404 delete errors without a notice", async () => {
    const client = fakeClient([config({ id: "a", priority: 1 })]);
    vi.mocked(client.deleteGatewayConfiguration).mockRejectedValueOnce(
      new Error("server exploded"),
    );
    const { result } = renderHook(() => useGatewayConfigs(client));
    await waitFor(() => expect(result.current.items).not.toBeNull());

    await act(() => result.current.remove("a"));

    expect(result.current.actionError).toBe("server exploded");
    expect(result.current.missingGatewayNotice).toBe(false);
  });
});
