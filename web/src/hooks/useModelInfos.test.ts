import { renderHook, waitFor } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";

import type { ModelInfo, ProviderType } from "../api/types";
import { useModelInfos } from "./useModelInfos";

const models: ModelInfo[] = [
  { id: "model-a", name: "Model A", supportsUltraMode: true },
  { id: "model-b", name: "Model B", supportsUltraMode: false },
];

describe("useModelInfos", () => {
  it("returns the model list when non-empty", async () => {
    const fetchModels = vi.fn().mockResolvedValue(models);
    const { result } = renderHook(() => useModelInfos("anthropic-subscription", fetchModels));

    expect(result.current.loading).toBe(true);

    await waitFor(() => expect(result.current.loading).toBe(false));
    expect(result.current.models).toEqual(models);
    expect(fetchModels).toHaveBeenCalledWith("anthropic-subscription");
  });

  it("falls back to an empty list on fetch error", async () => {
    const fetchModels = vi.fn().mockRejectedValue(new Error("network down"));
    const { result } = renderHook(() => useModelInfos("api-key", fetchModels));

    await waitFor(() => expect(result.current.loading).toBe(false));
    expect(result.current.models).toEqual([]);
  });

  it("falls back to an empty list when the API returns none", async () => {
    const fetchModels = vi.fn().mockResolvedValue([]);
    const { result } = renderHook(() => useModelInfos("api-key", fetchModels));

    await waitFor(() => expect(result.current.loading).toBe(false));
    expect(result.current.models).toEqual([]);
  });

  it("re-fetches when the provider type changes", async () => {
    const fetchModels = vi
      .fn()
      .mockResolvedValueOnce(models)
      .mockResolvedValueOnce([{ id: "key-model", name: "Key model", supportsUltraMode: true }]);
    const { result, rerender } = renderHook(
      ({ providerType }: { providerType: ProviderType }) =>
        useModelInfos(providerType, fetchModels),
      { initialProps: { providerType: "anthropic-subscription" as ProviderType } },
    );

    await waitFor(() => expect(result.current.models).toEqual(models));

    rerender({ providerType: "api-key" });

    await waitFor(() =>
      expect(result.current.models).toEqual([
        { id: "key-model", name: "Key model", supportsUltraMode: true },
      ]),
    );
  });
});
