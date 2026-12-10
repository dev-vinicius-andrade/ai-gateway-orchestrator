import { Link } from "react-router-dom";

import type { RelayEvent } from "../../api/types";
import { StatusBadge } from "../../components/StatusBadge";
import { kindLabel, kindTone, sessionPath, shortSessionKey } from "../sessions/events";
import "../sessions/sessions.css";
import { formatFull, formatRelative } from "../sessions/time";
import { dashboardContent } from "./content";
import { useRecentEvents } from "./useRecentEvents";

const content = dashboardContent.activity;

function ActivityItem({ event, now }: { event: RelayEvent; now: number }) {
  return (
    <li className="activity-feed__item">
      <time className="activity-feed__time" dateTime={event.occurredAt} title={formatFull(event.occurredAt)}>
        {formatRelative(event.occurredAt, now)}
      </time>
      <StatusBadge tone={kindTone(event.kind)}>{kindLabel(event.kind)}</StatusBadge>
      {event.gatewayName ? <span className="activity-feed__gateway">{event.gatewayName}</span> : null}
      <span className="activity-feed__detail" title={event.detail ?? undefined}>
        {event.detail ?? event.promptPreview ?? ""}
      </span>
      {event.sessionKey ? (
        <Link
          className="activity-feed__link"
          to={sessionPath(event.sessionKey)}
          aria-label={content.openSessionAccessibleName(event.sessionKey)}
          title={event.sessionKey}
        >
          {shortSessionKey(event.sessionKey)}
        </Link>
      ) : null}
    </li>
  );
}

/** The dashboard's feed of the last relay events, linking to their sessions. */
export function RecentActivityPanel() {
  const state = useRecentEvents();
  const headingId = "recent-activity-heading";

  return (
    <section className="activity-feed" aria-labelledby={headingId}>
      <h2 id={headingId} className="activity-feed__heading">
        {content.heading}
      </h2>
      {state.status === "unavailable" ? <p className="activity-feed__note">{content.unavailable}</p> : null}
      {state.status === "ready" && state.events.length === 0 ? (
        <p className="activity-feed__note">{content.empty}</p>
      ) : null}
      {state.status === "ready" && state.events.length > 0 ? (
        <ol className="activity-feed__list">
          {state.events.map((event) => (
            <ActivityItem key={event.id} event={event} now={state.fetchedAt} />
          ))}
        </ol>
      ) : null}
    </section>
  );
}
