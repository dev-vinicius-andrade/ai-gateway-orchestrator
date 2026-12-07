import { ApiError } from "../api/client";
import { content } from "../content";

export interface ErrorStateProps {
  error: ApiError | Error;
  onRetry?(): void;
  /** Overrides the headline; the error boundary keeps its generic title. */
  headline?: string;
}

/**
 * Operator-framed failure. An error that is not an ApiError means the
 * request never reached the API, so the headline asks the operator question
 * and the raw detail moves to muted secondary text; an ApiError already
 * carries a server-written message and is shown as-is.
 */
export function ErrorState({
  error,
  onRetry,
  headline: headlineOverride,
}: ErrorStateProps) {
  const detail =
    error instanceof Error && error.message ? error.message : "Unknown error";
  const reachedApi = error instanceof ApiError;
  const headline =
    headlineOverride ?? (reachedApi ? detail : content.errorNetworkMessage);
  return (
    <div className="error-state" role="alert">
      <h2 className="error-state__title">{headline}</h2>
      {headline === detail ? null : (
        <p className="error-state__detail">{detail}</p>
      )}
      {onRetry ? (
        <button type="button" className="button button--secondary" onClick={onRetry}>
          {content.retryLabel}
        </button>
      ) : null}
    </div>
  );
}
