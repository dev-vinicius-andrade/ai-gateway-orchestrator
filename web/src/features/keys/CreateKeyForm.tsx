import type { CreatedApiKey } from "../../api/types";
import { authContent } from "../auth/content";
import { FormError, FormTextField } from "../auth/FormTextField";
import { useValidatedForm, type FormValues } from "../auth/useValidatedForm";
import { compactErrors, keyNameError } from "../auth/validation";

const copy = authContent.keys;

const FIELDS = ["name"] as const;
type CreateKeyField = (typeof FIELDS)[number];

function validate(values: FormValues<CreateKeyField>) {
  return compactErrors({ name: keyNameError(values.name, copy.nameName) });
}

export interface CreateKeyFormProps {
  create(name: string): Promise<CreatedApiKey>;
  onCreated(key: CreatedApiKey): void;
}

export function CreateKeyForm({ create, onCreated }: CreateKeyFormProps) {
  const form = useValidatedForm<CreateKeyField, CreatedApiKey>({
    fields: FIELDS,
    validate,
    submit: (values) => create(values.name.trim()),
    onSuccess: onCreated,
    resetOnSuccess: true,
  });

  return (
    <form className="keys-create" noValidate aria-labelledby="keys-create-heading" onSubmit={(event) => void form.handleSubmit(event)}>
      <h2 id="keys-create-heading" className="keys-section__heading">
        {copy.createHeading}
      </h2>
      <div className="keys-create__row">
        <FormTextField form={form} name="name" idPrefix="key" label={copy.nameLabel} hint={copy.nameHint} autoComplete="off" />
        <button type="submit" className="button button--primary keys-create__submit" disabled={form.submitting}>
          {form.submitting ? copy.creatingLabel : copy.createLabel}
        </button>
      </div>
      <FormError message={form.formError} />
    </form>
  );
}
