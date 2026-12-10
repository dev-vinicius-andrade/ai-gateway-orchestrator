import { useState } from "react";
import { useNavigate, useParams } from "react-router-dom";

import { apiClient, ApiError } from "../api/client";
import type { ModelInfo } from "../api/types";
import { ErrorState } from "../components/ErrorState";
import { Spinner } from "../components/Spinner";
import { GatewayForm, type GatewayFormPayload } from "../features/gateway-form/GatewayForm";
import { gatewayFormContent as content } from "../features/gateway-form/content";
import type { FetchModelCatalog } from "../features/gateway-form/useModelCatalog";
import { useAsync } from "../hooks/useAsync";

/**
 * Models listed with this gateway's own stored credentials; on any failure
 * (404, 502, network) falls back to the provider-type list. If that fails
 * too, the gateway list's error is reported and the form offers manual entry.
 */
function fetchGatewayModels(id: string, providerType: string): Promise<ModelInfo[]> {
  return apiClient.listGatewayModels(id).catch((gatewayError: unknown) =>
    apiClient.listModels(providerType).catch(() => {
      throw gatewayError;
    }),
  );
}

/** Module-level so the form's provider-type request runs once per mount. */
const fetchProviderTypes = () => apiClient.fetchProviderTypes();

/** Module-level so the form loads the catalog once per mount. */
const fetchModelCatalog: FetchModelCatalog = (request) => apiClient.fetchModelCatalog(request);

export function GatewayEditPage() {
  const navigate = useNavigate();
  const { id } = useParams<{ id: string }>();
  const [saving, setSaving] = useState(false);
  const [saveError, setSaveError] = useState<string | undefined>();

  const { state, reload } = useAsync(
    () => apiClient.getGatewayConfiguration(id ?? ""),
    id,
  );

  if (id === undefined || state.status === "error") {
    return (
      <section className="gateway-page">
        <h1 className="gateway-page__title">{content.editPageTitle}</h1>
        <ErrorState
          error={state.status === "error" ? state.error : new Error("Missing gateway id")}
          onRetry={reload}
        />
      </section>
    );
  }

  if (state.status === "loading") {
    return (
      <section className="gateway-page" aria-busy="true">
        <h1 className="gateway-page__title">{content.editPageTitle}</h1>
        <Spinner label={content.loadingConfig} />
      </section>
    );
  }

  const config = state.data;

  async function handleSave(payload: GatewayFormPayload) {
    setSaving(true);
    setSaveError(undefined);
    try {
      if (payload.kind === "update") {
        await apiClient.updateGatewayConfiguration(config.id, payload.request);
      }
      navigate("/gateways", {
        state: {
          savedGatewayName:
            payload.kind === "update"
              ? (payload.request.name ?? config.name)
              : config.name,
        },
      });
    } catch (error) {
      setSaving(false);
      if (error instanceof ApiError) {
        // Rethrow so GatewayForm maps the ProblemDetails errors onto fields.
        throw error;
      }
      setSaveError(content.networkError);
    }
  }

  return (
    <section className="gateway-page">
      <h1 className="gateway-page__title">{content.editPageTitle}</h1>
      <p className="gateway-page__context">
        {content.editPriorityContext(config.name, config.priority)}
      </p>
      <GatewayForm
        config={state.data}
        fetchModels={(providerType) => fetchGatewayModels(config.id, providerType)}
        previewModels={(providerType, credentials, signal) =>
          apiClient.previewModels(providerType, credentials, config.id, signal)
        }
        fetchProviderTypes={fetchProviderTypes}
        fetchModelCatalog={fetchModelCatalog}
        onSubmit={handleSave}
        onCancel={() => navigate("/gateways")}
        submitting={saving}
        formError={saveError}
      />
    </section>
  );
}
