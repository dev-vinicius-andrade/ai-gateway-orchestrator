import { useEffect, useRef, useState, type RefObject } from "react";

import { authContent } from "./content";

const FEEDBACK_MS = 2000;

type CopyOutcome = "idle" | "copied" | "manual";

function selectContents(target: HTMLElement | null): void {
  if (target === null) return;
  if (target instanceof HTMLInputElement || target instanceof HTMLTextAreaElement) {
    target.focus();
    target.select();
    return;
  }
  const selection = window.getSelection();
  if (selection === null) return;
  const range = document.createRange();
  range.selectNodeContents(target);
  selection.removeAllRanges();
  selection.addRange(range);
}

async function writeClipboard(text: string): Promise<boolean> {
  if (!navigator.clipboard?.writeText) return false;
  try {
    await navigator.clipboard.writeText(text);
    return true;
  } catch {
    return false;
  }
}

export interface CopyButtonProps {
  text: string;
  /** Accessible name, e.g. "Copy API key". */
  ariaLabel: string;
  /** Selected for a manual copy when the clipboard is unavailable (plain http). */
  fallbackTarget: RefObject<HTMLElement | null>;
}

/**
 * Copies `text`; says "Copied" for a moment. Without clipboard access it
 * selects the target so Ctrl+C works, and says so.
 */
export function CopyButton({ text, ariaLabel, fallbackTarget }: CopyButtonProps) {
  const [outcome, setOutcome] = useState<CopyOutcome>("idle");
  const timer = useRef<number | undefined>(undefined);

  useEffect(() => () => window.clearTimeout(timer.current), []);

  async function copy() {
    const copied = await writeClipboard(text);
    if (!copied) selectContents(fallbackTarget.current);
    setOutcome(copied ? "copied" : "manual");
    window.clearTimeout(timer.current);
    timer.current = window.setTimeout(() => setOutcome("idle"), FEEDBACK_MS);
  }

  const announcement =
    outcome === "copied" ? authContent.reveal.copiedAnnouncement : outcome === "manual" ? authContent.reveal.manualCopy : "";

  return (
    <span className="copy-button">
      <button type="button" className="button button--secondary" aria-label={ariaLabel} onClick={() => void copy()}>
        {outcome === "copied" ? authContent.reveal.copiedLabel : authContent.reveal.copyLabel}
      </button>
      <span className="copy-button__feedback" role="status">
        {announcement}
      </span>
    </span>
  );
}
