import { useEffect } from "react";

/**
 * Asks the browser to confirm a reload, tab close or external navigation
 * while `active`. In-app navigation is not covered: the app mounts a
 * <BrowserRouter>, and react-router's useBlocker needs a data router.
 */
export function useUnsavedChangesWarning(active: boolean): void {
  useEffect(() => {
    if (!active) return;
    function handleBeforeUnload(event: BeforeUnloadEvent) {
      event.preventDefault();
      // Legacy browsers only show the prompt when returnValue is set.
      event.returnValue = "";
    }
    window.addEventListener("beforeunload", handleBeforeUnload);
    return () => window.removeEventListener("beforeunload", handleBeforeUnload);
  }, [active]);
}
