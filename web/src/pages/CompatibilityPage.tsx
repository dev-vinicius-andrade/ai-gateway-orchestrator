import { Link } from "react-router-dom";

import { ErrorState } from "../components/ErrorState";
import { Spinner } from "../components/Spinner";
import { CompatibilityCard } from "../features/compatibility/CompatibilityCard";
import { compatibilityContent as content } from "../features/compatibility/content";
import { useCompatibility } from "../features/compatibility/useCompatibility";
import "../features/dashboard/dashboard.css";
import "../features/compatibility/compatibility.css";

function Heading() {
  return <h1 className="dashboard__heading">{content.heading}</h1>;
}

export function CompatibilityPage() {
  const {
    gateways,
    isLoading,
    loadError,
    reload,
    checkStateOf,
    anyRunning,
    run,
    runAll,
    createCopy,
  } = useCompatibility();

  if (isLoading) {
    return (
      <section className="dashboard" aria-busy="true">
        <Heading />
        <Spinner />
      </section>
    );
  }

  if (loadError !== null || gateways === null) {
    return (
      <section className="dashboard">
        <Heading />
        {loadError ? <ErrorState error={loadError} onRetry={reload} /> : null}
      </section>
    );
  }

  if (gateways.length === 0) {
    return (
      <section className="dashboard">
        <Heading />
        <div className="empty-state">
          <h2 className="empty-state__title">{content.empty.title}</h2>
          <Link className="button button--primary compat__empty-action" to="/gateways/new">
            {content.empty.actionLabel}
          </Link>
        </div>
      </section>
    );
  }

  return (
    <section className="dashboard">
      <div className="dashboard__header">
        <Heading />
        <button
          type="button"
          className="button button--secondary compat__header-action"
          onClick={() => void runAll()}
          disabled={anyRunning}
        >
          {content.runAllLabel}
        </button>
      </div>
      <p className="compat__intro">{content.intro}</p>
      <ul className="dashboard__cards" aria-label={content.heading}>
        {gateways.map((gateway) => (
          <CompatibilityCard
            key={gateway.id}
            gateway={gateway}
            check={checkStateOf(gateway.id)}
            onRun={() => void run(gateway.id)}
            onCreateCopy={() => void createCopy(gateway.id)}
          />
        ))}
      </ul>
    </section>
  );
}
