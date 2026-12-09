import { useId, useState } from "react";

import type { RoutingHistoryEntry } from "../api/types";
import { EmptyState } from "../components/EmptyState";
import { ErrorState } from "../components/ErrorState";
import { Spinner } from "../components/Spinner";
import { StatusBadge, type StatusBadgeTone } from "../components/StatusBadge";
import { historyContent as content } from "../features/history/content";
import "../features/history/history.css";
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
          <span className="history-attempt__gateway">{attempt.gatewayName}</span>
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

function ExpandableRow({ entry }: { entry: RoutingHistoryEntry }) {
  const [expanded, setExpanded] = useState(false);
  const detailId = useId();

  return (
    <li className="history-row">
      <button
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

function HistoryRow({ entry }: { entry: RoutingHistoryEntry }) {
  if (isExpandable(entry)) return <ExpandableRow entry={entry} />;

  return (
    <li className="history-row">
      <div className="history-row__summary">
        <RowSummary entry={entry} />
        <span className="history-row__chevron" aria-hidden="true" />
      </div>
    </li>
  );
}

export function HistoryPage() {
  const { state, entries, reload } = useRoutingHistory();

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
          <HistoryRow key={entry.id} entry={entry} />
        ))}
      </ul>
    </section>
  );
}
