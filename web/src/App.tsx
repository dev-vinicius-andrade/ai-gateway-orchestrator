import { NavLink, Route, Routes } from "react-router-dom";

import { ErrorBoundary } from "./components/ErrorBoundary";
import { content } from "./content";
import { DashboardPage } from "./pages/DashboardPage";
import { GatewayEditPage } from "./pages/GatewayEditPage";
import { GatewayListPage } from "./pages/GatewayListPage";
import { GatewayNewPage } from "./pages/GatewayNewPage";
import { HistoryPage } from "./pages/HistoryPage";

export function App() {
  return (
    <div className="app-shell">
      <header className="app-header">
        <span className="app-header__title">{content.appTitle}</span>
        <nav className="app-header__nav" aria-label={content.navLabel}>
          <NavLink to="/" end>
            {content.navDashboard}
          </NavLink>
          <NavLink to="/gateways">{content.navGateways}</NavLink>
          <NavLink to="/history">{content.navHistory}</NavLink>
        </nav>
      </header>
      <main className="app-main">
        <ErrorBoundary>
          <Routes>
            <Route path="/" element={<DashboardPage />} />
            <Route path="/gateways" element={<GatewayListPage />} />
            <Route path="/gateways/new" element={<GatewayNewPage />} />
            <Route path="/gateways/:id/edit" element={<GatewayEditPage />} />
            <Route path="/history" element={<HistoryPage />} />
          </Routes>
        </ErrorBoundary>
      </main>
    </div>
  );
}
