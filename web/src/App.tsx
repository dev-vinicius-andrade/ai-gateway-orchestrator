import { NavLink, Outlet, type RouteObject } from "react-router-dom";

import { ErrorBoundary } from "./components/ErrorBoundary";
import { content } from "./content";
import { RequireAuth } from "./features/auth/AuthGate";
import { AuthProvider, type AuthState } from "./features/auth/AuthProvider";
import { SessionMenu } from "./features/auth/SessionMenu";
import { CompatibilityPage } from "./pages/CompatibilityPage";
import { DashboardPage } from "./pages/DashboardPage";
import { GatewayEditPage } from "./pages/GatewayEditPage";
import { GatewayListPage } from "./pages/GatewayListPage";
import { GatewayNewPage } from "./pages/GatewayNewPage";
import { HistoryPage } from "./pages/HistoryPage";
import { KeysPage } from "./pages/KeysPage";
import { LoginPage } from "./pages/LoginPage";
import { NotFoundPage } from "./pages/NotFoundPage";
import { PlaygroundPage } from "./pages/PlaygroundPage";
import { SessionDetailPage } from "./pages/SessionDetailPage";
import { SessionsPage } from "./pages/SessionsPage";
import { SetupPage } from "./pages/SetupPage";

/** App shell: skip link, header navigation and the routed main region. */
export function App() {
  return (
    <div className="app-shell">
      <a className="skip-link" href="#main-content">
        {content.skipToContent}
      </a>
      <header className="app-header">
        <span className="app-header__title">{content.appTitle}</span>
        <nav className="app-header__nav" aria-label={content.navLabel}>
          <NavLink to="/" end>
            {content.navDashboard}
          </NavLink>
          <NavLink to="/gateways">{content.navGateways}</NavLink>
          <NavLink to="/sessions">{content.navSessions}</NavLink>
          <NavLink to="/history">{content.navHistory}</NavLink>
          <NavLink to="/playground">{content.navPlayground}</NavLink>
          <NavLink to="/compatibility">{content.navCompatibility}</NavLink>
          <NavLink to="/keys">{content.navKeys}</NavLink>
        </nav>
        <SessionMenu />
      </header>
      <main id="main-content" className="app-main" tabIndex={-1}>
        <ErrorBoundary>
          <Outlet />
        </ErrorBoundary>
      </main>
    </div>
  );
}

export interface AppRoutesOptions {
  /** Starts from this session state instead of asking the server (tests). */
  initialAuthState?: AuthState;
}

/**
 * Route tree for the data router. The auth provider wraps everything;
 * setup and login stand outside the shell, every other page needs a
 * session. Unknown paths keep the shell and show a not-found view.
 */
export function createAppRoutes({ initialAuthState }: AppRoutesOptions = {}): RouteObject[] {
  return [
    {
      element: (
        <AuthProvider initialState={initialAuthState}>
          <Outlet />
        </AuthProvider>
      ),
      children: [
        { path: "/setup", element: <SetupPage /> },
        { path: "/login", element: <LoginPage /> },
        {
          element: (
            <RequireAuth>
              <App />
            </RequireAuth>
          ),
          children: [
            { path: "/", element: <DashboardPage /> },
            { path: "/gateways", element: <GatewayListPage /> },
            { path: "/gateways/new", element: <GatewayNewPage /> },
            { path: "/gateways/:id/edit", element: <GatewayEditPage /> },
            { path: "/sessions", element: <SessionsPage /> },
            { path: "/sessions/:sessionKey", element: <SessionDetailPage /> },
            { path: "/history", element: <HistoryPage /> },
            { path: "/playground", element: <PlaygroundPage /> },
            { path: "/compatibility", element: <CompatibilityPage /> },
            { path: "/keys", element: <KeysPage /> },
            { path: "*", element: <NotFoundPage /> },
          ],
        },
      ],
    },
  ];
}

export const appRoutes: RouteObject[] = createAppRoutes();
