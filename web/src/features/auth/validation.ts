import { ApiError } from "../../api/client";
import { content } from "../../content";
import { authContent } from "./content";

export type FieldErrors<K extends string> = Partial<Record<K, string>>;

const PASSWORD_MIN = 12;
const PASSWORD_MAX = 256;
const USERNAME_MAX = 64;
const KEY_NAME_MAX = 100;

const copy = authContent.validation;

export function requiredError(value: string, name: string): string | undefined {
  return value.trim() === "" ? copy.required(name) : undefined;
}

export function usernameError(value: string, name: string): string | undefined {
  if (value.trim() === "") return copy.required(name);
  return value.trim().length > USERNAME_MAX ? copy.usernameTooLong : undefined;
}

export function newPasswordError(value: string, name: string): string | undefined {
  if (value === "") return copy.required(name);
  if (value.length < PASSWORD_MIN) return copy.passwordTooShort;
  return value.length > PASSWORD_MAX ? copy.passwordTooLong : undefined;
}

export function confirmPasswordError(password: string, confirm: string, name: string): string | undefined {
  if (confirm === "") return copy.required(name);
  return confirm === password ? undefined : copy.passwordMismatch;
}

export function keyNameError(value: string, name: string): string | undefined {
  if (value.trim() === "") return copy.required(name);
  return value.trim().length > KEY_NAME_MAX ? copy.keyNameTooLong : undefined;
}

/** Drops undefined entries so an empty object means "valid". */
export function compactErrors<K extends string>(errors: Record<K, string | undefined>): FieldErrors<K> {
  const entries = Object.entries(errors).filter(([, message]) => message !== undefined);
  return Object.fromEntries(entries) as FieldErrors<K>;
}

export function firstInvalid<K extends string>(order: readonly K[], errors: FieldErrors<K>): K | undefined {
  return order.find((key) => errors[key] !== undefined);
}

export interface SubmitFailure<K extends string> {
  fieldErrors: FieldErrors<K>;
  formError: string | null;
}

function fieldFor<K extends string>(serverKey: string, fields: readonly K[]): K | undefined {
  const normalized = serverKey.toLowerCase();
  return fields.find((field) => field.toLowerCase() === normalized);
}

/**
 * Validation errors the server keyed by a known field go next to that field;
 * everything else is one form-level message. A failure that never reached
 * the API gets the network message.
 */
export function describeSubmitFailure<K extends string>(error: unknown, fields: readonly K[]): SubmitFailure<K> {
  if (!(error instanceof ApiError)) return { fieldErrors: {}, formError: content.errorNetworkMessage };
  const fieldErrors: FieldErrors<K> = {};
  for (const [serverKey, messages] of Object.entries(error.problem.errors ?? {})) {
    const field = fieldFor(serverKey, fields);
    if (field !== undefined && messages[0] !== undefined) fieldErrors[field] = messages[0];
  }
  const matched = Object.keys(fieldErrors).length > 0;
  return { fieldErrors, formError: matched ? null : error.message };
}
