import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from "react";

import { ApiError, apiClient, onUnauthorized } from "../../api/client";
import type { CurrentUser, SetupStatus } from "../../api/types";

/**
 * Why there is no session: none yet on load, it expired mid-session (a 401),
 * or the admin logged out. Only the first two remember where the user was.
 */
export type AnonymousReason = "no-session" | "expired" | "logged-out";

export type AuthState =
  | { status: "loading" }
  | { status: "error"; error: Error }
  | { status: "setup" }
  | { status: "anonymous"; reason: AnonymousReason }
  | { status: "authenticated"; username: string };

export interface AuthClient {
  getSetupStatus(): Promise<SetupStatus>;
  getCurrentUser(): Promise<CurrentUser>;
}

export interface AuthContextValue {
  state: AuthState;
  /** After login or setup: the server already set the session cookie. */
  signedIn(username: string): void;
  /** After logout. */
  signedOut(): void;
  /** Loads setup status and the session again (retry after an error). */
  reload(): void;
}

const AuthContext = createContext<AuthContextValue | null>(null);

async function loadAuthState(client: AuthClient): Promise<AuthState> {
  const setup = await client.getSetupStatus();
  if (setup.setupRequired) return { status: "setup" };
  try {
    const user = await client.getCurrentUser();
    return { status: "authenticated", username: user.username };
  } catch (error) {
    if (error instanceof ApiError && error.status === 401) {
      return { status: "anonymous", reason: "no-session" };
    }
    throw error;
  }
}

function toError(error: unknown): Error {
  return error instanceof Error ? error : new Error(String(error));
}

function expireSession(state: AuthState): AuthState {
  return state.status === "authenticated" ? { status: "anonymous", reason: "expired" } : state;
}

export interface AuthProviderProps {
  children: ReactNode;
  /** Skips the initial load and starts from this state (tests, embedding). */
  initialState?: AuthState;
  client?: AuthClient;
}

/**
 * Loads setup status then the current user, and ends the session on any
 * 401 the API client reports.
 */
export function AuthProvider({ children, initialState, client = apiClient }: AuthProviderProps) {
  const [state, setState] = useState<AuthState>(initialState ?? { status: "loading" });
  // null: the seeded initial state stands until reload() is called.
  const [loadKey, setLoadKey] = useState<number | null>(initialState === undefined ? 0 : null);

  useEffect(() => {
    if (loadKey === null) return;
    let cancelled = false;
    setState({ status: "loading" });
    loadAuthState(client).then(
      (next) => {
        if (!cancelled) setState(next);
      },
      (error: unknown) => {
        if (!cancelled) setState({ status: "error", error: toError(error) });
      },
    );
    return () => {
      cancelled = true;
    };
  }, [loadKey, client]);

  useEffect(() => onUnauthorized(() => setState(expireSession)), []);

  const signedIn = useCallback((username: string) => setState({ status: "authenticated", username }), []);
  const signedOut = useCallback(() => setState({ status: "anonymous", reason: "logged-out" }), []);
  const reload = useCallback(() => setLoadKey((key) => (key ?? 0) + 1), []);

  const value = useMemo(() => ({ state, signedIn, signedOut, reload }), [state, signedIn, signedOut, reload]);

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth(): AuthContextValue {
  const value = useContext(AuthContext);
  if (value === null) throw new Error("useAuth must be used inside <AuthProvider>.");
  return value;
}
