import { useState } from "react";
import { useLocation, useNavigate } from "react-router-dom";

import { apiClient, ApiError } from "../api/client";
import { Spinner } from "../components/Spinner";
import { GatewayForm, type GatewayFormPayload } from "../features/gateway-form/GatewayForm";
import { gatewayFormContent as content } from "../features/gateway-form/content";
import type { FetchModelCatalog } from "../features/gateway-form/useModelCatalog";
import type { PreviewModels } from "../features/gateway-form/useModelList";
import { nextDefaultPriority } from "../features/gateway-form/validation";
import { useAsync } from "../hooks/useAsync";

/** Router state the gateway list passes when it already holds the configs. */
export interface GatewayNewPageState {
  nextPriority?: number;
}

/** Module-level so the form's provider-type request runs once per mount. */
const fetchProviderTypes = () => apiClient.fetchProviderTypes();

/** Module-level so the form loads the catalog once per mount. */
const fetchModelCatalog: FetchModelCatalog = (request) => apiClient.fetchModelCatalog(request);

const previewModels: PreviewModels = (providerType, credentials, signal) =>
  apiClient.previewModels(providerType, credentials, undefined, signal);

/**
 * Default priority for the new gateway: from the list page's router state
 * when it already loaded the configs, otherwise from one list fetch. A failed
 * fetch falls back to 1.
 */
function useDefaultPriority(): number | null {
  const location = useLocation();
  const known = (location.state as GatewayNewPageState | null)?.nextPriority;
  const { state } = useAsync(() =>
    known === undefined ? apiClient.listGatewayConfigurations() : Promise.resolve([]),
  );
  if (known !== undefined) return known;
  if (state.status === "ready") return nextDefaultPriority(state.data);
  if (state.status === "error") return 1;
  return null;
}

export function GatewayNewPage() {
  const navigate = useNavigate();
  const defaultPriority = useDefaultPriority();
  const [saving, setSaving] = useState(false);
  const [saveError, setSaveError] = useState<string | undefined>();

  async function handleSubmit(payload: GatewayFormPayload) {
    setSaving(true);
    setSaveError(undefined);
    try {
      if (payload.kind === "create") {
        await apiClient.createGatewayConfiguration(payload.request);
        navigate("/gateways", {
          state: { savedGatewayName: payload.request.name },
        });
        return;
      }
      navigate("/gateways");
    } catch (error) {
      setSaving(false);
      if (error instanceof ApiError) {
        // Rethrow so GatewayForm maps the ProblemDetails errors onto fields.
        throw error;
      }
      // Network failure (fetch TypeError): the form must not fail silently.
      setSaveError(content.networkError);
    }
  }

  if (defaultPriority === null) {
    return (
      <section className="gateway-page" aria-busy="true">
        <h1 className="gateway-page__title">{content.newPageTitle}</h1>
        <Spinner />
      </section>
    );
  }

  return (
    <section className="gateway-page">
      <h1 className="gateway-page__title">{content.newPageTitle}</h1>
      <GatewayForm
        initialPriority={defaultPriority}
        previewModels={previewModels}
        fetchProviderTypes={fetchProviderTypes}
        fetchModelCatalog={fetchModelCatalog}
        onSubmit={handleSubmit}
        onCancel={() => navigate("/gateways")}
        submitting={saving}
        formError={saveError}
      />
    </section>
  );
}
