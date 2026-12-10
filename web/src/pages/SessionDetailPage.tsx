import { Link, useParams } from "react-router-dom";

import type { RelayEvent } from "../api/types";
import { EmptyState } from "../components/EmptyState";
import { ErrorState } from "../components/ErrorState";
import { Spinner } from "../components/Spinner";
import { StatusBadge, type StatusBadgeTone } from "../components/StatusBadge";
import { sessionsContent as content } from "../features/sessions/content";
import { groupByRequest, kindLabel, kindTone, type RequestGroup, type RequestStatus } from "../features/sessions/events";
import "../features/sessions/sessions.css";
import { formatClock, formatFull } from "../features/sessions/time";
import { useSessionTimeline } from "../features/sessions/useSessionTimeline";
import { useStickToBottom } from "../features/sessions/useStickToBottom";

const STATUS_TONE: Record<RequestStatus, StatusBadgeTone> = {
  completed: "ok",
  failed: "error",
  "in-progress": "neutral",
};

function hasTokens(event: Pick<RelayEvent, "inputTokens" | "outputTokens">): boolean {
  return event.inputTokens !== null || event.outputTokens !== null;
}

function TimelineEvent({ event }: { event: RelayEvent }) {
  const tone = kindTone(event.kind);
  return (
    <li className={`timeline-event timeline-event--${tone}`}>
      <span className="timeline-event__marker" aria-hidden="true" />
      <time className="timeline-event__time" dateTime={event.occurredAt} title={formatFull(event.occurredAt)}>
        {formatClock(event.occurredAt)}
      </time>
      <StatusBadge tone={tone}>{kindLabel(event.kind)}</StatusBadge>
      {event.gatewayName ? <span className="timeline-event__gateway">{event.gatewayName}</span> : null}
      {event.detail ? <p className="timeline-event__detail">{event.detail}</p> : null}
      {hasTokens(event) ? (
        <span className="timeline-event__tokens">{content.tokens(event.inputTokens, event.outputTokens)}</span>
      ) : null}
    </li>
  );
}

function RequestFacts({ group }: { group: RequestGroup }) {
  return (
    <dl className="timeline-request__facts">
      {group.model ? (
        <div>
          <dt>{content.labels.model}</dt>
          <dd>{group.model}</dd>
        </div>
      ) : null}
      {group.finalGatewayName ? (
        <div>
          <dt>{content.labels.gateway}</dt>
          <dd>{group.finalGatewayName}</dd>
        </div>
      ) : null}
      {group.durationMs !== null ? (
        <div>
          <dt>{content.labels.duration}</dt>
          <dd>{content.duration(group.durationMs)}</dd>
        </div>
      ) : null}
      {hasTokens(group) ? (
        <div>
          <dt>{content.labels.tokens}</dt>
          <dd>{content.tokens(group.inputTokens, group.outputTokens)}</dd>
        </div>
      ) : null}
    </dl>
  );
}

function RequestBlock({ group, index }: { group: RequestGroup; index: number }) {
  const headingId = `request-${group.key}`;
  const isRequest = group.status !== null;
  return (
    <li className="timeline-request" aria-labelledby={headingId}>
      <div className="timeline-request__header">
        <h2 id={headingId} className="timeline-request__heading">
          {isRequest ? content.requestHeading(index) : content.gatewayEventsHeading}
        </h2>
        {group.status !== null ? (
          <StatusBadge tone={STATUS_TONE[group.status]}>{content.requestStatus[group.status]}</StatusBadge>
        ) : null}
      </div>
      {isRequest ? (
        <p className="timeline-request__preview" title={group.promptPreview ?? undefined}>
          <span className="visually-hidden">{content.labels.prompt}: </span>
          {group.promptPreview ?? content.noPreview}
        </p>
      ) : null}
      {isRequest ? <RequestFacts group={group} /> : null}
      <ol className="timeline-events">
        {group.events.map((event) => (
          <TimelineEvent key={event.id} event={event} />
        ))}
      </ol>
    </li>
  );
}

/** Numbers requests 1..n; stand-alone gateway events take no number. */
function requestNumbers(groups: readonly RequestGroup[]): number[] {
  let next = 0;
  return groups.map((group) => (group.status === null ? 0 : ++next));
}

function Timeline({ events }: { events: RelayEvent[] }) {
  const { containerRef, onScroll, unseen, jumpToEnd } = useStickToBottom<HTMLDivElement>(events.length);
  const groups = groupByRequest(events);
  const numbers = requestNumbers(groups);
  return (
    <div className="timeline">
      <div
        ref={containerRef}
        className="timeline__scroller"
        onScroll={onScroll}
        tabIndex={0}
        role="region"
        aria-label={content.timelineScrollLabel}
      >
        <ol className="timeline__requests" aria-label={content.timelineLabel}>
          {groups.map((group, index) => (
            <RequestBlock key={group.key} group={group} index={numbers[index]} />
          ))}
        </ol>
      </div>
      {unseen > 0 ? (
        <button type="button" className="timeline__new-pill" onClick={jumpToEnd}>
          {content.newEvents(unseen)}
        </button>
      ) : null}
    </div>
  );
}

function SessionTimeline({ sessionKey }: { sessionKey: string }) {
  const { state, announcement, retry } = useSessionTimeline(sessionKey);

  return (
    <>
      {state.status === "loading" ? <Spinner /> : null}
      {state.status === "error" ? <ErrorState error={state.error} onRetry={retry} /> : null}
      {state.status === "ready" && state.stale ? (
        <p className="sessions__stale" role="status">
          {content.refreshFailed}
        </p>
      ) : null}
      {state.status === "ready" && state.events.length === 0 ? (
        <EmptyState title={content.detailEmpty.title} description={content.detailEmpty.description} />
      ) : null}
      {state.status === "ready" && state.events.length > 0 ? <Timeline events={state.events} /> : null}
      <p className="visually-hidden" aria-live="polite">
        {announcement}
      </p>
    </>
  );
}

export function SessionDetailPage() {
  const { sessionKey = "" } = useParams();

  return (
    <section className="sessions">
      <Link className="sessions__back" to="/sessions">
        {content.backToSessions}
      </Link>
      <div className="sessions__header">
        <h1 className="sessions__heading">
          {content.detailHeading} <span className="sessions__key">{sessionKey}</span>
        </h1>
      </div>
      <p className="sessions__hint">{content.detailHint}</p>
      <SessionTimeline key={sessionKey} sessionKey={sessionKey} />
    </section>
  );
}
