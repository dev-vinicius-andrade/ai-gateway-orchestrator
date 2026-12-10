import { Link } from "react-router-dom";

import type {
  ClaudeCodeVerdict,
  CompatibilityCheck,
  CompatibilityOutcome,
  GatewayConfiguration,
} from "../../api/types";
import { StatusBadge, type StatusBadgeTone } from "../../components/StatusBadge";
import { GatewayActivityBadges } from "../gateway-list/GatewayActivityBadges";
import { compatibilityContent as content } from "./content";
import type { CopyState, GatewayCheckState } from "./useCompatibility";

const VERDICT_TONE: Record<ClaudeCodeVerdict, StatusBadgeTone> = {
  ready: "ok",
  convertible: "warn",
  unsupported: "error",
  "claude-code-only": "neutral",
};

const OUTCOME_TONE: Record<CompatibilityOutcome, StatusBadgeTone> = {
  passed: "ok",
  failed: "error",
  skipped: "neutral",
};

function durationText(check: CompatibilityCheck): string {
  return check.outcome === "skipped" ? content.emptyValue : content.duration(check.durationMs);
}

function ChecksTable({
  gatewayName,
  checks,
}: {
  gatewayName: string;
  checks: CompatibilityCheck[];
}) {
  return (
    <div className="compat-checks">
      <table className="compat-checks__table" aria-label={content.checksTableLabel(gatewayName)}>
        <thead>
          <tr>
            <th scope="col">{content.columns.check}</th>
            <th scope="col">{content.columns.result}</th>
            <th scope="col">{content.columns.http}</th>
            <th scope="col">{content.columns.time}</th>
            <th scope="col">{content.columns.detail}</th>
          </tr>
        </thead>
        <tbody>
          {checks.map((check) => (
            <tr key={check.id}>
              <th scope="row" className="compat-checks__label">
                {check.label}
              </th>
              <td>
                <StatusBadge tone={OUTCOME_TONE[check.outcome]}>
                  {content.outcome[check.outcome]}
                </StatusBadge>
              </td>
              <td className="compat-checks__mono">{check.httpStatus ?? content.emptyValue}</td>
              <td className="compat-checks__mono">{durationText(check)}</td>
              <td className="compat-checks__detail">{check.detail ?? ""}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

function CopyFeedback({ copy }: { copy: CopyState }) {
  if (copy.status === "created") {
    return (
      <p className="compat-card__note compat-card__note--ok" role="status">
        {content.copyCreated(copy.gateway.name, copy.gateway.priority)}{" "}
        <Link to={`/gateways/${encodeURIComponent(copy.gateway.id)}/edit`}>
          {content.copyEditLink}
        </Link>
      </p>
    );
  }
  if (copy.status === "error") {
    return (
      <p className="compat-card__note compat-card__note--error" role="alert">
        {copy.message}
      </p>
    );
  }
  return null;
}

export interface CompatibilityCardProps {
  gateway: GatewayConfiguration;
  check: GatewayCheckState;
  onRun(): void;
  onCreateCopy(): void;
}

export function CompatibilityCard({ gateway, check, onRun, onCreateCopy }: CompatibilityCardProps) {
  const { result, running, error, copy } = check;
  const verdict = result?.claudeCode.verdict;
  const showCopyButton =
    verdict === "convertible" && copy.status !== "created";

  return (
    <li className="dashboard-card" aria-busy={running} aria-label={gateway.name}>
      <div className="dashboard-card__header">
        <div className="compat-card__title">
          <h2 className="dashboard-card__name">{gateway.name}</h2>
          <GatewayActivityBadges gateway={gateway} />
        </div>
        {verdict ? (
          <StatusBadge tone={VERDICT_TONE[verdict]}>{content.verdict[verdict]}</StatusBadge>
        ) : null}
      </div>
      {result ? <p className="compat-card__message">{result.claudeCode.message}</p> : null}
      <dl className="dashboard-card__meta">
        <div>
          <dt>{content.labels.priority}</dt>
          <dd>{gateway.priority}</dd>
        </div>
        <div>
          <dt>{content.labels.provider}</dt>
          <dd>{gateway.providerType}</dd>
        </div>
        <div>
          <dt>{content.labels.model}</dt>
          <dd>{gateway.modelId}</dd>
        </div>
        <div>
          <dt>{content.labels.baseUrl}</dt>
          <dd>{result?.baseUrl ?? content.emptyValue}</dd>
        </div>
      </dl>
      {result ? <ChecksTable gatewayName={gateway.name} checks={result.checks} /> : null}
      {error ? (
        <p className="compat-card__note compat-card__note--error" role="alert">
          {error}
        </p>
      ) : null}
      <CopyFeedback copy={copy} />
      <div className="compat-card__actions">
        <button
          type="button"
          className="button button--secondary"
          onClick={onRun}
          disabled={running}
        >
          {running ? content.runningLabel : content.runLabel}
        </button>
        {showCopyButton ? (
          <button
            type="button"
            className="button button--primary"
            onClick={onCreateCopy}
            disabled={copy.status === "pending"}
          >
            {copy.status === "pending" ? content.copyingLabel : content.copyLabel}
          </button>
        ) : null}
        {running ? <span className="compat-card__muted">{content.runningNote}</span> : null}
      </div>
    </li>
  );
}
