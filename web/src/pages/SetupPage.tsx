import { useState } from "react";
import { Navigate, useNavigate } from "react-router-dom";

import { apiClient } from "../api/client";
import type { SetupRequest, SetupResult } from "../api/types";
import { AuthPending } from "../features/auth/AuthGate";
import { AuthLayout } from "../features/auth/AuthLayout";
import { useAuth } from "../features/auth/AuthProvider";
import { ApiKeyReveal } from "../features/auth/ApiKeyReveal";
import { authContent } from "../features/auth/content";
import { FormError, FormTextField } from "../features/auth/FormTextField";
import { useValidatedForm, type FormValues } from "../features/auth/useValidatedForm";
import {
  compactErrors,
  confirmPasswordError,
  newPasswordError,
  requiredError,
  usernameError,
} from "../features/auth/validation";

const copy = authContent.setup;

const FIELDS = ["setupCode", "username", "password", "confirmPassword"] as const;
type SetupField = (typeof FIELDS)[number];

export interface SetupClient {
  completeSetup(req: SetupRequest): Promise<SetupResult>;
}

function validate(values: FormValues<SetupField>) {
  return compactErrors({
    setupCode: requiredError(values.setupCode, copy.codeName),
    username: usernameError(values.username, copy.usernameName),
    password: newPasswordError(values.password, copy.passwordName),
    confirmPassword: confirmPasswordError(values.password, values.confirmPassword, copy.confirmName),
  });
}

function SetupForm({ client, onCompleted }: { client: SetupClient; onCompleted(result: SetupResult): void }) {
  const form = useValidatedForm<SetupField, SetupResult>({
    fields: FIELDS,
    validate,
    submit: (values) =>
      client.completeSetup({
        setupCode: values.setupCode.trim(),
        username: values.username.trim(),
        password: values.password,
      }),
    onSuccess: onCompleted,
  });

  return (
    <form className="auth-form" noValidate onSubmit={(event) => void form.handleSubmit(event)}>
      <h1 className="auth-form__heading">{copy.heading}</h1>
      <p className="auth-form__intro">{copy.intro}</p>
      <FormTextField form={form} name="setupCode" idPrefix="setup" label={copy.codeLabel} hint={copy.codeHint} autoComplete="one-time-code" />
      <FormTextField form={form} name="username" idPrefix="setup" label={copy.usernameLabel} autoComplete="username" />
      <FormTextField
        form={form}
        name="password"
        idPrefix="setup"
        type="password"
        label={copy.passwordLabel}
        hint={copy.passwordHint}
        autoComplete="new-password"
      />
      <FormTextField
        form={form}
        name="confirmPassword"
        idPrefix="setup"
        type="password"
        label={copy.confirmLabel}
        autoComplete="new-password"
      />
      <FormError message={form.formError} />
      <button type="submit" className="button button--primary" disabled={form.submitting}>
        {form.submitting ? copy.submittingLabel : copy.submitLabel}
      </button>
    </form>
  );
}

/**
 * First run: the admin enters the setup code from the API log and creates
 * the account; the first API key is then shown once.
 */
export function SetupPage({ client = apiClient }: { client?: SetupClient }) {
  const { state, signedIn, reload } = useAuth();
  const navigate = useNavigate();
  const [result, setResult] = useState<SetupResult | null>(null);

  function handleCompleted(completed: SetupResult) {
    setResult(completed);
    signedIn(completed.username);
  }

  if (result !== null) {
    return (
      <AuthLayout>
        <ApiKeyReveal
          heading={copy.revealHeading}
          intro={copy.revealIntro}
          apiKey={result.apiKey.key}
          doneLabel={copy.continueLabel}
          onDone={() => navigate("/", { replace: true })}
        />
      </AuthLayout>
    );
  }
  if (state.status === "loading" || state.status === "error") return <AuthPending state={state} onRetry={reload} />;
  if (state.status === "authenticated") return <Navigate to="/" replace />;
  if (state.status === "anonymous") return <Navigate to="/login" replace />;

  return (
    <AuthLayout>
      <SetupForm client={client} onCompleted={handleCompleted} />
    </AuthLayout>
  );
}
