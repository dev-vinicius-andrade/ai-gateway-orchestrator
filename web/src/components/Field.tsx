import { cloneElement, isValidElement, type ReactElement, type ReactNode } from "react";

export interface FieldProps {
  label: string;
  htmlFor: string;
  error?: string;
  hint?: string;
  /** Optional control shown at the end of the label row (e.g. a text button). */
  labelAction?: ReactNode;
  children: ReactNode;
}

/** Ids of the hint and error lines, so composite controls can reference them. */
export function fieldHintId(htmlFor: string): string {
  return `${htmlFor}-hint`;
}

export function fieldErrorId(htmlFor: string): string {
  return `${htmlFor}-error`;
}

/** The id that currently describes the control, if any. */
export function fieldDescriptionId(htmlFor: string, error?: string, hint?: string): string | undefined {
  if (error) return fieldErrorId(htmlFor);
  if (hint) return fieldHintId(htmlFor);
  return undefined;
}

interface DescribableProps {
  "aria-invalid"?: unknown;
  "aria-describedby"?: string;
}

/**
 * A native control child (input / select / textarea) gets aria-invalid and
 * aria-describedby wired to the error or hint; explicit props win. Composite
 * children (components) wire themselves with the exported id helpers.
 */
function describeControl(children: ReactNode, describedBy: string | undefined, invalid: boolean): ReactNode {
  if (!isValidElement<DescribableProps>(children) || typeof children.type !== "string") return children;
  const element = children as ReactElement<DescribableProps>;
  return cloneElement(element, {
    "aria-invalid": element.props["aria-invalid"] ?? (invalid || undefined),
    "aria-describedby": element.props["aria-describedby"] ?? describedBy,
  });
}

export function Field({ label, htmlFor, error, hint, labelAction, children }: FieldProps) {
  const describedBy = fieldDescriptionId(htmlFor, error, hint);
  const labelElement = (
    <label className="field__label" htmlFor={htmlFor}>
      {label}
    </label>
  );
  return (
    <div className="field">
      {labelAction ? (
        <div className="field__label-row">
          {labelElement}
          {labelAction}
        </div>
      ) : (
        labelElement
      )}
      {describeControl(children, describedBy, Boolean(error))}
      {hint && !error ? (
        <p className="field__hint" id={fieldHintId(htmlFor)}>
          {hint}
        </p>
      ) : null}
      {error ? (
        <p className="field__error" id={fieldErrorId(htmlFor)} role="alert">
          {error}
        </p>
      ) : null}
    </div>
  );
}
