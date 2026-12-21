import { useId, useState } from "react";

import type { RoutingHistoryEntry } from "../api/types";
import { EmptyState } from "../components/EmptyState";
import { ErrorState } from "../components/ErrorState";
import { Spinner } from "../components/Spinner";
import { StatusBadge, type StatusBadgeTone } from "../components/StatusBadge";
import { historyContent as content } from "../features/history/content";
import "../features/history/history.css";
import { useEntryDeepLink, useRevealOnDeepLink } from "../features/history/useEntryDeepLink";
import {
  classifyEntry,
  isExpandable,
  orderAttempts,
  type RoutingResult,
  useRoutingHistory,
} from "../features/history/useRoutingHistory";

const RESULT_TONE: Record<RoutingResult, StatusBadgeTone> = {
  clean: "ok",
  failover: "warn",
  failed: "error",
};

const RESULT_LABEL: Record<RoutingResult, string> = {
  clean: content.outcome.succeeded,
  failover: content.outcome.failover,
  failed: content.outcome.failed,
};

function formatLocalTime(iso: string): string {
  const date = new Date(iso);
  return Number.isNaN(date.getTime()) ? iso : date.toLocaleString();
}

function servedByText(entry: RoutingHistoryEntry): string {
  if (entry.outcome === "failed" || entry.servedByGatewayName === null) {
    return content.allFailed;
  }
  const servedBy = content.servedBy(entry.servedByGatewayName);
  return entry.modelUsed ? `${servedBy}${content.modelSeparator}${entry.modelUsed}` : servedBy;
}

function RowSummary({ entry }: { entry: RoutingHistoryEntry }) {
  const result = classifyEntry(entry);
  return (
    <>
      <time className="history-row__time" dateTime={entry.occurredAt}>
        {formatLocalTime(entry.occurredAt)}
      </time>
      <span className="history-row__outcome">
        <StatusBadge tone={RESULT_TONE[result]}>{RESULT_LABEL[result]}</StatusBadge>
      </span>
      <span className="history-row__served">{servedByText(entry)}</span>
      <span className="history-row__attempts">
        {content.attemptCount(entry.attempts.length)}
      </span>
      <span className="history-row__duration">{content.duration(entry.durationMs)}</span>
    </>
  );
}

function AttemptList({ entry }: { entry: RoutingHistoryEntry }) {
  return (
    <ol className="history-attempts" aria-label={content.attemptsLabel}>
      {orderAttempts(entry).map((attempt) => (
        <li key={`${attempt.order}-${attempt.gatewayId}`} className="history-attempt">
          <span className="history-attempt__order">{attempt.order}</span>
          <span className="history-attempt__gateway">
            {attempt.gatewayName}
            {attempt.modelId ? (
              <>
                {content.modelSeparator}
                <span className="history-attempt__model">{attempt.modelId}</span>
              </>
            ) : null}
          </span>
          <span className="history-attempt__provider">{attempt.providerType}</span>
          <StatusBadge tone={attempt.succeeded ? "ok" : "error"}>
            {attempt.succeeded ? content.attemptOk : content.attemptFailed}
          </StatusBadge>
          {attempt.failureMessage ? (
            <p className="history-attempt__message">{attempt.failureMessage}</p>
          ) : null}
        </li>
      ))}
    </ol>
  );
}

interface HistoryRowProps {
  entry: RoutingHistoryEntry;
  /** True while `?entry=` names this row and it has not been revealed yet. */
  deepLinked: boolean;
  onDeepLinkApplied(): void;
}

function ExpandableRow({ entry, deepLinked, onDeepLinkApplied }: HistoryRowProps) {
  const [expanded, setExpanded] = useState(deepLinked);
  const detailId = useId();
  const toggleRef = useRevealOnDeepLink<HTMLButtonElement>(deepLinked, () => {
    setExpanded(true);
    onDeepLinkApplied();
  });

  return (
    <li className="history-row">
      <button
        ref={toggleRef}
        type="button"
        className="history-row__summary history-row__toggle"
        aria-expanded={expanded}
        aria-controls={detailId}
        onClick={() => setExpanded((open) => !open)}
      >
        <RowSummary entry={entry} />
        <span className="history-row__chevron" aria-hidden="true">
          ›
        </span>
      </button>
      <div id={detailId} className="history-row__detail" hidden={!expanded}>
        <AttemptList entry={entry} />
      </div>
    </li>
  );
}

function PlainRow({ entry, deepLinked, onDeepLinkApplied }: HistoryRowProps) {
  // Focusable only for the deep link, and kept so once focused.
  const [revealed, setRevealed] = useState(false);
  const rowRef = useRevealOnDeepLink<HTMLLIElement>(deepLinked, () => {
    setRevealed(true);
    onDeepLinkApplied();
  });

  return (
    <li
      ref={rowRef}
      className="history-row"
      tabIndex={deepLinked || revealed ? -1 : undefined}
    >
      <div className="history-row__summary">
        <RowSummary entry={entry} />
        <span className="history-row__chevron" aria-hidden="true" />
      </div>
    </li>
  );
}

function HistoryRow(props: HistoryRowProps) {
  return isExpandable(props.entry) ? <ExpandableRow {...props} /> : <PlainRow {...props} />;
}

export function HistoryPage() {
  const { state, entries, reload } = useRoutingHistory();
  const { pendingId, markApplied } = useEntryDeepLink();

  if (state.status === "loading") {
    return (
      <section className="history" aria-busy="true">
        <h1 className="history__heading">{content.heading}</h1>
        <Spinner />
      </section>
    );
  }

  if (state.status === "error") {
    return (
      <section className="history">
        <h1 className="history__heading">{content.heading}</h1>
        <ErrorState error={state.error} onRetry={reload} />
      </section>
    );
  }

  if (entries.length === 0) {
    return (
      <section className="history">
        <h1 className="history__heading">{content.heading}</h1>
        <EmptyState
          title={content.empty.title}
          description={content.empty.description}
          action={{ label: content.empty.actionLabel, onClick: reload }}
        />
      </section>
    );
  }

  return (
    <section className="history">
      <div className="history__header">
        <h1 className="history__heading">{content.heading}</h1>
        <button type="button" className="button button--secondary" onClick={reload}>
          {content.refetchLabel}
        </button>
      </div>
      <ul className="history__rows" aria-label={content.heading}>
        {entries.map((entry) => (
          <HistoryRow
            key={entry.id}
            entry={entry}
            deepLinked={entry.id === pendingId}
            onDeepLinkApplied={markApplied}
          />
        ))}
      </ul>
    </section>
  );
}
