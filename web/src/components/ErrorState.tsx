import type { ApiError } from "../api/client";
import { content } from "../content";

export interface ErrorStateProps {
  error: ApiError | Error;
  onRetry?(): void;
}

export function ErrorState({ error, onRetry }: ErrorStateProps) {
  const detail =
    error instanceof Error && error.message ? error.message : "Unknown error";
  return (
    <div className="error-state" role="alert">
      <h2 className="error-state__title">{content.errorStateTitle}</h2>
      <p className="error-state__detail">{detail}</p>
      {onRetry ? (
        <button type="button" className="button button--secondary" onClick={onRetry}>
          {content.retryLabel}
        </button>
      ) : null}
    </div>
  );
}
