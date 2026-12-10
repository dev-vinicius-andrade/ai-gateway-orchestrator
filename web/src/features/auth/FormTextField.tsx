import { Field } from "../../components/Field";
import type { ValidatedForm } from "./useValidatedForm";

export interface FormTextFieldProps<K extends string> {
  form: ValidatedForm<K>;
  name: K;
  /** Unique id prefix so two forms on one page never share ids. */
  idPrefix: string;
  label: string;
  hint?: string;
  type?: "text" | "password";
  autoComplete: string;
  spellCheck?: boolean;
}

/** One labelled input of a useValidatedForm, with its hint and error wired by Field. */
export function FormTextField<K extends string>({
  form,
  name,
  idPrefix,
  label,
  hint,
  type = "text",
  autoComplete,
  spellCheck = false,
}: FormTextFieldProps<K>) {
  const id = `${idPrefix}-${name}`;
  return (
    <Field label={label} htmlFor={id} hint={hint} error={form.errors[name]}>
      <input
        ref={form.inputRef(name)}
        id={id}
        name={name}
        type={type}
        autoComplete={autoComplete}
        spellCheck={spellCheck}
        autoCapitalize="none"
        value={form.values[name]}
        onChange={(event) => form.setValue(name, event.target.value)}
      />
    </Field>
  );
}

/** Form-level failure (wrong password, network down) shown above the actions. */
export function FormError({ message }: { message: string | null }) {
  if (message === null) return null;
  return (
    <p className="auth-form__error" role="alert">
      {message}
    </p>
  );
}
