import { useState } from "react";
import { Link } from "react-router-dom";

import { EmptyState } from "../components/EmptyState";
import { ErrorState } from "../components/ErrorState";
import { Spinner } from "../components/Spinner";
import { ConfirmDeleteDialog } from "../features/gateway-list/ConfirmDeleteDialog";
import { gatewayListCopy } from "../features/gateway-list/copy";
import "../features/gateway-list/gateway-list.css";
import { useGatewayConfigs } from "../hooks/useGatewayConfigs";

export function GatewayListPage() {
  const {
    items,
    loadError,
    busy,
    actionError,
    missingGatewayNotice,
    reload,
    move,
    remove,
  } = useGatewayConfigs();
  const [pendingDeleteId, setPendingDeleteId] = useState<string | null>(null);

  if (loadError) return <ErrorState error={loadError} onRetry={reload} />;

  if (items === null) return <Spinner />;

  if (items.length === 0) {
    return (
      <section className="gateway-list-page">
        <h1 className="gateway-list-page__title">{gatewayListCopy.pageTitle}</h1>
        <EmptyState
          title={gatewayListCopy.emptyTitle}
          description={gatewayListCopy.emptyDescription}
        />
        <Link className="button button--primary" to="/gateways/new">
          {gatewayListCopy.emptyActionLabel}
        </Link>
      </section>
    );
  }

  const pendingDelete =
    items.find((config) => config.id === pendingDeleteId) ?? null;

  return (
    <section className="gateway-list-page">
      <div className="gateway-list-page__header">
        <h1 className="gateway-list-page__title">{gatewayListCopy.pageTitle}</h1>
        <Link className="button button--primary" to="/gateways/new">
          {gatewayListCopy.emptyActionLabel}
        </Link>
      </div>

      <p className="gateway-list-page__hint">{gatewayListCopy.listHint}</p>

      {actionError ? (
        <div className="gateway-list-page__action-error" role="alert">
          {actionError}
        </div>
      ) : null}
      {missingGatewayNotice ? (
        <div className="gateway-list-page__notice" role="status">
          {gatewayListCopy.missingGatewayNotice}
        </div>
      ) : null}

      <section aria-label={gatewayListCopy.listHeading}>
        <h2 className="gateway-list__heading">{gatewayListCopy.listHeading}</h2>
        <ul className="gateway-list">
          {items.map((config, index) => (
            <li key={config.id} className="gateway-list__item">
              <span
                className="gateway-list__priority"
                aria-label={`${gatewayListCopy.priorityLabel} ${config.priority}`}
              >
                {config.priority}
              </span>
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
                  onClick={() => void move(config.id, "up")}
                >
                  ▲
                </button>
                <button
                  type="button"
                  className="button button--icon"
                  aria-label={`${gatewayListCopy.moveDownLabel} ${config.name}`}
                  disabled={busy || index === items.length - 1}
                  onClick={() => void move(config.id, "down")}
                >
                  ▼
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
