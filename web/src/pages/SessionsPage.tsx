import { Link, useNavigate } from "react-router-dom";

import type { SessionSummary } from "../api/types";
import { EmptyState } from "../components/EmptyState";
import { ErrorState } from "../components/ErrorState";
import { Spinner } from "../components/Spinner";
import { sessionsContent as content } from "../features/sessions/content";
import { sessionPath, shortSessionKey } from "../features/sessions/events";
import "../features/sessions/sessions.css";
import { formatFull, formatRelative } from "../features/sessions/time";
import { useSessions } from "../features/sessions/useSessions";

function SessionRow({ session, now }: { session: SessionSummary; now: number }) {
  const navigate = useNavigate();
  const path = sessionPath(session.sessionKey);
  return (
    <tr className="sessions-table__row" onClick={() => navigate(path)}>
      <th scope="row" className="sessions-table__key">
        <Link to={path} title={session.sessionKey} onClick={(event) => event.stopPropagation()}>
          {shortSessionKey(session.sessionKey)}
        </Link>
      </th>
      <td>
        <time dateTime={session.lastActivityAt} title={formatFull(session.lastActivityAt)}>
          {formatRelative(session.lastActivityAt, now)}
        </time>
      </td>
      <td className="sessions-table__number">{session.requests}</td>
      <td className={"sessions-table__number" + (session.failedRequests > 0 ? " sessions-table__number--danger" : "")}>
        {session.failedRequests}
      </td>
      <td className="sessions-table__number">{session.switches}</td>
      <td className="sessions-table__number">{session.takeovers}</td>
      <td>{session.lastGatewayName ?? content.none}</td>
      <td className="sessions-table__preview" title={session.lastPromptPreview ?? undefined}>
        {session.lastPromptPreview ?? content.none}
      </td>
    </tr>
  );
}

function SessionsTable({ sessions, now }: { sessions: SessionSummary[]; now: number }) {
  return (
    <div className="sessions-table__scroll">
      <table className="sessions-table">
        <caption className="visually-hidden">{content.tableCaption}</caption>
        <thead>
          <tr>
            <th scope="col">{content.columns.session}</th>
            <th scope="col">{content.columns.lastActivity}</th>
            <th scope="col" className="sessions-table__number">{content.columns.requests}</th>
            <th scope="col" className="sessions-table__number">{content.columns.failures}</th>
            <th scope="col" className="sessions-table__number">{content.columns.switches}</th>
            <th scope="col" className="sessions-table__number">{content.columns.takeovers}</th>
            <th scope="col">{content.columns.lastGateway}</th>
            <th scope="col">{content.columns.lastPrompt}</th>
          </tr>
        </thead>
        <tbody>
          {sessions.map((session) => (
            <SessionRow key={session.sessionKey} session={session} now={now} />
          ))}
        </tbody>
      </table>
    </div>
  );
}

export function SessionsPage() {
  const { state, retry } = useSessions();

  return (
    <section className="sessions" aria-busy={state.status === "loading"}>
      <div className="sessions__header">
        <h1 className="sessions__heading">{content.listHeading}</h1>
      </div>
      <p className="sessions__hint">{content.listHint}</p>
      {state.status === "loading" ? <Spinner /> : null}
      {state.status === "error" ? <ErrorState error={state.error} onRetry={retry} /> : null}
      {state.status === "ready" && state.stale ? (
        <p className="sessions__stale" role="status">
          {content.refreshFailed}
        </p>
      ) : null}
      {state.status === "ready" && state.sessions.length === 0 ? (
        <EmptyState title={content.empty.title} description={content.empty.description} />
      ) : null}
      {state.status === "ready" && state.sessions.length > 0 ? (
        <SessionsTable sessions={state.sessions} now={state.fetchedAt} />
      ) : null}
    </section>
  );
}
