import type { ApiKey } from "../../api/types";
import { authContent } from "../auth/content";

const copy = authContent.keys;

function formatDate(iso: string): string {
  const date = new Date(iso);
  return Number.isNaN(date.getTime()) ? iso : date.toLocaleString();
}

function KeyRow({ apiKey, onRevoke }: { apiKey: ApiKey; onRevoke(key: ApiKey): void }) {
  const revoked = apiKey.revokedAt !== null;
  return (
    <tr className={revoked ? "keys-table__row keys-table__row--revoked" : "keys-table__row"}>
      <th scope="row" className="keys-table__name">
        {apiKey.name}
      </th>
      <td className="keys-table__mono">{copy.maskedKey(apiKey.prefix)}</td>
      <td>
        <time dateTime={apiKey.createdAt}>{formatDate(apiKey.createdAt)}</time>
      </td>
      <td>
        {apiKey.lastUsedAt === null ? (
          copy.never
        ) : (
          <time dateTime={apiKey.lastUsedAt}>{formatDate(apiKey.lastUsedAt)}</time>
        )}
      </td>
      <td>
        <span className={revoked ? "status-badge" : "status-badge status-badge--ok"}>
          {revoked ? copy.revoked : copy.active}
        </span>
      </td>
      <td className="keys-table__actions">
        {revoked ? null : (
          <button
            type="button"
            className="button button--danger keys-table__revoke"
            aria-label={copy.revokeAriaLabel(apiKey.name)}
            onClick={() => onRevoke(apiKey)}
          >
            {copy.revokeLabel}
          </button>
        )}
      </td>
    </tr>
  );
}

/** Every key with its masked prefix; the full secret is never available here. */
export function KeysTable({ keys, onRevoke }: { keys: ApiKey[]; onRevoke(key: ApiKey): void }) {
  return (
    <div className="keys-table__scroll">
      <table className="keys-table" aria-label={copy.tableLabel}>
        <thead>
          <tr>
            <th scope="col">{copy.columns.name}</th>
            <th scope="col">{copy.columns.key}</th>
            <th scope="col">{copy.columns.created}</th>
            <th scope="col">{copy.columns.lastUsed}</th>
            <th scope="col">{copy.columns.status}</th>
            <th scope="col">
              <span className="visually-hidden">{copy.columns.actions}</span>
            </th>
          </tr>
        </thead>
        <tbody>
          {keys.map((apiKey) => (
            <KeyRow key={apiKey.id} apiKey={apiKey} onRevoke={onRevoke} />
          ))}
        </tbody>
      </table>
    </div>
  );
}
