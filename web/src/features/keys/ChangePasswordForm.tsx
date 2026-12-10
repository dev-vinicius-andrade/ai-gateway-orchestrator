import { useState } from "react";

import { apiClient } from "../../api/client";
import type { ChangePasswordRequest } from "../../api/types";
import { authContent } from "../auth/content";
import { FormError, FormTextField } from "../auth/FormTextField";
import { useValidatedForm, type FormValues } from "../auth/useValidatedForm";
import { compactErrors, confirmPasswordError, newPasswordError } from "../auth/validation";

const copy = authContent.password;

const FIELDS = ["currentPassword", "newPassword", "confirmPassword"] as const;
type PasswordField = (typeof FIELDS)[number];

export interface ChangePasswordClient {
  changePassword(req: ChangePasswordRequest): Promise<void>;
}

function validate(values: FormValues<PasswordField>) {
  return compactErrors({
    currentPassword: values.currentPassword === "" ? authContent.validation.required(copy.currentName) : undefined,
    newPassword: newPasswordError(values.newPassword, copy.newName),
    confirmPassword: confirmPasswordError(values.newPassword, values.confirmPassword, copy.confirmName),
  });
}

export function ChangePasswordForm({ client = apiClient }: { client?: ChangePasswordClient }) {
  const [changed, setChanged] = useState(false);
  const form = useValidatedForm<PasswordField, void>({
    fields: FIELDS,
    validate,
    submit: (values) => {
      setChanged(false);
      return client.changePassword({ currentPassword: values.currentPassword, newPassword: values.newPassword });
    },
    onSuccess: () => setChanged(true),
    resetOnSuccess: true,
  });

  return (
    <form className="keys-password" noValidate aria-labelledby="password-heading" onSubmit={(event) => void form.handleSubmit(event)}>
      <h2 id="password-heading" className="keys-section__heading">
        {copy.heading}
      </h2>
      <FormTextField
        form={form}
        name="currentPassword"
        idPrefix="password"
        type="password"
        label={copy.currentLabel}
        autoComplete="current-password"
      />
      <FormTextField
        form={form}
        name="newPassword"
        idPrefix="password"
        type="password"
        label={copy.newLabel}
        hint={copy.newHint}
        autoComplete="new-password"
      />
      <FormTextField
        form={form}
        name="confirmPassword"
        idPrefix="password"
        type="password"
        label={copy.confirmLabel}
        autoComplete="new-password"
      />
      <FormError message={form.formError} />
      {changed ? (
        <p className="keys-page__saved" role="status">
          {copy.success}
        </p>
      ) : null}
      <div>
        <button type="submit" className="button button--primary" disabled={form.submitting}>
          {form.submitting ? copy.submittingLabel : copy.submitLabel}
        </button>
      </div>
    </form>
  );
}
