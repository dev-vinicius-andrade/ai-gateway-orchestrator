import { useCallback, useRef, useState, type FormEvent } from "react";

import {
  describeSubmitFailure,
  firstInvalid,
  type FieldErrors,
} from "./validation";

export type FormValues<K extends string> = Record<K, string>;

export interface ValidatedFormOptions<K extends string, R> {
  /** Field keys in visual order: the first invalid one gets focus. */
  fields: readonly K[];
  validate(values: FormValues<K>): FieldErrors<K>;
  submit(values: FormValues<K>): Promise<R>;
  onSuccess?(result: R, values: FormValues<K>): void;
  /** Clears every field after a successful submit (e.g. password changes). */
  resetOnSuccess?: boolean;
}

export interface ValidatedForm<K extends string> {
  values: FormValues<K>;
  errors: FieldErrors<K>;
  formError: string | null;
  submitting: boolean;
  setValue(key: K, value: string): void;
  /** Ref callback registering the input so it can take focus when invalid. */
  inputRef(key: K): (element: HTMLInputElement | null) => void;
  handleSubmit(event: FormEvent<HTMLFormElement>): Promise<void>;
}

function emptyValues<K extends string>(fields: readonly K[]): FormValues<K> {
  return Object.fromEntries(fields.map((key) => [key, ""])) as FormValues<K>;
}

/**
 * Controlled text form: client validation first (focus moves to the first
 * invalid field), then the submit; server field errors are mapped back to
 * fields, anything else becomes a form-level error.
 */
export function useValidatedForm<K extends string, R>({
  fields,
  validate,
  submit,
  onSuccess,
  resetOnSuccess = false,
}: ValidatedFormOptions<K, R>): ValidatedForm<K> {
  const [values, setValues] = useState<FormValues<K>>(() => emptyValues(fields));
  const [errors, setErrors] = useState<FieldErrors<K>>({});
  const [formError, setFormError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const inputs = useRef<Partial<Record<K, HTMLInputElement | null>>>({});

  const setValue = useCallback((key: K, value: string) => {
    setValues((current) => ({ ...current, [key]: value }));
    setErrors((current) => ({ ...current, [key]: undefined }));
  }, []);

  const inputRef = useCallback(
    (key: K) => (element: HTMLInputElement | null) => {
      inputs.current[key] = element;
    },
    [],
  );

  function showErrors(next: FieldErrors<K>): boolean {
    setErrors(next);
    const key = firstInvalid(fields, next);
    if (key === undefined) return false;
    inputs.current[key]?.focus();
    return true;
  }

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (submitting) return;
    setFormError(null);
    if (showErrors(validate(values))) return;

    setSubmitting(true);
    try {
      const result = await submit(values);
      if (resetOnSuccess) setValues(emptyValues(fields));
      setSubmitting(false);
      onSuccess?.(result, values);
    } catch (error) {
      const failure = describeSubmitFailure(error, fields);
      setSubmitting(false);
      setFormError(failure.formError);
      showErrors(failure.fieldErrors);
    }
  }

  return { values, errors, formError, submitting, setValue, inputRef, handleSubmit };
}
