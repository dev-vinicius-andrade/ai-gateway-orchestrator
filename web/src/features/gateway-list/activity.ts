import type { GatewayConfiguration } from "../../api/types";

/** Active gateways are the only ones routing, the relay and the status probe use. */
export function isGatewayActive(
  gateway: Pick<GatewayConfiguration, "enabled" | "providerTypeEnabled">,
): boolean {
  return gateway.enabled && gateway.providerTypeEnabled;
}
