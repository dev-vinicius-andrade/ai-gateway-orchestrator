import type { ReactNode } from "react";

import { content } from "../../content";
import "./auth.css";

/** Standalone card for the screens shown before the app shell (setup, login, session check). */
export function AuthLayout({ children }: { children: ReactNode }) {
  return (
    <div className="auth-layout">
      <main id="main-content" className="auth-layout__main" tabIndex={-1}>
        <div className="auth-card">
          <p className="auth-card__brand">{content.appTitle}</p>
          {children}
        </div>
      </main>
    </div>
  );
}
