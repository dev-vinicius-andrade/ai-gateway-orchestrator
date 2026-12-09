import { NavLink, Route, Routes } from "react-router-dom";

import { ErrorBoundary } from "./components/ErrorBoundary";
import { content } from "./content";
import { DashboardPage } from "./pages/DashboardPage";
import { GatewayEditPage } from "./pages/GatewayEditPage";
import { GatewayListPage } from "./pages/GatewayListPage";
import { GatewayNewPage } from "./pages/GatewayNewPage";
import { HistoryPage } from "./pages/HistoryPage";
import { PlaygroundPage } from "./pages/PlaygroundPage";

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
        </nav>
      </header>
      <main id="main-content" className="app-main" tabIndex={-1}>
        <ErrorBoundary>
          <Routes>
            <Route path="/" element={<DashboardPage />} />
            <Route path="/gateways" element={<GatewayListPage />} />
            <Route path="/gateways/new" element={<GatewayNewPage />} />
            <Route path="/gateways/:id/edit" element={<GatewayEditPage />} />
            <Route path="/history" element={<HistoryPage />} />
            <Route path="/playground" element={<PlaygroundPage />} />
          </Routes>
        </ErrorBoundary>
      </main>
    </div>
  );
}
