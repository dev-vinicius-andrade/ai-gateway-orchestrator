import { useCallback, useState, type FormEvent } from "react";

import { ApiError } from "../../api/client";
import type { CreateGatewayConfigurationRequest, EffortLevel, GatewayConfiguration, ModelInfo, ProblemDetails, ProviderType, UpdateGatewayConfigurationRequest } from "../../api/types";
import { CredentialsEditor } from "../../components/CredentialsEditor";
import { Field } from "../../components/Field";
import { ModelSelector } from "../../components/ModelSelector";
import { Toggle } from "../../components/Toggle";
import { useGatewayForm } from "../../hooks/useGatewayForm";
import { useModelInfos } from "../../hooks/useModelInfos";
import { gatewayFormContent as content } from "./content";
import { EFFORT_LEVELS, PROVIDER_TYPES, credentialRowsError, valuesFromConfig, type GatewayFormErrors } from "./validation";
import "./GatewayForm.css";

export type GatewayFormPayload =
  | { kind: "create"; request: CreateGatewayConfigurationRequest }
  | { kind: "update"; request: UpdateGatewayConfigurationRequest };

export interface GatewayFormProps {
  /** Present in edit mode; absent for create. providerType renders read-only. */
  config?: GatewayConfiguration;
  fetchModels(providerType: ProviderType): Promise<ModelInfo[]>;
  onSubmit(payload: GatewayFormPayload): Promise<void>;
  onCancel(): void;
  submitting?: boolean;
  /** Form-level error shown above the fields (highest precedence). */
  formError?: string;
}

function serverFieldError(problem: ProblemDetails | undefined, field: string): string | undefined {
  const errors = problem?.errors;
  if (!errors) return undefined;
  const exact = errors[field]?.[0];
  if (exact) return exact;
  // ASP.NET MVC uses C# property names ("Priority"); match case-insensitively.
  const lower = field.toLowerCase();
  const key = Object.keys(errors).find((candidate) => candidate.toLowerCase() === lower);
  return key === undefined ? undefined : errors[key]?.[0];
}

function problemMessage(problem: ProblemDetails, fallback: string): string {
  return problem.detail ?? problem.title ?? fallback;
}

export function GatewayForm({ config, fetchModels, onSubmit, onCancel, submitting, formError }: GatewayFormProps) {
  const form = useGatewayForm(config ? valuesFromConfig(config) : undefined);
  // GatewayForm owns the fetch; ModelSelector renders from the shared list.
  const { models, loading: modelsLoading } = useModelInfos(form.values.providerType, fetchModels);
  const [problem, setProblem] = useState<ProblemDetails>({});
  const [actionError, setActionError] = useState<string | undefined>();
  const [incompleteCredentialRows, setIncompleteCredentialRows] = useState(0);
  const [duplicateCredentialKeys, setDuplicateCredentialKeys] = useState(0);
  const credentialsError = credentialRowsError({
    incomplete: incompleteCredentialRows,
    duplicateKeys: duplicateCredentialKeys,
  });

  const supportsUltra = models.some(
    (model) => model.id === form.values.modelId && model.supportsUltraMode,
  );
  // With a non-empty model list the selected model gates the toggle;
  // manual entry (no list) leaves it free.
  const ultraEnabled = models.length === 0 || supportsUltra;

  const handleIncompleteCountChange = useCallback((count: number) => {
    setIncompleteCredentialRows(count);
  }, []);
  const handleDuplicateCountChange = useCallback((count: number) => {
    setDuplicateCredentialKeys(count);
  }, []);

  function fieldError(field: keyof GatewayFormErrors): string | undefined {
    return form.errors[field] ?? serverFieldError(problem, field);
  }

  async function handleSubmit(event: FormEvent) {
    event.preventDefault();
    setProblem({});
    setActionError(undefined);
    const errors = form.validate();
    if (Object.keys(errors).length > 0) return;
    // An incomplete or duplicate-key credential row blocks submit: the payload
    // must never silently omit or overwrite a credential replacement.
    if (credentialsError !== undefined) return;
    try {
      await onSubmit(
        config
          ? { kind: "update", request: form.updateRequest(config) }
          : { kind: "create", request: form.createRequest() },
      );
    } catch (error) {
      if (error instanceof ApiError) {
        setProblem(error.problem);
        setActionError(problemMessage(error.problem, error.message));
      } else {
        throw error;
      }
    }
  }

  const providerField = config ? (
    <Field label={content.providerTypeLabel} htmlFor="providerType" hint={content.providerTypeLockedHint}>
      <select id="providerType" value={config.providerType} disabled>
        <option value={config.providerType}>{config.providerType}</option>
      </select>
    </Field>
  ) : (
    <Field label={content.providerTypeLabel} htmlFor="providerType" error={fieldError("providerType")}>
      <select
        id="providerType"
        value={form.values.providerType}
        onChange={(event) => form.setField("providerType", event.target.value as ProviderType)}
      >
        {PROVIDER_TYPES.map((type) => (
          <option key={type} value={type}>
            {type}
          </option>
        ))}
      </select>
    </Field>
  );

  // Manual model entry shows when the provider offers no list to pick from.
  const manualModelEntry = !modelsLoading && models.length === 0;

  return (
    <form className="gateway-form" onSubmit={handleSubmit} noValidate>
      {formError ?? actionError ?? problem.detail ? (
        <p className="gateway-form__form-error" role="alert">
          {formError ?? actionError ?? problem.detail}
        </p>
      ) : null}

      <Field label={content.nameLabel} htmlFor="name" error={fieldError("name")}>
        <input
          id="name"
          type="text"
          value={form.values.name}
          placeholder={content.namePlaceholder}
          onChange={(event) => form.setField("name", event.target.value)}
        />
      </Field>

      {providerField}

      <Field label={content.priorityLabel} htmlFor="priority" hint={content.priorityHint} error={fieldError("priority")}>
        <input
          id="priority"
          type="number"
          inputMode="numeric"
          min={1}
          step={1}
          value={form.values.priority}
          onChange={(event) => form.setField("priority", event.target.value)}
        />
      </Field>

      <Field
        label={content.modelLabel}
        htmlFor="model"
        hint={manualModelEntry ? content.modelManualHint : undefined}
        error={fieldError("modelId")}
      >
        <ModelSelector
          id="model"
          providerType={form.values.providerType}
          value={form.values.modelId}
          models={models}
          loading={modelsLoading}
          onChange={(value) => form.setField("modelId", value)}
        />
      </Field>

      <Field label={content.effortLabel} htmlFor="effortLevel" error={fieldError("effortLevel")}>
        <select
          id="effortLevel"
          value={form.values.effortLevel}
          onChange={(event) => form.setField("effortLevel", event.target.value as EffortLevel)}
        >
          {EFFORT_LEVELS.map((level) => (
            <option key={level} value={level}>
              {level}
            </option>
          ))}
        </select>
      </Field>

      <div className="gateway-form__toggle">
        <Toggle
          checked={form.values.ultraMode}
          onChange={(checked) => form.setField("ultraMode", checked)}
          label={content.ultraModeLabel}
          disabled={!ultraEnabled}
        />
        {models.length > 0 && !supportsUltra ? (
          <p className="field__hint">{content.ultraModeDisabledHint}</p>
        ) : null}
      </div>

      <Field
        label={content.credentialsLabel}
        htmlFor="credentials-add-button"
        hint={config ? content.credentialsEmptyNote : undefined}
        error={credentialsError}
      >
        <CredentialsEditor
          value={form.values.credentials}
          onChange={(value) => form.setField("credentials", value)}
          onIncompleteCountChange={handleIncompleteCountChange}
          onDuplicateCountChange={handleDuplicateCountChange}
        />
      </Field>

      <div className="gateway-form__actions">
        <button
          type="submit"
          className="button button--primary"
          disabled={submitting || credentialsError !== undefined}
        >
          {submitting ? content.savingLabel : config ? content.saveLabel : content.createLabel}
        </button>
        <button type="button" className="button button--secondary" onClick={onCancel}>
          {content.cancelLabel}
        </button>
      </div>
    </form>
  );
}
