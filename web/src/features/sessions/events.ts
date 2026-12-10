import type { RelayEvent, RelayEventKind } from "../../api/types";
import type { StatusBadgeTone } from "../../components/StatusBadge";
import { sessionsContent as content } from "./content";

const KIND_TONE: Record<RelayEventKind, StatusBadgeTone> = {
  "request-started": "neutral",
  "attempt-failed": "error",
  "gateway-switched": "warn",
  takeover: "warn",
  "retry-wait": "neutral",
  "request-completed": "ok",
  "request-failed": "error",
  "gateway-down": "error",
  "gateway-up": "ok",
  "gateway-parked": "error",
  "new-session": "neutral",
};

function isKnownKind(kind: string): kind is RelayEventKind {
  return Object.hasOwn(KIND_TONE, kind);
}

/** Text for a kind; an unknown kind is shown as sent. */
export function kindLabel(kind: string): string {
  return isKnownKind(kind) ? content.kinds[kind] : kind;
}

export function kindTone(kind: string): StatusBadgeTone {
  return isKnownKind(kind) ? KIND_TONE[kind] : "neutral";
}

const SHORT_KEY_LENGTH = 8;

/** First characters of a session key for display; the full key goes in a title. */
export function shortSessionKey(sessionKey: string): string {
  return sessionKey.length > SHORT_KEY_LENGTH + 1 ? `${sessionKey.slice(0, SHORT_KEY_LENGTH)}…` : sessionKey;
}

export function sessionPath(sessionKey: string): string {
  return `/sessions/${encodeURIComponent(sessionKey)}`;
}

/**
 * Appends `incoming` to `current`, skipping ids already present, and keeps
 * the result ordered by occurredAt (stable for equal instants).
 */
export function mergeEvents(current: readonly RelayEvent[], incoming: readonly RelayEvent[]): RelayEvent[] {
  const known = new Set(current.map((event) => event.id));
  const fresh = incoming.filter((event) => !known.has(event.id));
  if (fresh.length === 0) return [...current];
  return [...current, ...fresh].sort((a, b) => a.occurredAt.localeCompare(b.occurredAt));
}

export type RequestStatus = "completed" | "failed" | "in-progress";

export interface RequestGroup {
  /** The request id, or a per-event key for events outside any request. */
  key: string;
  requestId: string | null;
  events: RelayEvent[];
  status: RequestStatus | null;
  promptPreview: string | null;
  model: string | null;
  finalGatewayName: string | null;
  /** Null while in progress. */
  durationMs: number | null;
  inputTokens: number | null;
  outputTokens: number | null;
}

function findLast(events: readonly RelayEvent[], kind: RelayEventKind): RelayEvent | undefined {
  return [...events].reverse().find((event) => event.kind === kind);
}

function requestStatus(events: readonly RelayEvent[]): RequestStatus {
  if (findLast(events, "request-completed")) return "completed";
  if (findLast(events, "request-failed")) return "failed";
  return "in-progress";
}

function elapsedMs(events: readonly RelayEvent[]): number | null {
  const first = Date.parse(events[0].occurredAt);
  const last = Date.parse(events[events.length - 1].occurredAt);
  return Number.isNaN(first) || Number.isNaN(last) ? null : Math.max(0, last - first);
}

function lastGatewayName(events: readonly RelayEvent[]): string | null {
  return [...events].reverse().find((event) => event.gatewayName !== null)?.gatewayName ?? null;
}

function summarizeRequest(key: string, requestId: string, events: RelayEvent[]): RequestGroup {
  const started = events.find((event) => event.kind === "request-started");
  const completed = findLast(events, "request-completed");
  const status = requestStatus(events);
  return {
    key,
    requestId,
    events,
    status,
    promptPreview: started?.promptPreview ?? null,
    model: completed?.model ?? started?.model ?? null,
    finalGatewayName: completed?.gatewayName ?? lastGatewayName(events),
    durationMs: status === "in-progress" ? null : elapsedMs(events),
    inputTokens: completed?.inputTokens ?? null,
    outputTokens: completed?.outputTokens ?? null,
  };
}

function standaloneGroup(event: RelayEvent): RequestGroup {
  return {
    key: `event:${event.id}`,
    requestId: null,
    events: [event],
    status: null,
    promptPreview: null,
    model: event.model,
    finalGatewayName: event.gatewayName,
    durationMs: null,
    inputTokens: null,
    outputTokens: null,
  };
}

/**
 * Groups events (oldest first) by request, in order of each request's first
 * event. Events without a request id stand alone.
 */
export function groupByRequest(events: readonly RelayEvent[]): RequestGroup[] {
  const byRequest = new Map<string, RelayEvent[]>();
  const order: Array<{ requestId: string } | { event: RelayEvent }> = [];
  for (const event of events) {
    if (event.requestId === null) {
      order.push({ event });
      continue;
    }
    const bucket = byRequest.get(event.requestId);
    if (bucket) bucket.push(event);
    else {
      byRequest.set(event.requestId, [event]);
      order.push({ requestId: event.requestId });
    }
  }
  return order.map((item) =>
    "event" in item
      ? standaloneGroup(item.event)
      : summarizeRequest(item.requestId, item.requestId, byRequest.get(item.requestId) ?? []),
  );
}

/** Text for the live region when polling brings a finished request; null otherwise. */
export function announcementFor(event: RelayEvent): string | null {
  if (event.kind === "request-completed") return content.announceCompleted(event.gatewayName);
  if (event.kind === "request-failed") return content.announceFailed(event.detail);
  return null;
}
