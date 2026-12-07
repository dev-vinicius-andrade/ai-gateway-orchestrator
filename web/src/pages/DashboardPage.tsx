import { useNavigate } from "react-router-dom";

import "../features/dashboard/dashboard.css";

import { EmptyState } from "../components/EmptyState";
import { ErrorState } from "../components/ErrorState";
import { Spinner } from "../components/Spinner";
import { StatusBadge } from "../components/StatusBadge";
import { dashboardContent as content } from "../features/dashboard/content";
import { deriveRoutingStatus, useDashboard } from "../features/dashboard/useDashboard";

function SummaryTiles({
  total,
  highestPriorityName,
  highestPriorityValue,
  ultraEnabled,
}: {
  total: number;
  highestPriorityName: string | undefined;
  highestPriorityValue: number | undefined;
  ultraEnabled: number;
}) {
  return (
    <div className="dashboard-tiles">
      <div className="dashboard-tile">
        <span className="dashboard-tile__label">{content.tiles.totalGateways}</span>
        <span className="dashboard-tile__value">{total}</span>
      </div>
      <div className="dashboard-tile">
        <span className="dashboard-tile__label">{content.tiles.highestPriority}</span>
        <span className="dashboard-tile__value">{highestPriorityName}</span>
        {highestPriorityValue !== undefined ? (
          <span className="dashboard-tile__meta">
            {content.labels.priority} {highestPriorityValue}
          </span>
        ) : null}
      </div>
      <div className="dashboard-tile">
        <span className="dashboard-tile__label">{content.tiles.ultraEnabled}</span>
        <span className="dashboard-tile__value">{ultraEnabled}</span>
      </div>
    </div>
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
        highestPriorityName={summary?.highestPriority?.name}
        highestPriorityValue={summary?.highestPriority?.priority}
        ultraEnabled={summary?.ultraEnabledCount ?? 0}
      />
      <ul className="dashboard__cards" aria-label={content.heading}>
        {orderedConfigs.map((config) => (
          <li key={config.id} className="dashboard-card">
            <div className="dashboard-card__header">
              <h2 className="dashboard-card__name">{config.name}</h2>
              <StatusBadge tone="neutral">
                {content.status[deriveRoutingStatus(config)]}
              </StatusBadge>
            </div>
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
        ))}
      </ul>
    </section>
  );
}
