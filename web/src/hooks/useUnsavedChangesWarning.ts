import { useCallback, useEffect, type RefObject } from "react";
import { useBlocker, type BlockerFunction } from "react-router-dom";

export interface UnsavedChangesGuard {
  /** True while an in-app navigation waits for the user's decision. */
  blocked: boolean;
  /** Continues the blocked navigation, dropping the unsaved changes. */
  discard(): void;
  /** Cancels the blocked navigation and stays on the form. */
  keepEditing(): void;
}

export interface UnsavedChangesOptions {
  /**
   * While `current` is true navigation is never blocked, e.g. during a save
   * whose success handler redirects away from the form.
   */
  suspendedRef?: RefObject<boolean>;
}

/**
 * Guards unsaved changes while `dirty`: in-app navigation to another path
 * is held until the user discards or keeps editing (needs a data router),
 * and the browser confirms a reload, tab close or external navigation.
 */
export function useUnsavedChangesWarning(
  dirty: boolean,
  { suspendedRef }: UnsavedChangesOptions = {},
): UnsavedChangesGuard {
  const shouldBlock = useCallback<BlockerFunction>(
    ({ currentLocation, nextLocation }) =>
      dirty &&
      suspendedRef?.current !== true &&
      currentLocation.pathname !== nextLocation.pathname,
    [dirty, suspendedRef],
  );
  const blocker = useBlocker(shouldBlock);

  useEffect(() => {
    if (!dirty) return;
    function handleBeforeUnload(event: BeforeUnloadEvent) {
      event.preventDefault();
      // Legacy browsers only show the prompt when returnValue is set.
      event.returnValue = "";
    }
    window.addEventListener("beforeunload", handleBeforeUnload);
    return () => window.removeEventListener("beforeunload", handleBeforeUnload);
  }, [dirty]);

  return {
    blocked: blocker.state === "blocked",
    discard: () => blocker.proceed?.(),
    keepEditing: () => blocker.reset?.(),
  };
}
