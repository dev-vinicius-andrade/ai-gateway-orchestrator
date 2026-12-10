import type { GatewayHealth } from "../../api/types";
import { StatusBadge } from "../../components/StatusBadge";
import { formatClock } from "../sessions/time";
import { dashboardContent } from "./content";
import { useHealthReset } from "./useHealthReset";

const content = dashboardContent.health;

export interface GatewayHealthPanelProps {
  gatewayId: string;
  gatewayName: string;
  health: GatewayHealth | null | undefined;
  /** Called after a successful "Bring back now". */
  onRecovered: () => void;
}

/** Whether the breaker has anything to say about this gateway. */
export function hasHealthNews(health: GatewayHealth | null | undefined): health is GatewayHealth {
  if (health === null || health === undefined) return false;
  return health.state !== "up" || health.consecutiveFailures > 0;
}

function headline(health: GatewayHealth): string {
  if (health.state === "down") {
    const until = health.downUntil === null ? "?" : formatClock(health.downUntil, { seconds: false });
    return content.downUntil(until, health.tripCount, health.maxTrips ?? content.maxTrips);
  }
  if (health.state === "trial") return content.trial;
  return content.failureStreak(health.consecutiveFailures);
}

function BringBackButton({ gatewayId, gatewayName, onRecovered }: Omit<GatewayHealthPanelProps, "health">) {
  const { state, bringBack } = useHealthReset(gatewayId, onRecovered);
  const pending = state.status === "pending";
  const label = pending ? content.bringingBack : content.bringBack;
  return (
    <div className="dashboard-health__action">
      <button
        type="button"
        className="button button--secondary"
        aria-label={content.bringBackAccessibleName(label, gatewayName)}
        disabled={pending}
        onClick={() => void bringBack()}
      >
        {label}
      </button>
      {state.status === "error" ? (
        <p className="dashboard-health__error" role="alert">
          {state.message}
        </p>
      ) : null}
    </div>
  );
}

/** Breaker state of one gateway card: down / trial / failure streak, plus recovery. */
export function GatewayHealthPanel({ gatewayId, gatewayName, health, onRecovered }: GatewayHealthPanelProps) {
  if (!hasHealthNews(health)) return null;
  const isDown = health.state === "down";
  return (
    <div className={`dashboard-health dashboard-health--${health.state}`}>
      <div className="dashboard-health__summary">
        {health.state === "up" ? null : (
          <StatusBadge tone={isDown ? "error" : "warn"}>
            {isDown ? content.downBadge : content.trialBadge}
          </StatusBadge>
        )}
        <p className="dashboard-health__headline">{headline(health)}</p>
      </div>
      {health.lastFailureReason ? (
        <p className="dashboard-health__reason">
          <span className="dashboard-health__label">{content.lastFailure}: </span>
          {health.lastFailureReason}
        </p>
      ) : null}
      {isDown ? <BringBackButton gatewayId={gatewayId} gatewayName={gatewayName} onRecovered={onRecovered} /> : null}
    </div>
  );
}
