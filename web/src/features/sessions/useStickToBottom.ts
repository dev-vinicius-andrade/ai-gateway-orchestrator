import { useCallback, useLayoutEffect, useRef, useState } from "react";

/** Distance from the bottom (px) still counted as "at the bottom". */
const BOTTOM_SLACK_PX = 32;

function isAtBottom(element: HTMLElement): boolean {
  return element.scrollHeight - element.scrollTop - element.clientHeight <= BOTTOM_SLACK_PX;
}

function scrollToEnd(element: HTMLElement): void {
  element.scrollTop = element.scrollHeight;
}

/**
 * Keeps a scroll container pinned to its end while items are appended, unless
 * the user scrolled up: then the position stays put and `unseen` counts the
 * items that arrived below. Reaching the bottom (or `jumpToEnd`) clears it.
 */
export function useStickToBottom<T extends HTMLElement>(itemCount: number) {
  const containerRef = useRef<T>(null);
  const atBottomRef = useRef(true);
  const previousCountRef = useRef(itemCount);
  const [unseen, setUnseen] = useState(0);

  useLayoutEffect(() => {
    const added = itemCount - previousCountRef.current;
    previousCountRef.current = itemCount;
    const element = containerRef.current;
    if (element === null || added <= 0) return;
    if (atBottomRef.current) scrollToEnd(element);
    else setUnseen((count) => count + added);
  }, [itemCount]);

  const onScroll = useCallback(() => {
    const element = containerRef.current;
    if (element === null) return;
    atBottomRef.current = isAtBottom(element);
    if (atBottomRef.current) setUnseen(0);
  }, []);

  const jumpToEnd = useCallback(() => {
    const element = containerRef.current;
    if (element === null) return;
    scrollToEnd(element);
    atBottomRef.current = true;
    setUnseen(0);
  }, []);

  return { containerRef, onScroll, unseen, jumpToEnd };
}
