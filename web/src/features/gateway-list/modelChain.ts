import type { GatewayConfiguration } from "../../api/types";

/** "primary → fallback1 → fallback2": the order models are tried on one gateway. */
export function modelChain(config: Pick<GatewayConfiguration, "modelId" | "fallbackModelIds">): string {
  return [config.modelId, ...(config.fallbackModelIds ?? [])].join(" → ");
}
