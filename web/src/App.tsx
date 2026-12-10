import { NavLink, Outlet, type RouteObject } from "react-router-dom";

import { ErrorBoundary } from "./components/ErrorBoundary";
import { content } from "./content";
import { CompatibilityPage } from "./pages/CompatibilityPage";
import { DashboardPage } from "./pages/DashboardPage";
import { GatewayEditPage } from "./pages/GatewayEditPage";
import { GatewayListPage } from "./pages/GatewayListPage";
import { GatewayNewPage } from "./pages/GatewayNewPage";
import { HistoryPage } from "./pages/HistoryPage";
import { NotFoundPage } from "./pages/NotFoundPage";
import { PlaygroundPage } from "./pages/PlaygroundPage";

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
          <NavLink to="/history">{content.navHistory}</NavLink>
          <NavLink to="/playground">{content.navPlayground}</NavLink>
          <NavLink to="/compatibility">{content.navCompatibility}</NavLink>
        </nav>
      </header>
      <main id="main-content" className="app-main" tabIndex={-1}>
        <ErrorBoundary>
          <Outlet />
        </ErrorBoundary>
      </main>
    </div>
  );
}

/**
 * Route tree for the data router. Unknown paths keep the shell and show a
 * not-found view in the main region.
 */
export const appRoutes: RouteObject[] = [
  {
    element: <App />,
    children: [
      { path: "/", element: <DashboardPage /> },
      { path: "/gateways", element: <GatewayListPage /> },
      { path: "/gateways/new", element: <GatewayNewPage /> },
      { path: "/gateways/:id/edit", element: <GatewayEditPage /> },
      { path: "/history", element: <HistoryPage /> },
      { path: "/playground", element: <PlaygroundPage /> },
      { path: "/compatibility", element: <CompatibilityPage /> },
      { path: "*", element: <NotFoundPage /> },
    ],
  },
];
