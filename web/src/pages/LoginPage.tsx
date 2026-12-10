import { Navigate, useSearchParams } from "react-router-dom";

import { apiClient } from "../api/client";
import type { CurrentUser, LoginRequest } from "../api/types";
import { AuthPending } from "../features/auth/AuthGate";
import { AuthLayout } from "../features/auth/AuthLayout";
import { useAuth } from "../features/auth/AuthProvider";
import { authContent } from "../features/auth/content";
import { FormError, FormTextField } from "../features/auth/FormTextField";
import { useValidatedForm, type FormValues } from "../features/auth/useValidatedForm";
import { compactErrors, requiredError } from "../features/auth/validation";
import { safeNext } from "../features/auth/safeNext";

const copy = authContent.login;

const FIELDS = ["username", "password"] as const;
type LoginField = (typeof FIELDS)[number];

export interface LoginClient {
  login(req: LoginRequest): Promise<CurrentUser>;
}

function validate(values: FormValues<LoginField>) {
  return compactErrors({
    username: requiredError(values.username, copy.usernameName),
    password: values.password === "" ? authContent.validation.required(copy.passwordName) : undefined,
  });
}

function LoginForm({ client, onSignedIn }: { client: LoginClient; onSignedIn(username: string): void }) {
  const form = useValidatedForm<LoginField, CurrentUser>({
    fields: FIELDS,
    validate,
    submit: (values) => client.login({ username: values.username.trim(), password: values.password }),
    onSuccess: (user) => onSignedIn(user.username),
  });

  return (
    <form className="auth-form" noValidate onSubmit={(event) => void form.handleSubmit(event)}>
      <h1 className="auth-form__heading">{copy.heading}</h1>
      <FormTextField form={form} name="username" idPrefix="login" label={copy.usernameLabel} autoComplete="username" />
      <FormTextField
        form={form}
        name="password"
        idPrefix="login"
        type="password"
        label={copy.passwordLabel}
        autoComplete="current-password"
      />
      <FormError message={form.formError} />
      <button type="submit" className="button button--primary" disabled={form.submitting}>
        {form.submitting ? copy.submittingLabel : copy.submitLabel}
      </button>
    </form>
  );
}

/** Admin sign-in; afterwards goes to `?next=` when it is a same-origin path. */
export function LoginPage({ client = apiClient }: { client?: LoginClient }) {
  const { state, signedIn, reload } = useAuth();
  const [params] = useSearchParams();

  if (state.status === "loading" || state.status === "error") return <AuthPending state={state} onRetry={reload} />;
  if (state.status === "setup") return <Navigate to="/setup" replace />;
  if (state.status === "authenticated") return <Navigate to={safeNext(params.get("next"))} replace />;

  return (
    <AuthLayout>
      <LoginForm client={client} onSignedIn={signedIn} />
    </AuthLayout>
  );
}
