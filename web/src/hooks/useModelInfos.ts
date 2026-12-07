import type { ModelInfo, ProviderType } from "../api/types";
import { useAsync } from "./useAsync";

/**
 * Fetches the model list for a provider type, reloading when it changes.
 * An empty list or a failed fetch falls back to manual entry (empty list).
 */
export function useModelInfos(
  providerType: ProviderType,
  fetchModels: (providerType: ProviderType) => Promise<ModelInfo[]>,
): { models: ModelInfo[]; loading: boolean } {
  const { state } = useAsync(() => fetchModels(providerType), providerType);

  if (state.status === "ready" && state.data.length > 0) {
    return { models: state.data, loading: false };
  }
  return { models: [], loading: state.status === "loading" };
}
