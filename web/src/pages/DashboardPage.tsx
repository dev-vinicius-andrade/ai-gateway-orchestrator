import { useNavigate } from "react-router-dom";

import type { GatewayConfiguration, RoutingStatus } from "../api/types";
import { EmptyState } from "../components/EmptyState";
import { ErrorState } from "../components/ErrorState";
import { Spinner } from "../components/Spinner";
import { StatusBadge, type StatusBadgeTone } from "../components/StatusBadge";
import { dashboardContent as content } from "../features/dashboard/content";
import { GatewayHealthPanel } from "../features/dashboard/GatewayHealthPanel";
import { RecentActivityPanel } from "../features/dashboard/RecentActivityPanel";
import "../features/dashboard/dashboard.css";
import { useDashboard, useRoutingStatus } from "../features/dashboard/useDashboard";

export function statusTone(status: RoutingStatus): StatusBadgeTone {
  switch (status) {
    case "reachable":
      return "ok";
    case "unreachable":
      return "error";
    case "unknown":
      // A dead or failed probe is a warning, not a pending state;
      // the in-flight Checking… placeholder keeps the neutral tone.
      return "warn";
    case "disabled":
      // Switched off on purpose: muted, not a fault.
      return "neutral";
    case "down":
      return "error";
  }
}

function SummaryTiles({
  total,
  active,
  highestPriorityName,
  highestPriorityValue,
  ultraEnabled,
}: {
  total: number;
  active: number;
  highestPriorityName: string | undefined;
  highestPriorityValue: number | undefined;
  ultraEnabled: number;
}) {
  return (
    <div className="dashboard-tiles">
      <div className="dashboard-tile">
        <span className="dashboard-tile__label">{content.tiles.totalGateways}</span>
        <span className="dashboard-tile__value">{total}</span>
        <span className="dashboard-tile__meta">{content.tiles.totalGatewaysHint(active)}</span>
      </div>
      <div className="dashboard-tile">
        <span className="dashboard-tile__label">{content.tiles.highestPriority}</span>
        <span className="dashboard-tile__value">{highestPriorityName}</span>
        {highestPriorityValue !== undefined ? (
          <span className="dashboard-tile__meta">
            {content.labels.priority} {highestPriorityValue}
          </span>
        ) : null}
        <span className="dashboard-tile__meta">
          {highestPriorityName === undefined
            ? content.tiles.noActiveGateway
            : content.tiles.highestPriorityHint}
        </span>
      </div>
      <div className="dashboard-tile">
        <span className="dashboard-tile__label">{content.tiles.ultraEnabled}</span>
        <span className="dashboard-tile__value">{ultraEnabled}</span>
        <span className="dashboard-tile__meta">{content.tiles.ultraEnabledHint}</span>
      </div>
    </div>
  );
}

function GatewayCard({ config, onRecovered }: { config: GatewayConfiguration; onRecovered: () => void }) {
  const status = useRoutingStatus(config.id);

  return (
    <li className="dashboard-card">
      <div className="dashboard-card__header">
        <h2 className="dashboard-card__name">{config.name}</h2>
        <div className="dashboard-card__status">
          {status.status === "ready" ? (
            <StatusBadge tone={statusTone(status.value)}>
              {content.status[status.value]}
            </StatusBadge>
          ) : (
            <StatusBadge tone="neutral">{content.statusChecking}</StatusBadge>
          )}
          {status.status === "ready" &&
          status.value !== "reachable" &&
          status.detail ? (
            <p className="dashboard-card__status-detail">{status.detail}</p>
          ) : null}
        </div>
      </div>
      <GatewayHealthPanel
        gatewayId={config.id}
        gatewayName={config.name}
        health={config.health}
        onRecovered={onRecovered}
      />
      <dl className="dashboard-card__meta">
        <div>
          <dt>{content.labels.priority}</dt>
          <dd>{config.priority}</dd>
        </div>
        <div>
          <dt>{content.labels.provider}</dt>
          <dd>{config.providerType}</dd>
        </div>
        <div>
          <dt>{content.labels.model}</dt>
          <dd>{config.modelId}</dd>
        </div>
        <div>
          <dt>{content.labels.effort}</dt>
          <dd>{config.effortLevel}</dd>
        </div>
      </dl>
    </li>
  );
}

export function DashboardPage() {
  const navigate = useNavigate();
  const { state, summary, orderedConfigs, reload } = useDashboard();

  if (state.status === "loading") {
    return (
      <section className="dashboard" aria-busy="true">
        <h1 className="dashboard__heading">{content.heading}</h1>
        <Spinner />
      </section>
    );
  }

  if (state.status === "error") {
    return (
      <section className="dashboard">
        <h1 className="dashboard__heading">{content.heading}</h1>
        <ErrorState error={state.error} onRetry={reload} />
      </section>
    );
  }

  if (state.data.length === 0) {
    return (
      <section className="dashboard">
        <h1 className="dashboard__heading">{content.heading}</h1>
        <EmptyState
          title={content.empty.title}
          description={content.empty.description}
          action={{
            label: content.empty.actionLabel,
            onClick: () => navigate("/gateways/new"),
          }}
        />
      </section>
    );
  }

  return (
    <section className="dashboard">
      <div className="dashboard__header">
        <h1 className="dashboard__heading">{content.heading}</h1>
        <button type="button" className="button button--secondary" onClick={reload}>
          {content.refetchLabel}
        </button>
      </div>
      <SummaryTiles
        total={summary?.totalGateways ?? 0}
        active={summary?.activeGateways ?? 0}
        highestPriorityName={summary?.highestPriority?.name}
        highestPriorityValue={summary?.highestPriority?.priority}
        ultraEnabled={summary?.ultraEnabledCount ?? 0}
      />
      <ul className="dashboard__cards" aria-label={content.heading}>
        {orderedConfigs.map((config) => (
          <GatewayCard key={config.id} config={config} onRecovered={reload} />
        ))}
      </ul>
      <RecentActivityPanel />
    </section>
  );
}
