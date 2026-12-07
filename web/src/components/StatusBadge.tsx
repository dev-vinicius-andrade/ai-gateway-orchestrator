import type { ReactNode } from "react";

export type StatusBadgeTone = "ok" | "warn" | "error" | "neutral";

export interface StatusBadgeProps {
  tone: StatusBadgeTone;
  children: ReactNode;
}

export function StatusBadge({ tone, children }: StatusBadgeProps) {
  return (
    <span className={`status-badge status-badge--${tone}`}>{children}</span>
  );
}
