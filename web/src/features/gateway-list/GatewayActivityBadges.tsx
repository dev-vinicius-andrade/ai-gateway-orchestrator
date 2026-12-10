import type { GatewayConfiguration } from "../../api/types";
import { StatusBadge } from "../../components/StatusBadge";
import { gatewayListCopy } from "./copy";

export interface GatewayActivityBadgesProps {
  gateway: Pick<GatewayConfiguration, "enabled" | "providerTypeEnabled">;
}

/** "Off" and "Type off on server" badges; renders nothing for an active gateway. */
export function GatewayActivityBadges({ gateway }: GatewayActivityBadgesProps) {
  return (
    <>
      {gateway.enabled ? null : <StatusBadge tone="neutral">{gatewayListCopy.offBadge}</StatusBadge>}
      {gateway.providerTypeEnabled ? null : (
        <StatusBadge tone="warn">{gatewayListCopy.typeOffBadge}</StatusBadge>
      )}
    </>
  );
}
