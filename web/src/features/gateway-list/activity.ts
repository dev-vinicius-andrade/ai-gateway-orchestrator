import type { GatewayConfiguration } from "../../api/types";

/** Active gateways are the only ones routing, the relay and the status probe use. */
export function isGatewayActive(
  gateway: Pick<GatewayConfiguration, "enabled" | "providerTypeEnabled">,
): boolean {
  return gateway.enabled && gateway.providerTypeEnabled;
}

/**
 * The server refuses to switch on a gateway whose provider type it turns off;
 * switching off stays allowed, so only a gateway already off is locked.
 */
export function isSwitchOnLocked(
  gateway: Pick<GatewayConfiguration, "enabled" | "providerTypeEnabled">,
): boolean {
  return !gateway.providerTypeEnabled && !gateway.enabled;
}
