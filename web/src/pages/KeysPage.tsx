import { useState } from "react";

import type { ApiKey, CreatedApiKey } from "../api/types";
import { ConfirmDialog } from "../components/ConfirmDialog";
import { EmptyState } from "../components/EmptyState";
import { ErrorState } from "../components/ErrorState";
import { Spinner } from "../components/Spinner";
import { ApiKeyReveal } from "../features/auth/ApiKeyReveal";
import { authContent } from "../features/auth/content";
import { ChangePasswordForm, type ChangePasswordClient } from "../features/keys/ChangePasswordForm";
import { CreateKeyForm } from "../features/keys/CreateKeyForm";
import { KeysTable } from "../features/keys/KeysTable";
import { useApiKeys, useRevokeFlow, type ApiKeysClient, type ApiKeysModel } from "../features/keys/useApiKeys";
import "../features/gateway-list/gateway-list.css";
import "../features/auth/auth.css";

const copy = authContent.keys;

function KeyList({ model, onRevoke }: { model: ApiKeysModel; onRevoke(key: ApiKey): void }) {
  const { keys, reload } = model;
  if (keys.status === "loading") return <Spinner />;
  if (keys.status === "error") return <ErrorState error={keys.error} onRetry={reload} />;
  if (keys.data.length === 0) return <EmptyState title={copy.emptyTitle} description={copy.emptyDescription} />;
  return <KeysTable keys={keys.data} onRevoke={onRevoke} />;
}

export interface KeysPageProps {
  client?: ApiKeysClient & ChangePasswordClient;
}

/** Managed API keys (list, create with a one-time reveal, revoke) and the admin password. */
export function KeysPage({ client }: KeysPageProps) {
  const model = useApiKeys(client);
  const revokeFlow = useRevokeFlow(model.revoke);
  const [revealed, setRevealed] = useState<CreatedApiKey | null>(null);

  return (
    <section className="keys-page">
      <h1 className="gateway-list-page__title">{copy.heading}</h1>
      <p className="gateway-list-page__hint">{copy.intro}</p>
      {model.legacyApiKeyConfigured ? (
        <div className="gateway-list-page__notice" role="status">
          {copy.legacyWarning}
        </div>
      ) : null}

      {revealed === null ? (
        <CreateKeyForm create={model.create} onCreated={setRevealed} />
      ) : (
        <ApiKeyReveal
          heading={copy.revealHeading(revealed.name)}
          apiKey={revealed.key}
          doneLabel={copy.revealDoneLabel}
          onDone={() => setRevealed(null)}
        />
      )}

      <section className="keys-section" aria-labelledby="keys-list-heading">
        <h2 id="keys-list-heading" className="keys-section__heading">
          {copy.listHeading}
        </h2>
        {revokeFlow.notice ? (
          <p className="keys-page__saved" role="status">
            {copy.revokedNotice(revokeFlow.notice)}
          </p>
        ) : null}
        {revokeFlow.error ? (
          <p className="auth-form__error" role="alert">
            {copy.revokeFailed(revokeFlow.error)}
          </p>
        ) : null}
        <KeyList model={model} onRevoke={revokeFlow.request} />
      </section>

      <ChangePasswordForm client={client} />

      {revokeFlow.target ? (
        <ConfirmDialog
          title={copy.revokeTitle(revokeFlow.target.name)}
          description={copy.revokeDescription}
          cancelLabel={copy.revokeCancel}
          confirmLabel={copy.revokeConfirm}
          busy={revokeFlow.busy}
          onConfirm={() => void revokeFlow.confirm()}
          onCancel={revokeFlow.cancel}
        />
      ) : null}
    </section>
  );
}
