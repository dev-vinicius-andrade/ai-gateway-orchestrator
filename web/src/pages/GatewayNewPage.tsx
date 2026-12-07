import { useState } from "react";
import { useNavigate } from "react-router-dom";

import { apiClient, ApiError } from "../api/client";
import { GatewayForm, type GatewayFormPayload } from "../features/gateway-form/GatewayForm";
import { gatewayFormContent as content } from "../features/gateway-form/content";

export function GatewayNewPage() {
  const navigate = useNavigate();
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

  return (
    <section className="gateway-page">
      <h1 className="gateway-page__title">{content.newPageTitle}</h1>
      <GatewayForm
        fetchModels={(providerType) => apiClient.listModels(providerType)}
        onSubmit={handleSubmit}
        onCancel={() => navigate("/gateways")}
        submitting={saving}
        formError={saveError}
      />
    </section>
  );
}
