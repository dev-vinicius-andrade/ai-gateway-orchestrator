import type { ModelCatalogGroup, ModelInfo } from "../../api/types";
import { gatewayFormContent as content } from "./content";
import type { ModelCatalogState } from "./useModelCatalog";

/** One labelled group of the model combobox. */
export interface ModelOptionGroup {
  key: string;
  label: string;
  models: readonly ModelInfo[];
  /** Set when the group could not be listed; shown as a muted row. */
  error?: string;
}

const BUILT_IN_SOURCE = "built-in";

function catalogOptionGroup(group: ModelCatalogGroup, index: number): ModelOptionGroup {
  const builtIn = group.source === BUILT_IN_SOURCE;
  const label = builtIn
    ? content.modelBuiltInGroupLabel
    : content.modelGatewayGroupLabel(group.gatewayName ?? group.providerType, group.providerType);
  return {
    key: builtIn ? `built-in-${index}` : `gateway-${group.gatewayId ?? index}`,
    label,
    models: group.models,
    error: group.error ?? undefined,
  };
}

/** Gateway groups in the server's (priority) order, the built-in list last. */
function catalogOptionGroups(groups: readonly ModelCatalogGroup[]): ModelOptionGroup[] {
  const entries = groups.map((group, index) => ({
    builtIn: group.source === BUILT_IN_SOURCE,
    option: catalogOptionGroup(group, index),
  }));
  return [...entries.filter((entry) => !entry.builtIn), ...entries.filter((entry) => entry.builtIn)].map(
    (entry) => entry.option,
  );
}

/**
 * The combobox groups in the contract's order: the list from the form's
 * credentials, one group per catalog gateway, then the built-in Claude list.
 */
export function modelOptionGroups(
  credentialModels: readonly ModelInfo[],
  catalog: ModelCatalogState,
): ModelOptionGroup[] {
  const credentialGroup: ModelOptionGroup[] =
    credentialModels.length > 0
      ? [{ key: "credentials", label: content.modelCredentialsGroupLabel, models: credentialModels }]
      : [];
  if (catalog.status !== "ready") return credentialGroup;
  return [...credentialGroup, ...catalogOptionGroups(catalog.catalog.groups)];
}

/**
 * Whether the ultra mode toggle is available for `modelId`. A model found in
 * any group decides by its own capability; an ID typed outside every list
 * keeps the existing rule: free when the credentials gave no list, off otherwise.
 */
export function ultraModeAvailable(
  modelId: string,
  groups: readonly ModelOptionGroup[],
  credentialModels: readonly ModelInfo[],
): boolean {
  const matches = groups.flatMap((group) => group.models).filter((model) => model.id === modelId);
  if (matches.length > 0) return matches.some((model) => model.supportsUltraMode);
  return credentialModels.length === 0;
}
