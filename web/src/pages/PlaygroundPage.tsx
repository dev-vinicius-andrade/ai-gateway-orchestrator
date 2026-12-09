import { useState, type FormEvent, type KeyboardEvent } from "react";
import { Link } from "react-router-dom";

import { ApiError } from "../api/client";
import type { PromptResponse } from "../api/types";
import { ErrorState } from "../components/ErrorState";
import { Field } from "../components/Field";
import { StatusBadge } from "../components/StatusBadge";
import { playgroundContent as content } from "../features/playground/content";
import "../features/playground/playground.css";
import { usePlayground, type PlaygroundResult } from "../features/playground/usePlayground";

const ERROR_LINKS: Record<number, { to: string; label: string }> = {
  502: { to: "/history", label: content.allFailedLinkLabel },
  503: { to: "/gateways/new", label: content.noGatewaysLinkLabel },
};

function isSubmitShortcut(event: KeyboardEvent<HTMLTextAreaElement>): boolean {
  return event.key === "Enter" && (event.ctrlKey || event.metaKey);
}

function historyEntryPath(historyEntryId: string): string {
  return `/history?entry=${encodeURIComponent(historyEntryId)}`;
}

function FailoverNote({ historyEntryId }: { historyEntryId: string | null | undefined }) {
  return (
    <>
      <StatusBadge tone="warn">{content.failoverBadge}</StatusBadge>
      {historyEntryId ? (
        <Link className="playground-result__link" to={historyEntryPath(historyEntryId)}>
          {content.seeAttemptsLinkLabel}
        </Link>
      ) : null}
    </>
  );
}

function PromptSuccess({ response }: { response: PromptResponse }) {
  const failedOver = response.attempts !== undefined && response.attempts > 1;
  return (
    <div className="playground-result">
      <p className="playground-result__content">
        {response.content}
      </p>
      <div className="playground-result__footer">
        <p className="playground-result__meta">
          {content.meta(response.modelUsed, response.tokensUsed, response.servedByGatewayName)}
        </p>
        {failedOver ? <FailoverNote historyEntryId={response.historyEntryId} /> : null}
      </div>
    </div>
  );
}

function PromptFailure({ error }: { error: Error }) {
  const link = error instanceof ApiError ? ERROR_LINKS[error.status] : undefined;
  return (
    <div className="playground-failure">
      <ErrorState error={error} />
      {link ? (
        <Link className="button button--secondary" to={link.to}>
          {link.label}
        </Link>
      ) : null}
    </div>
  );
}

function PromptResult({ result }: { result: PlaygroundResult }) {
  if (result.status === "success") return <PromptSuccess response={result.response} />;
  if (result.status === "error") return <PromptFailure error={result.error} />;
  return null;
}

export function PlaygroundPage() {
  const { result, sending, send } = usePlayground();
  const [systemPrompt, setSystemPrompt] = useState("");
  const [message, setMessage] = useState("");
  const [messageError, setMessageError] = useState<string | undefined>();

  function handleSubmit(event: FormEvent) {
    event.preventDefault();
    if (sending) return;
    if (message.trim() === "") {
      setMessageError(content.messageRequired);
      return;
    }
    void send({ systemPrompt, message });
  }

  function handleMessageKeyDown(event: KeyboardEvent<HTMLTextAreaElement>) {
    if (!isSubmitShortcut(event)) return;
    event.preventDefault();
    event.currentTarget.form?.requestSubmit();
  }

  function handleMessageChange(value: string) {
    setMessage(value);
    setMessageError(undefined);
  }

  return (
    <section className="playground">
      <h1 className="playground__heading">{content.heading}</h1>
      <form className="playground-form" onSubmit={handleSubmit} noValidate>
        <Field label={content.systemPromptLabel} htmlFor="playground-system">
          <textarea
            id="playground-system"
            rows={3}
            value={systemPrompt}
            onChange={(event) => setSystemPrompt(event.target.value)}
          />
        </Field>
        <Field label={content.messageLabel} htmlFor="playground-message" error={messageError}>
          <textarea
            id="playground-message"
            rows={6}
            required
            aria-invalid={messageError ? true : undefined}
            value={message}
            onChange={(event) => handleMessageChange(event.target.value)}
            onKeyDown={handleMessageKeyDown}
          />
        </Field>
        <div className="playground-form__actions">
          <button type="submit" className="button button--primary" disabled={sending}>
            {sending ? content.sendingLabel : content.sendLabel}
          </button>
        </div>
      </form>
      <div className="playground__result" aria-live="polite">
        <PromptResult result={result} />
      </div>
    </section>
  );
}
