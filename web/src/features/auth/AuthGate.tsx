import type { ReactNode } from "react";
import { Navigate, useLocation } from "react-router-dom";

import { ErrorState } from "../../components/ErrorState";
import { Spinner } from "../../components/Spinner";
import { AuthLayout } from "./AuthLayout";
import { useAuth, type AuthState } from "./AuthProvider";
import { authContent } from "./content";
import { loginPath } from "./safeNext";

/** Session check in progress or failed: shown by every gated screen. */
export function AuthPending({ state, onRetry }: { state: AuthState; onRetry(): void }) {
  return (
    <AuthLayout>
      {state.status === "error" ? (
        <ErrorState error={state.error} onRetry={onRetry} />
      ) : (
        <Spinner label={authContent.loadingLabel} />
      )}
    </AuthLayout>
  );
}

/**
 * Renders its children only for a signed-in admin. Setup pending sends every
 * route to /setup; no session sends it to /login, remembering the path
 * unless the admin logged out.
 */
export function RequireAuth({ children }: { children: ReactNode }) {
  const { state, reload } = useAuth();
  const location = useLocation();

  if (state.status === "loading" || state.status === "error") {
    return <AuthPending state={state} onRetry={reload} />;
  }
  if (state.status === "setup") return <Navigate to="/setup" replace />;
  if (state.status === "anonymous") {
    const remembered = state.reason === "logged-out" ? undefined : location.pathname + location.search;
    return <Navigate to={loginPath(remembered)} replace />;
  }
  return children;
}
