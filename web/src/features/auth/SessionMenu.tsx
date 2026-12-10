import { useState } from "react";
import { useNavigate } from "react-router-dom";

import { apiClient } from "../../api/client";
import { useAuth } from "./AuthProvider";
import { authContent } from "./content";
import "./auth.css";

export interface LogoutClient {
  logout(): Promise<void>;
}

/**
 * Header username and "Log out". The local session ends even when the
 * request fails: the next load asks the server again anyway.
 */
export function SessionMenu({ client = apiClient }: { client?: LogoutClient }) {
  const { state, signedOut } = useAuth();
  const navigate = useNavigate();
  const [busy, setBusy] = useState(false);

  if (state.status !== "authenticated") return null;

  async function logout() {
    setBusy(true);
    try {
      await client.logout();
    } catch {
      // A 401 means the session was already gone; other failures still end it locally.
    } finally {
      signedOut();
      navigate("/login", { replace: true });
    }
  }

  return (
    <div className="app-header__session">
      <span className="app-header__user" title={authContent.header.signedInAs(state.username)}>
        {state.username}
      </span>
      <button type="button" className="button button--secondary" onClick={() => void logout()} disabled={busy}>
        {authContent.header.logoutLabel}
      </button>
    </div>
  );
}
