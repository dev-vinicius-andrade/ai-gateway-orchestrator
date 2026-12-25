import type { GatewayUsage, UsageTotals } from "../../api/types";
import { ErrorState } from "../../components/ErrorState";
import { Spinner } from "../../components/Spinner";
import { historyContent } from "./content";
import { sumUsage, USAGE_PERIODS, type useUsage } from "./useUsage";

const content = historyContent.usage;

const NUMBER_COLUMNS = [
  "requests",
  "inputTokens",
  "cacheReadTokens",
  "cacheWriteTokens",
  "outputTokens",
] as const satisfies readonly (keyof UsageTotals)[];

function NumberCells({ totals }: { totals: UsageTotals }) {
  return NUMBER_COLUMNS.map((column) => (
    <td key={column} className="usage-table__number">
      {totals[column].toLocaleString()}
    </td>
  ));
}

function GatewayRows({ gateway }: { gateway: GatewayUsage }) {
  const onlyModel = gateway.models.length === 1 ? gateway.models[0] : null;
  const modelRows = gateway.models.length > 1 ? gateway.models : [];
  return (
    <>
      <tr>
        <th scope="row">
          {gateway.gatewayName}
          {onlyModel ? (
            <>
              {" "}
              <span className="usage-table__model">{onlyModel.modelId}</span>
            </>
          ) : null}
        </th>
        <NumberCells totals={gateway} />
      </tr>
      {modelRows.map((model) => (
        <tr key={model.modelId} className="usage-table__model-row">
          <th scope="row">
            <span className="usage-table__model">{model.modelId}</span>
          </th>
          <NumberCells totals={model} />
        </tr>
      ))}
    </>
  );
}

function UsageTable({ gateways, headingId }: { gateways: GatewayUsage[]; headingId: string }) {
  return (
    <div className="usage-table__scroll">
      <table className="usage-table" aria-labelledby={headingId}>
        <thead>
          <tr>
            <th scope="col">{content.columns.gateway}</th>
            {NUMBER_COLUMNS.map((column) => (
              <th key={column} scope="col" className="usage-table__number">
                {content.columns[column]}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {gateways.map((gateway) => (
            <GatewayRows key={gateway.gatewayId} gateway={gateway} />
          ))}
        </tbody>
        {gateways.length > 1 ? (
          <tfoot>
            <tr>
              <th scope="row">{content.total}</th>
              <NumberCells totals={sumUsage(gateways)} />
            </tr>
          </tfoot>
        ) : null}
      </table>
    </div>
  );
}

type Usage = ReturnType<typeof useUsage>;

function UsageBody({ usage, headingId }: { usage: Usage; headingId: string }) {
  const { state, refreshing, period, reload } = usage;
  if (state.status === "loading") return <Spinner />;
  if (state.status === "error") return <ErrorState error={state.error} onRetry={reload} />;
  const { gateways, days } = state.data;
  // An empty answer for the previous period says nothing about the new one.
  if (gateways.length === 0 && refreshing && days !== period) return <Spinner />;
  if (gateways.length === 0) return <p className="usage__empty">{content.empty}</p>;
  return <UsageTable gateways={gateways} headingId={headingId} />;
}

/** Requests and tokens per gateway for a selectable period. */
export function UsageSection({ usage }: { usage: Usage }) {
  const headingId = "usage-heading";

  return (
    <section className="usage" aria-labelledby={headingId}>
      <div className="usage__header">
        <div>
          <h2 id={headingId} className="usage__heading">
            {content.heading}
          </h2>
          <p className="usage__caption">{content.caption}</p>
        </div>
        <div className="usage__periods" role="group" aria-label={content.periodLabel}>
          {USAGE_PERIODS.map((days) => (
            <button
              key={days}
              type="button"
              className="button button--secondary usage__period"
              aria-pressed={days === usage.period}
              onClick={() => usage.setPeriod(days)}
            >
              {content.periods[days]}
            </button>
          ))}
        </div>
      </div>
      <div aria-busy={usage.refreshing}>
        <UsageBody usage={usage} headingId={headingId} />
      </div>
    </section>
  );
}
