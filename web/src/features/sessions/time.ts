import { sessionsContent as content } from "./content";

const SECOND = 1000;
const MINUTE = 60 * SECOND;
const HOUR = 60 * MINUTE;
const DAY = 24 * HOUR;

/** "just now", "12 s ago", "5 min ago", "3 h ago", "2 d ago"; the input when unparsable. */
export function formatRelative(iso: string, now: number = Date.now()): string {
  const at = Date.parse(iso);
  if (Number.isNaN(at)) return iso;
  const elapsed = Math.max(0, now - at);
  if (elapsed < 5 * SECOND) return content.relative.justNow;
  if (elapsed < MINUTE) return content.relative.seconds(Math.floor(elapsed / SECOND));
  if (elapsed < HOUR) return content.relative.minutes(Math.floor(elapsed / MINUTE));
  if (elapsed < DAY) return content.relative.hours(Math.floor(elapsed / HOUR));
  return content.relative.days(Math.floor(elapsed / DAY));
}

/** Local wall-clock time, "14:05:09"; the input when unparsable. */
export function formatClock(iso: string, { seconds = true }: { seconds?: boolean } = {}): string {
  const date = new Date(iso);
  if (Number.isNaN(date.getTime())) return iso;
  return date.toLocaleTimeString([], {
    hour: "2-digit",
    minute: "2-digit",
    ...(seconds ? { second: "2-digit" } : {}),
    hour12: false,
  });
}

/** Full local date and time for a tooltip. */
export function formatFull(iso: string): string {
  const date = new Date(iso);
  return Number.isNaN(date.getTime()) ? iso : date.toLocaleString();
}
