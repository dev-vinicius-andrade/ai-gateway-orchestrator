import { useState, type KeyboardEvent } from "react";
import { Link, useLocation, useNavigate } from "react-router-dom";

import type { GatewayConfiguration } from "../api/types";
import { StatusBadge } from "../components/StatusBadge";
import { EmptyState } from "../components/EmptyState";
import { ErrorState } from "../components/ErrorState";
import { Spinner } from "../components/Spinner";
import { ConfirmDeleteDialog } from "../features/gateway-list/ConfirmDeleteDialog";
import { gatewayListCopy } from "../features/gateway-list/copy";
import "../features/gateway-list/gateway-list.css";
import { useRoutingStatus } from "../features/dashboard/useDashboard";
import { statusTone } from "./DashboardPage";
import { useGatewayConfigs } from "../hooks/useGatewayConfigs";

/** Per-row routing status, same probe and fallback the dashboard uses. */
function RowStatusBadge({ id }: { id: string }) {
  const status = useRoutingStatus(id);
  if (status.status !== "ready") {
    return (
      <StatusBadge tone="neutral">{gatewayListCopy.status.checking}</StatusBadge>
    );
  }
  return (
    <StatusBadge tone={statusTone(status.value)}>
      {gatewayListCopy.status[status.value]}
    </StatusBadge>
  );
}

export function GatewayListPage() {
  const {
    items,
    loadError,
    busy,
    busyId,
    actionError,
    reorderFailure,
    missingGatewayNotice,
    reload,
    move,
    moveTop,
    retryLastMove,
    remove,
  } = useGatewayConfigs();
  const navigate = useNavigate();
  const location = useLocation();
  const [pendingDeleteId, setPendingDeleteId] = useState<string | null>(null);
  const [announcement, setAnnouncement] = useState("");
  const savedGatewayName =
    (location.state as { savedGatewayName?: string } | null)?.savedGatewayName ??
    null;

  if (loadError) return <ErrorState error={loadError} onRetry={reload} />;

  if (items === null) {
    return (
      <section className="gateway-list-page" aria-busy="true">
        <h1 className="gateway-list-page__title">{gatewayListCopy.pageTitle}</h1>
        <Spinner />
      </section>
    );
  }

  if (items.length === 0) {
    return (
      <section className="gateway-list-page">
        <h1 className="gateway-list-page__title">{gatewayListCopy.pageTitle}</h1>
        <EmptyState
          title={gatewayListCopy.emptyTitle}
          description={gatewayListCopy.emptyDescription}
          action={{
            label: gatewayListCopy.emptyActionLabel,
            onClick: () => navigate("/gateways/new"),
          }}
        />
      </section>
    );
  }

  const pendingDelete =
    items.find((config) => config.id === pendingDeleteId) ?? null;

  function announce(config: GatewayConfiguration, position: number) {
    setAnnouncement(`${config.name} is now in position ${position}.`);
  }

  function handleRowKeyDown(
    event: KeyboardEvent<HTMLLIElement>,
    config: GatewayConfiguration,
    index: number,
  ) {
    // Only when the row itself is focused, not a button inside it.
    if (items === null || event.target !== event.currentTarget || busy) return;
    if (event.key === "ArrowUp" && index > 0) {
      event.preventDefault();
      announce(config, index);
      void move(config.id, "up");
    } else if (event.key === "ArrowDown" && index < items.length - 1) {
      event.preventDefault();
      announce(config, index + 2);
      void move(config.id, "down");
    } else if (event.key === "Enter") {
      event.preventDefault();
      navigate(`/gateways/${config.id}/edit`);
    }
  }

  return (
    <section className="gateway-list-page">
      <div className="gateway-list-page__header">
        <h1 className="gateway-list-page__title">{gatewayListCopy.pageTitle}</h1>
        <Link className="button button--primary" to="/gateways/new">
          {gatewayListCopy.emptyActionLabel}
        </Link>
      </div>

      <p className="gateway-list-page__hint">{gatewayListCopy.listHint}</p>

      {savedGatewayName ? (
        <div className="gateway-list-page__saved" role="status">
          {gatewayListCopy.savedNotice(savedGatewayName)}
        </div>
      ) : null}
      {actionError ? (
        <div className="gateway-list-page__action-error" role="alert">
          <p>{actionError}</p>
          {reorderFailure ? (
            <>
              <p>{gatewayListCopy.reorderPartialNote}</p>
              <button
                type="button"
                className="button button--secondary"
                disabled={busy}
                onClick={() => void retryLastMove()}
              >
                {gatewayListCopy.retryReorderLabel}
              </button>
            </>
          ) : null}
        </div>
      ) : null}
      {missingGatewayNotice ? (
        <div className="gateway-list-page__notice" role="status">
          {gatewayListCopy.missingGatewayNotice}
        </div>
      ) : null}

      <section aria-label={gatewayListCopy.listHeading} aria-busy={busy}>
        <h2 className="gateway-list__heading">{gatewayListCopy.listHeading}</h2>
        <ul className="gateway-list">
          {items.map((config, index) => (
            <li
              key={config.id}
              className={
                "gateway-list__item" +
                (busyId === config.id ? " gateway-list__item--busy" : "")
              }
              tabIndex={0}
              onKeyDown={(event) => handleRowKeyDown(event, config, index)}
            >
              <span
                className="gateway-list__priority"
                aria-label={`${gatewayListCopy.priorityLabel} ${config.priority}`}
              >
                {config.priority}
              </span>
              <RowStatusBadge id={config.id} />
              <div className="gateway-list__info">
                <span className="gateway-list__name">{config.name}</span>
                <span className="gateway-list__meta">
                  {config.providerType} · {config.modelId}
                </span>
              </div>
              <div className="gateway-list__actions">
                <button
                  type="button"
                  className="button button--icon"
                  aria-label={`${gatewayListCopy.moveUpLabel} ${config.name}`}
                  disabled={busy || index === 0}
                  onClick={() => {
                    announce(config, index);
                    void move(config.id, "up");
                  }}
                >
                  ▲
                </button>
                <button
                  type="button"
                  className="button button--icon"
                  aria-label={`${gatewayListCopy.moveDownLabel} ${config.name}`}
                  disabled={busy || index === items.length - 1}
                  onClick={() => {
                    announce(config, index + 2);
                    void move(config.id, "down");
                  }}
                >
                  ▼
                </button>
                <button
                  type="button"
                  className="button button--icon"
                  aria-label={`${gatewayListCopy.moveTopLabel} ${config.name}`}
                  disabled={busy || index === 0}
                  onClick={() => {
                    announce(config, 1);
                    void moveTop(config.id);
                  }}
                >
                  Top
                </button>
                <button
                  type="button"
                  className="button button--danger"
                  aria-label={`${gatewayListCopy.deleteLabel} ${config.name}`}
                  disabled={busy}
                  onClick={() => setPendingDeleteId(config.id)}
                >
                  {gatewayListCopy.deleteLabel}
                </button>
              </div>
            </li>
          ))}
        </ul>
      </section>

      {announcement ? (
        <p className="visually-hidden" aria-live="polite">
          {announcement}
        </p>
      ) : null}

      {pendingDelete ? (
        <ConfirmDeleteDialog
          gatewayName={pendingDelete.name}
          busy={busy}
          onConfirm={() => {
            const id = pendingDelete.id;
            setPendingDeleteId(null);
            void remove(id);
          }}
          onCancel={() => setPendingDeleteId(null)}
        />
      ) : null}
    </section>
  );
}
