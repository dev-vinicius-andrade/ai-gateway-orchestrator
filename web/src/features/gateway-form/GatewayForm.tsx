import { useCallback, useEffect, useRef, useState, type FormEvent } from "react";

import { ApiError } from "../../api/client";
import type { CreateGatewayConfigurationRequest, EffortLevel, GatewayConfiguration, ModelInfo, ProblemDetails, ProviderType, ProviderTypeInfo, UpdateGatewayConfigurationRequest } from "../../api/types";
import { ConfirmDialog } from "../../components/ConfirmDialog";
import { CredentialsEditor } from "../../components/CredentialsEditor";
import { Field, fieldDescriptionId } from "../../components/Field";
import { ModelSelector } from "../../components/ModelSelector";
import { Toggle } from "../../components/Toggle";
import { useGatewayForm } from "../../hooks/useGatewayForm";
import { useUnsavedChangesWarning } from "../../hooks/useUnsavedChangesWarning";
import { CredentialFields } from "./CredentialFields";
import { missingRequiredKeys, typedSchemaCredentials } from "./credentialSchema";
import { gatewayFormContent as content } from "./content";
import { useModelList, type ModelListState, type PreviewModels } from "./useModelList";
import { useProviderTypes } from "./useProviderTypes";
import { EFFORT_LEVELS, PROVIDER_TYPES, credentialRowsError, makeInitialValues, prefilledCredentials, valuesFromConfig, type GatewayFormErrors } from "./validation";
import "./GatewayForm.css";

export type GatewayFormPayload =
  | { kind: "create"; request: CreateGatewayConfigurationRequest }
  | { kind: "update"; request: UpdateGatewayConfigurationRequest };

export interface GatewayFormProps {
  /** Present in edit mode; absent for create. providerType renders read-only. */
  config?: GatewayConfiguration;
  /**
   * Edit mode: the model list from the gateway's stored credentials, used
   * while no new credential is typed. Unused on create.
   */
  fetchModels?(providerType: string): Promise<ModelInfo[]>;
  /**
   * Lists models with the credentials typed in the form (nothing is saved).
   * The edit page binds its gateway id so stored credentials fill the gaps.
   */
  previewModels: PreviewModels;
  onSubmit(payload: GatewayFormPayload): Promise<void>;
  onCancel(): void;
  submitting?: boolean;
  /** Form-level error shown above the fields (highest precedence). */
  formError?: string;
  /** Create mode: the priority the form starts with (defaults to 1). */
  initialPriority?: number;
  /**
   * Loads the provider types: the server flags (create mode labels types
   * turned off) and each type's credential schema. Absent or failing: plain
   * type names and the built-in schema. Keep it stable.
   */
  fetchProviderTypes?: () => Promise<ProviderTypeInfo[]>;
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

function providerOptionLabel(type: string, disabledOnServer: boolean): string {
  return disabledOnServer ? content.providerTypeDisabledOnServer(type) : type;
}

function hasServerFieldErrors(problem: ProblemDetails): boolean {
  return Object.keys(problem.errors ?? {}).length > 0;
}

const NO_KEYS: readonly string[] = [];

function requiredCredentialErrors(missing: readonly string[]): Record<string, string> {
  return Object.fromEntries(missing.map((key) => [key, content.validation.credentialRequired(key)]));
}

/** Hint under the model control, or undefined when a list is shown. */
function modelHintFor(state: ModelListState, manualEntry: boolean, example: string | undefined): string | undefined {
  if (state.status === "needs-credentials") return content.modelNeedsCredentialsHint(state.missing);
  if (state.status === "failed") return content.modelLoadFailedHint(state.detail);
  return manualEntry ? content.modelManualHint(example) : undefined;
}

export function GatewayForm({ config, fetchModels, previewModels, onSubmit, onCancel, submitting, formError, initialPriority, fetchProviderTypes }: GatewayFormProps) {
  const [initialValues] = useState(() => (config ? valuesFromConfig(config) : makeInitialValues(initialPriority)));
  const form = useGatewayForm(initialValues, { providerLocked: config !== undefined });
  const providerTypes = useProviderTypes(fetchProviderTypes);
  const credentialFields = providerTypes.credentialFields(form.values.providerType);
  const schemaKeys = credentialFields.map((field) => field.key);
  const storedKeys = config?.credentialKeys ?? NO_KEYS;
  const typedCredentials = typedSchemaCredentials(
    schemaKeys,
    form.values.schemaCredentials,
    config ? prefilledCredentials(config) : undefined,
    form.values.removeCredentialKeys,
  );
  // GatewayForm owns the fetch; ModelSelector renders from the shared list.
  const modelList = useModelList({
    providerType: form.values.providerType,
    fields: credentialFields,
    typed: typedCredentials,
    storedKeys,
    loadStored: config && fetchModels ? () => fetchModels(config.providerType) : undefined,
    preview: previewModels,
  });
  const models = modelList.status === "ready" ? modelList.models : [];
  const modelsLoading = modelList.status === "loading";
  const [credentialErrors, setCredentialErrors] = useState<Record<string, string>>({});
  const [problem, setProblem] = useState<ProblemDetails>({});
  const [actionError, setActionError] = useState<string | undefined>();
  const [incompleteCredentialRows, setIncompleteCredentialRows] = useState(0);
  const [duplicateCredentialKeys, setDuplicateCredentialKeys] = useState(0);
  const [typedCredentialKeys, setTypedCredentialKeys] = useState<string[]>([]);
  // Set synchronously so two submits in the same tick send one request.
  const submitInFlight = useRef(false);
  const formRef = useRef<HTMLFormElement>(null);
  const [focusRequest, setFocusRequest] = useState(0);

  useEffect(() => {
    if (focusRequest === 0) return;
    formRef.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus();
  }, [focusRequest]);

  const dirty =
    typedCredentialKeys.length > 0 || JSON.stringify(form.values) !== JSON.stringify(initialValues);
  // A save in flight suspends the guard so its success redirect is not held.
  const unsavedChanges = useUnsavedChangesWarning(dirty, { suspendedRef: submitInFlight });
  const discardSubject = form.values.name.trim() || config?.name;

  const unexpectedCredentialKeys =
    credentialFields.length === 0 ? [] : typedCredentialKeys.filter((key) => !schemaKeys.includes(key));
  const credentialsHint = config ? content.credentialsEditNote : undefined;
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
  const handleKeysChange = useCallback((keys: string[]) => {
    setTypedCredentialKeys(keys);
  }, []);

  function fieldError(field: keyof GatewayFormErrors): string | undefined {
    return form.errors[field] ?? serverFieldError(problem, field);
  }

  function setSchemaCredential(key: string, value: string) {
    form.setField("schemaCredentials", { ...form.values.schemaCredentials, [key]: value });
    setCredentialErrors((current) => {
      if (!(key in current)) return current;
      const next = { ...current };
      delete next[key];
      return next;
    });
  }

  function toggleCredentialRemoval(key: string) {
    const removed = form.values.removeCredentialKeys;
    form.setField(
      "removeCredentialKeys",
      removed.includes(key) ? removed.filter((candidate) => candidate !== key) : [...removed, key],
    );
  }

  function validateCredentials(): Record<string, string> {
    const typed = typedSchemaCredentials(schemaKeys, form.values.schemaCredentials);
    const errors = requiredCredentialErrors(missingRequiredKeys(credentialFields, typed, storedKeys));
    setCredentialErrors(errors);
    return errors;
  }

  async function handleSubmit(event: FormEvent) {
    event.preventDefault();
    if (submitInFlight.current) return;
    setProblem({});
    setActionError(undefined);
    const errors = form.validate();
    const missingCredentials = validateCredentials();
    if (Object.keys(errors).length > 0 || Object.keys(missingCredentials).length > 0) {
      setFocusRequest((request) => request + 1);
      return;
    }
    // An incomplete or duplicate-key credential row blocks submit: the payload
    // must never silently omit or overwrite a credential replacement.
    if (credentialsError !== undefined) return;
    submitInFlight.current = true;
    try {
      await onSubmit(
        config
          ? { kind: "update", request: form.updateRequest(config, schemaKeys) }
          : { kind: "create", request: form.createRequest(schemaKeys) },
      );
    } catch (error) {
      if (!(error instanceof ApiError)) throw error;
      setProblem(error.problem);
      setActionError(problemMessage(error.problem, error.message));
      if (hasServerFieldErrors(error.problem)) setFocusRequest((request) => request + 1);
    } finally {
      submitInFlight.current = false;
    }
  }

  const providerField = config ? (
    <Field label={content.providerTypeLabel} htmlFor="providerType" hint={content.providerTypeLockedHint}>
      <select id="providerType" value={config.providerType} disabled>
        <option value={config.providerType}>
          {providerOptionLabel(config.providerType, !config.providerTypeEnabled)}
        </option>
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
            {providerOptionLabel(type, providerTypes.disabled.has(type))}
          </option>
        ))}
      </select>
    </Field>
  );

  // Manual model entry shows when the provider offers no list to pick from.
  const manualModelEntry = !modelsLoading && models.length === 0;
  const modelExample = content.modelExamples[form.values.providerType];
  const modelHint = modelHintFor(modelList, manualModelEntry, modelExample);
  const modelError = fieldError("modelId");

  return (
    <form ref={formRef} className="gateway-form" onSubmit={handleSubmit} noValidate>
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
        hint={modelHint}
        error={modelError}
      >
        <ModelSelector
          id="model"
          providerType={form.values.providerType}
          value={form.values.modelId}
          models={models}
          loading={modelsLoading}
          manualPlaceholder={modelExample ? content.example(modelExample) : ""}
          invalid={modelError !== undefined}
          describedBy={fieldDescriptionId("model", modelError, modelHint)}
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

      <div className="gateway-form__toggle">
        <Toggle
          checked={form.values.enabled}
          onChange={(checked) => form.setField("enabled", checked)}
          label={content.enabledLabel}
        />
      </div>

      <Field
        label={content.credentialsLabel}
        htmlFor="credentials-add-button"
        hint={credentialsHint}
        error={credentialsError}
      >
        <CredentialFields
          fields={credentialFields}
          values={form.values.schemaCredentials}
          errors={credentialErrors}
          onChange={setSchemaCredential}
          storedKeys={config ? storedKeys : undefined}
          removedKeys={form.values.removeCredentialKeys}
          onToggleRemove={config ? toggleCredentialRemoval : undefined}
        />
        <CredentialsEditor
          value={form.values.credentials}
          onChange={(value) => form.setField("credentials", value)}
          onIncompleteCountChange={handleIncompleteCountChange}
          onDuplicateCountChange={handleDuplicateCountChange}
          onKeysChange={handleKeysChange}
          startEmpty
          reservedKeys={schemaKeys}
        />
        {unexpectedCredentialKeys.length > 0 ? (
          <p className="field__warning" role="status">
            {content.credentialsUnexpectedKeysWarning(unexpectedCredentialKeys, form.values.providerType)}
          </p>
        ) : null}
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

      {unsavedChanges.blocked ? (
        <ConfirmDialog
          title={content.discardTitle}
          description={content.discardDescription(discardSubject)}
          cancelLabel={content.discardKeepEditingLabel}
          confirmLabel={content.discardConfirmLabel}
          onConfirm={unsavedChanges.discard}
          onCancel={unsavedChanges.keepEditing}
        />
      ) : null}
    </form>
  );
}
