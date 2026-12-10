import { useCallback, useRef, useState } from "react";

import { apiClient } from "../../api/client";
import type { RelayEvent } from "../../api/types";
import { usePolling } from "../../hooks/usePolling";
import { announcementFor, mergeEvents } from "./events";

export const TIMELINE_POLL_MS = 3000;

export type TimelineState =
  | { status: "loading" }
  | { status: "error"; error: Error }
  | { status: "ready"; events: RelayEvent[]; stale: boolean };

function asError(error: unknown): Error {
  return error instanceof Error ? error : new Error(String(error));
}

function lastOccurredAt(events: readonly RelayEvent[] | null): string | undefined {
  return events && events.length > 0 ? events[events.length - 1].occurredAt : undefined;
}

function announcementOf(events: readonly RelayEvent[]): string | null {
  const texts = events.map(announcementFor).filter((text): text is string => text !== null);
  return texts.length === 0 ? null : texts.join(" ");
}

/**
 * One session's events, oldest first. The first call loads everything; then
 * every 3 s (while the page is visible) only events after the last one known
 * are asked for and appended, skipping ids already shown. Requests that finish
 * during polling (not on the first load) produce an announcement.
 * Remount (key the caller by session) to switch sessions.
 */
export function useSessionTimeline(sessionKey: string) {
  const [state, setState] = useState<TimelineState>({ status: "loading" });
  const [announcement, setAnnouncement] = useState("");
  const eventsRef = useRef<RelayEvent[] | null>(null);

  const load = useCallback(async () => {
    const known = eventsRef.current;
    const after = lastOccurredAt(known);
    try {
      const incoming = await apiClient.listSessionEvents(sessionKey, after === undefined ? {} : { after });
      const merged = mergeEvents(known ?? [], incoming);
      const knownIds = new Set((known ?? []).map((event) => event.id));
      const fresh = merged.filter((event) => !knownIds.has(event.id));
      if (known !== null && fresh.length === 0) {
        setState((previous) => (previous.status === "ready" && !previous.stale ? previous : { status: "ready", events: known, stale: false }));
        return;
      }
      eventsRef.current = merged;
      setState({ status: "ready", events: merged, stale: false });
      const text = known === null ? null : announcementOf(fresh);
      if (text !== null) setAnnouncement(text);
    } catch (error) {
      setState((previous) =>
        previous.status === "ready" ? { ...previous, stale: true } : { status: "error", error: asError(error) },
      );
    }
  }, [sessionKey]);

  usePolling(load, TIMELINE_POLL_MS);

  const retry = useCallback(() => {
    setState({ status: "loading" });
    void load();
  }, [load]);

  return { state, announcement, retry };
}
