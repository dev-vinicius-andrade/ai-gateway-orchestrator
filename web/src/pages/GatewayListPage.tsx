import { useEffect, useRef, useState, type KeyboardEvent } from "react";
import { Link, useLocation, useNavigate } from "react-router-dom";

import type { GatewayConfiguration } from "../api/types";
import { StatusBadge } from "../components/StatusBadge";
import { EmptyState } from "../components/EmptyState";
import { ErrorState } from "../components/ErrorState";
import { Spinner } from "../components/Spinner";
import { Toggle } from "../components/Toggle";
import { ConfirmDeleteDialog } from "../features/gateway-list/ConfirmDeleteDialog";
import { GatewayActivityBadges } from "../features/gateway-list/GatewayActivityBadges";
import { isSwitchOnLocked } from "../features/gateway-list/activity";
import { modelChain } from "../features/gateway-list/modelChain";
import { useEnabledSwitches } from "../features/gateway-list/useEnabledSwitches";
import { useParkedGateways } from "../features/gateway-list/useParkedGateways";
import { gatewayListCopy } from "../features/gateway-list/copy";
import { nextDefaultPriority } from "../features/gateway-form/validation";
import type { GatewayNewPageState } from "./GatewayNewPage";
import "../features/gateway-list/gateway-list.css";
import { useRoutingStatus } from "../features/dashboard/useDashboard";
import { statusTone } from "./DashboardPage";
import { useGatewayConfigs } from "../hooks/useGatewayConfigs";

/** A focusable control of one row, addressed for focus restoration. */
type RowSlot = "row" | "up" | "down" | "top";

/** Where focus returns once a reorder or delete has settled. */
type PendingFocus =
  | { kind: "move"; id: string; slot: RowSlot }
  | { kind: "afterDelete"; index: number };

/** Preferred slot first; a disabled or missing slot falls through. */
const SLOT_FALLBACKS: Record<RowSlot, readonly RowSlot[]> = {
  row: ["row"],
  up: ["up", "down", "row"],
  down: ["down", "up", "row"],
  top: ["top", "down", "row"],
};

function slotKey(id: string, slot: RowSlot): string {
  return `${id}:${slot}`;
}

function isFocusable(element: HTMLElement | undefined): element is HTMLElement {
  return element !== undefined && !(element instanceof HTMLButtonElement && element.disabled);
}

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

function newPageState(nextPriority: number): GatewayNewPageState {
  return { nextPriority };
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
    replaceItem,
  } = useGatewayConfigs();
  const switches = useEnabledSwitches(replaceItem);
  const parkedIds = useParkedGateways();
  const navigate = useNavigate();
  const location = useLocation();
  const [pendingDeleteId, setPendingDeleteId] = useState<string | null>(null);
  const [announcement, setAnnouncement] = useState("");
  const savedGatewayName =
    (location.state as { savedGatewayName?: string } | null)?.savedGatewayName ??
    null;
  const [notice, setNotice] = useState<string | null>(() =>
    savedGatewayName === null ? null : gatewayListCopy.savedNotice(savedGatewayName),
  );
  const focusables = useRef(new Map<string, HTMLElement>());
  const pendingFocus = useRef<PendingFocus | null>(null);
  const listHeadingRef = useRef<HTMLHeadingElement>(null);
  const emptyTitleRef = useRef<HTMLHeadingElement>(null);

  // The banner lives in local state; drop the router state so a reload or a
  // later visit does not show it again.
  useEffect(() => {
    if (savedGatewayName === null) return;
    navigate(location.pathname, { replace: true, state: null });
  }, [savedGatewayName, navigate, location.pathname]);

  useEffect(() => {
    const pending = pendingFocus.current;
    if (pending === null || busy || items === null) return;
    pendingFocus.current = null;
    focusTarget(pending, items)?.focus();
  }, [busy, items]);

  function focusTarget(pending: PendingFocus, list: GatewayConfiguration[]): HTMLElement | null {
    if (pending.kind === "move") {
      const slots = SLOT_FALLBACKS[pending.slot].map((slot) => focusables.current.get(slotKey(pending.id, slot)));
      return slots.find(isFocusable) ?? null;
    }
    if (list.length === 0) return emptyTitleRef.current;
    const next = list[pending.index];
    return (next && focusables.current.get(slotKey(next.id, "row"))) ?? listHeadingRef.current;
  }

  function registerFocusable(id: string, slot: RowSlot) {
    return (element: HTMLElement | null) => {
      if (element) focusables.current.set(slotKey(id, slot), element);
      else focusables.current.delete(slotKey(id, slot));
    };
  }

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
        <h1 ref={emptyTitleRef} className="gateway-list-page__title" tabIndex={-1}>
          {gatewayListCopy.pageTitle}
        </h1>
        {notice ? (
          <div className="gateway-list-page__saved" role="status">
            {notice}
          </div>
        ) : null}
        <EmptyState
          title={gatewayListCopy.emptyTitle}
          description={gatewayListCopy.emptyDescription}
          action={{
            label: gatewayListCopy.emptyActionLabel,
            onClick: () => navigate("/gateways/new", { state: newPageState(1) }),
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

  function startMove(config: GatewayConfiguration, slot: RowSlot, position: number, run: () => Promise<void>) {
    announce(config, position);
    setNotice(null);
    pendingFocus.current = { kind: "move", id: config.id, slot };
    void run();
  }

  function confirmDelete(config: GatewayConfiguration) {
    const index = items?.findIndex((candidate) => candidate.id === config.id) ?? -1;
    setPendingDeleteId(null);
    setNotice(null);
    pendingFocus.current = { kind: "afterDelete", index };
    void remove(config.id).then((deleted) => {
      if (deleted) setNotice(gatewayListCopy.deletedNotice(config.name));
    });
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
      startMove(config, "row", index, () => move(config.id, "up"));
    } else if (event.key === "ArrowDown" && index < items.length - 1) {
      event.preventDefault();
      startMove(config, "row", index + 2, () => move(config.id, "down"));
    } else if (event.key === "Enter") {
      event.preventDefault();
      navigate(`/gateways/${config.id}/edit`);
    }
  }

  return (
    <section className="gateway-list-page">
      <div className="gateway-list-page__header">
        <h1 className="gateway-list-page__title">{gatewayListCopy.pageTitle}</h1>
        <Link
          className="button button--primary"
          to="/gateways/new"
          state={newPageState(nextDefaultPriority(items))}
        >
          {gatewayListCopy.emptyActionLabel}
        </Link>
      </div>

      <p className="gateway-list-page__hint">{gatewayListCopy.listHint}</p>

      {notice ? (
        <div className="gateway-list-page__saved" role="status">
          {notice}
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
        <h2 ref={listHeadingRef} className="gateway-list__heading" tabIndex={-1}>
          {gatewayListCopy.listHeading}
        </h2>
        <ul className="gateway-list">
          {items.map((config, index) => {
            const enabledSwitch = switches.view(config);
            const switchLocked = isSwitchOnLocked(config);
            const typeOffNoteId = `gateway-${config.id}-type-off`;
            return (
              <li
                key={config.id}
                className={
                  "gateway-list__item" +
                  (busyId === config.id ? " gateway-list__item--busy" : "") +
                  (config.enabled ? "" : " gateway-list__item--off")
                }
                ref={registerFocusable(config.id, "row")}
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
                  <div className="gateway-list__title">
                    <Link className="gateway-list__name" to={`/gateways/${config.id}/edit`}>
                      {config.name}
                    </Link>
                    <GatewayActivityBadges gateway={config} />
                  </div>
                  <span className="gateway-list__meta" title={modelChain(config)}>
                    {config.providerType} · {modelChain(config)}
                  </span>
                </div>
                <div className="gateway-list__actions">
                  <Toggle
                    asSwitch
                    label={gatewayListCopy.enabledLabel}
                    accessibleName={gatewayListCopy.enabledAccessibleName(config.name)}
                    checked={enabledSwitch.checked}
                    disabled={busy || enabledSwitch.pending || switchLocked}
                    describedBy={config.providerTypeEnabled ? undefined : typeOffNoteId}
                    onChange={(enabled) => void switches.toggle(config, enabled)}
                  />
                  <button
                    ref={registerFocusable(config.id, "up")}
                    type="button"
                    className="button button--icon"
                    aria-label={`${gatewayListCopy.moveUpLabel} ${config.name}`}
                    disabled={busy || index === 0}
                    onClick={() => startMove(config, "up", index, () => move(config.id, "up"))}
                  >
                    ▲
                  </button>
                  <button
                    ref={registerFocusable(config.id, "down")}
                    type="button"
                    className="button button--icon"
                    aria-label={`${gatewayListCopy.moveDownLabel} ${config.name}`}
                    disabled={busy || index === items.length - 1}
                    onClick={() => startMove(config, "down", index + 2, () => move(config.id, "down"))}
                  >
                    ▼
                  </button>
                  <button
                    ref={registerFocusable(config.id, "top")}
                    type="button"
                    className="button button--icon"
                    aria-label={`${gatewayListCopy.moveTopLabel} ${config.name}`}
                    disabled={busy || index === 0}
                    onClick={() => startMove(config, "top", 1, () => moveTop(config.id))}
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
                {config.providerTypeEnabled ? null : (
                  <p id={typeOffNoteId} className="gateway-list__note">
                    {switchLocked
                      ? gatewayListCopy.typeOffLockedNote(config.providerType)
                      : gatewayListCopy.typeOffNote(config.providerType)}
                  </p>
                )}
                {!config.enabled && parkedIds.has(config.id) ? (
                  <p className="gateway-list__note">{gatewayListCopy.parkedNote}</p>
                ) : null}
                {enabledSwitch.error ? (
                  <p className="gateway-list__note gateway-list__note--error" role="alert">
                    {enabledSwitch.error}
                  </p>
                ) : null}
              </li>
            );
          })}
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
          onConfirm={() => confirmDelete(pendingDelete)}
          onCancel={() => setPendingDeleteId(null)}
        />
      ) : null}
    </section>
  );
}
