import { afterEach, describe, expect, it, vi } from "vitest";

import { ApiError, HttpApiClient } from "./client";
import type {
  CreateGatewayConfigurationRequest,
  GatewayConfiguration,
  GatewayRoutingStatus,
  ModelInfo,
  PromptRequest,
} from "./types";

const gateway: GatewayConfiguration = {
  id: "gw-1",
  name: "Primary",
  providerType: "anthropic-subscription",
  priority: 1,
  modelId: "claude-fable-5-2",
  fallbackModelIds: [],
  modelMappings: [],
  effortLevel: "high",
  ultraMode: false,
  enabled: true,
  providerTypeEnabled: true,
  credentialKeys: [],
  baseUrl: null,
  createdAt: "2026-01-01T00:00:00Z",
  updatedAt: "2026-01-02T00:00:00Z",
};

function jsonResponse(body: unknown, status = 200, contentType = "application/json") {
  return new Response(JSON.stringify(body), {
    status,
    headers: { "Content-Type": contentType },
  });
}

function problemResponse(problem: Record<string, unknown>, status = 400) {
  return jsonResponse(problem, status, "application/problem+json");
}

const client = new HttpApiClient();

afterEach(() => {
  vi.unstubAllGlobals();
});

describe("HttpApiClient", () => {
  it("lists gateway configurations", async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse([gateway]));
    vi.stubGlobal("fetch", fetchMock);

    await expect(client.listGatewayConfigurations()).resolves.toEqual([gateway]);
    expect(fetchMock).toHaveBeenCalledWith("/api/gateway-configurations", expect.anything());
  });

  it("gets a gateway configuration by id with encoding", async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(gateway));
    vi.stubGlobal("fetch", fetchMock);

    await expect(client.getGatewayConfiguration("gw 1")).resolves.toEqual(gateway);
    expect(fetchMock).toHaveBeenCalledWith("/api/gateway-configurations/gw%201", expect.anything());
  });

  it("posts to create and parses the 201 body", async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(gateway, 201));
    vi.stubGlobal("fetch", fetchMock);

    const req: CreateGatewayConfigurationRequest = {
      name: "Primary",
      providerType: "anthropic-subscription",
      priority: 1,
      modelId: "claude-fable-5-2",
      effortLevel: "high",
      ultraMode: false,
      credentials: { sessionKey: "abc" },
    };

    await expect(client.createGatewayConfiguration(req)).resolves.toEqual(gateway);
    const [url, init] = fetchMock.mock.calls[0];
    expect(url).toBe("/api/gateway-configurations");
    expect(init.method).toBe("POST");
    expect(JSON.parse(init.body)).toEqual(req);
  });

  it("puts to update and parses the body", async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(gateway));
    vi.stubGlobal("fetch", fetchMock);

    await expect(client.updateGatewayConfiguration("gw-1", { priority: 2 })).resolves.toEqual(gateway);
    const [url, init] = fetchMock.mock.calls[0];
    expect(url).toBe("/api/gateway-configurations/gw-1");
    expect(init.method).toBe("PUT");
    expect(JSON.parse(init.body)).toEqual({ priority: 2 });
  });

  it("resolves undefined on 204 delete", async () => {
    const fetchMock = vi.fn().mockResolvedValue(new Response(null, { status: 204 }));
    vi.stubGlobal("fetch", fetchMock);

    await expect(client.deleteGatewayConfiguration("gw-1")).resolves.toBeUndefined();
    expect(fetchMock.mock.calls[0][1].method).toBe("DELETE");
  });

  it("lists models for a provider type", async () => {
    const models = [{ id: "m-1", name: "Model 1", supportsUltraMode: false }];
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(models));
    vi.stubGlobal("fetch", fetchMock);

    await expect(client.listModels("api-key")).resolves.toEqual(models);
    expect(fetchMock).toHaveBeenCalledWith("/api/models/api-key", expect.anything());
  });

  it("gets the routing status for a gateway", async () => {
    const status: GatewayRoutingStatus = {
      gatewayId: "gw 1",
      providerType: "anthropic-subscription",
      status: "unreachable",
      checkedAt: "2026-06-01T12:00:00Z",
      detail: "HTTP 401: credentials rejected",
    };
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(status));
    vi.stubGlobal("fetch", fetchMock);

    await expect(client.getGatewayRoutingStatus("gw 1")).resolves.toEqual(status);
    expect(fetchMock).toHaveBeenCalledWith(
      "/api/gateway-configurations/gw%201/status",
      expect.anything(),
    );
  });

  it("treats a routing status without a detail field (older backend) as detail null", async () => {
    const legacy = {
      gatewayId: "gw-1",
      providerType: "anthropic-subscription",
      status: "reachable",
      checkedAt: "2026-06-01T12:00:00Z",
    };
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(jsonResponse(legacy)));

    await expect(client.getGatewayRoutingStatus("gw-1")).resolves.toEqual({
      ...legacy,
      detail: null,
    });
  });

  it.each([
    ["an unknown status value", { status: "sleeping", detail: null }],
    ["a non-string detail", { status: "unreachable", detail: 401 }],
    ["a non-object body", "reachable"],
  ])("rejects a routing status payload with %s as a malformed response", async (_, body) => {
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(jsonResponse(body)));

    const error = await client.getGatewayRoutingStatus("gw-1").catch((e: unknown) => e);
    expect(error).toBeInstanceOf(ApiError);
    expect((error as ApiError).problem.title).toBe("Malformed response");
  });

  it("previews models with typed credentials and no gateway id", async () => {
    const models: ModelInfo[] = [{ id: "m1", name: "Model 1", supportsUltraMode: true }];
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(models));
    vi.stubGlobal("fetch", fetchMock);
    const controller = new AbortController();

    await expect(
      client.previewModels("api-key", { baseUrl: "https://x.test", apiKey: "k" }, undefined, controller.signal),
    ).resolves.toEqual(models);
    const [url, init] = fetchMock.mock.calls[0];
    expect(url).toBe("/api/models/api-key/preview");
    expect(init.method).toBe("POST");
    expect(init.signal).toBe(controller.signal);
    expect(JSON.parse(init.body)).toEqual({
      credentials: { baseUrl: "https://x.test", apiKey: "k" },
      gatewayId: null,
    });
  });

  it("previews models on top of a gateway's stored credentials", async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse([]));
    vi.stubGlobal("fetch", fetchMock);

    await client.previewModels("anthropic api", { apiKey: "new" }, "gw 1");
    expect(fetchMock.mock.calls[0][0]).toBe("/api/models/anthropic%20api/preview");
    expect(JSON.parse(fetchMock.mock.calls[0][1].body)).toEqual({ credentials: { apiKey: "new" }, gatewayId: "gw 1" });
  });

  it("surfaces a 502 preview failure as ApiError with the ProblemDetails detail", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn().mockResolvedValue(
        problemResponse({ status: 502, title: "Bad Gateway", detail: "HTTP 401: credentials rejected" }, 502),
      ),
    );

    const error = await client.previewModels("api-key", {}).catch((e: unknown) => e);
    expect(error).toBeInstanceOf(ApiError);
    expect((error as ApiError).problem.detail).toBe("HTTP 401: credentials rejected");
  });

  it("rejects a malformed preview payload", async () => {
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(jsonResponse([{ id: "m1" }])));

    await expect(client.previewModels("api-key", {})).rejects.toThrow(/unexpected payload/);
  });

  it("normalizes a gateway without the credential summary (older backend)", async () => {
    const { credentialKeys: _keys, baseUrl: _baseUrl, ...legacy } = gateway;
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(jsonResponse(legacy)));

    await expect(client.getGatewayConfiguration("gw-1")).resolves.toEqual({
      ...gateway,
      credentialKeys: [],
      baseUrl: null,
    });
  });

  it("keeps the stored credential keys and baseUrl of a gateway", async () => {
    const stored = { ...gateway, credentialKeys: ["apiKey", "baseUrl"], baseUrl: "https://x.test" };
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(jsonResponse(stored)));

    await expect(client.getGatewayConfiguration("gw-1")).resolves.toEqual(stored);
  });

  it("normalizes a gateway without fallback models to an empty list (older backend)", async () => {
    const { fallbackModelIds: _fallbacks, ...legacy } = gateway;
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(jsonResponse(legacy)));

    await expect(client.getGatewayConfiguration("gw-1")).resolves.toEqual({ ...gateway, fallbackModelIds: [] });
  });

  it("keeps the stored fallback models in order", async () => {
    const stored = { ...gateway, fallbackModelIds: ["model-b", "model-a"] };
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(jsonResponse(stored)));

    await expect(client.getGatewayConfiguration("gw-1")).resolves.toEqual(stored);
  });

  it("rejects a gateway whose fallbackModelIds is not a list of strings", async () => {
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(jsonResponse({ ...gateway, fallbackModelIds: "model-b" })));

    await expect(client.getGatewayConfiguration("gw-1")).rejects.toThrow(/unexpected payload/);
  });

  it.each([undefined, null])("normalizes missing model mappings (%s) to an empty list (older backend)", async (missing) => {
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(jsonResponse({ ...gateway, modelMappings: missing })));

    await expect(client.getGatewayConfiguration("gw-1")).resolves.toEqual({ ...gateway, modelMappings: [] });
  });

  it("keeps the stored model mappings in order", async () => {
    const stored = {
      ...gateway,
      modelMappings: [
        { match: "haiku", modelId: "model-b" },
        { match: "opus", modelId: "model-a" },
      ],
    };
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(jsonResponse(stored)));

    await expect(client.getGatewayConfiguration("gw-1")).resolves.toEqual(stored);
  });

  it.each(["haiku", [{ match: "haiku" }], [null]])("rejects malformed model mappings %j", async (modelMappings) => {
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(jsonResponse({ ...gateway, modelMappings })));

    await expect(client.getGatewayConfiguration("gw-1")).rejects.toThrow(/unexpected payload/);
  });

  it("rejects a gateway whose credentialKeys is not a list of strings", async () => {
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(jsonResponse({ ...gateway, credentialKeys: "apiKey" })));

    await expect(client.getGatewayConfiguration("gw-1")).rejects.toThrow(/unexpected payload/);
  });

  it("sends removeCredentialKeys in the update body", async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(gateway));
    vi.stubGlobal("fetch", fetchMock);

    await client.updateGatewayConfiguration("gw-1", { credentials: { apiKey: "k" }, removeCredentialKeys: ["baseUrl"] });
    expect(JSON.parse(fetchMock.mock.calls[0][1].body)).toEqual({
      credentials: { apiKey: "k" },
      removeCredentialKeys: ["baseUrl"],
    });
  });

  it("lists models with a gateway's own credentials", async () => {
    const models: ModelInfo[] = [{ id: "m1", name: "Model 1", supportsUltraMode: true }];
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(models));
    vi.stubGlobal("fetch", fetchMock);

    await expect(client.listGatewayModels("gw 1")).resolves.toEqual(models);
    expect(fetchMock).toHaveBeenCalledWith(
      "/api/gateway-configurations/gw%201/models",
      expect.anything(),
    );
  });

  it("surfaces a 502 from the gateway models endpoint as ApiError", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn().mockResolvedValue(
        problemResponse({ status: 502, title: "Bad Gateway", detail: "Provider rejected credentials" }, 502),
      ),
    );

    const error = await client.listGatewayModels("gw-1").catch((e: unknown) => e);
    expect(error).toBeInstanceOf(ApiError);
    expect((error as ApiError).status).toBe(502);
    expect((error as ApiError).message).toBe("Provider rejected credentials");
  });

  it("throws ApiError when the routing status endpoint reports a problem", async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      problemResponse({ status: 404, title: "Not Found", detail: "No such gateway" }, 404),
    );
    vi.stubGlobal("fetch", fetchMock);

    const error = await client.getGatewayRoutingStatus("nope").catch((e: unknown) => e);
    expect(error).toBeInstanceOf(ApiError);
    expect((error as ApiError).status).toBe(404);
    expect((error as ApiError).message).toBe("No such gateway");
  });

  it("throws ApiError with ProblemDetails detail on plain problem response", async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      problemResponse({ status: 404, title: "Not Found", detail: "No such gateway" }, 404),
    );
    vi.stubGlobal("fetch", fetchMock);

    const error = await client.getGatewayConfiguration("nope").catch((e: unknown) => e);
    expect(error).toBeInstanceOf(ApiError);
    const apiError = error as ApiError;
    expect(apiError.status).toBe(404);
    expect(apiError.problem.detail).toBe("No such gateway");
    expect(apiError.message).toBe("No such gateway");
  });

  it("maps MVC validation errors shape into the problem", async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      problemResponse(
        {
          status: 400,
          title: "One or more validation errors occurred.",
          errors: { Name: ["Name is required"], Priority: ["Must be >= 1", "Must be <= 100"] },
        },
        400,
      ),
    );
    vi.stubGlobal("fetch", fetchMock);

    const error = await client
      .createGatewayConfiguration({
        name: "",
        providerType: "api-key",
        priority: 0,
        modelId: "m",
        effortLevel: "low",
        ultraMode: false,
        credentials: {},
      })
      .catch((e: unknown) => e);
    const apiError = error as ApiError;
    expect(apiError.status).toBe(400);
    expect(apiError.problem.errors?.Name).toEqual(["Name is required"]);
    expect(apiError.message).toBe("Name is required");
  });

  it("falls back to a status message when the error body is not JSON", async () => {
    const fetchMock = vi.fn().mockResolvedValue(new Response("oops", { status: 500 }));
    vi.stubGlobal("fetch", fetchMock);

    const error = await client.listGatewayConfigurations().catch((e: unknown) => e);
    const apiError = error as ApiError;
    expect(apiError.status).toBe(500);
    expect(apiError.problem).toEqual({});
    expect(apiError.message).toBe("Request failed with status 500");
  });

  it("rejects a non-array list payload with a clear ApiError", async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse({ items: [gateway] }));
    vi.stubGlobal("fetch", fetchMock);

    const error = await client.listGatewayConfigurations().catch((e: unknown) => e);
    expect(error).toBeInstanceOf(ApiError);
    const apiError = error as ApiError;
    expect(apiError.problem.title).toBe("Malformed response");
    expect(apiError.message).toContain("GET /api/gateway-configurations");
    expect(apiError.message).toContain("list of gateway configurations");
  });

  it("rejects list items that miss required gateway fields", async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse([{ id: "gw-2", priority: 2 }]));
    vi.stubGlobal("fetch", fetchMock);

    const error = await client.listGatewayConfigurations().catch((e: unknown) => e);
    expect(error).toBeInstanceOf(ApiError);
    expect((error as ApiError).status).toBe(200);
    expect((error as ApiError).message).toContain("list of gateway configurations");
  });

  it("lists routing history with the default limit", async () => {
    const entry = {
      id: "h-1",
      occurredAt: "2026-06-01T12:00:00Z",
      outcome: "succeeded",
      servedByGatewayId: "gw-1",
      servedByGatewayName: "Primary",
      modelUsed: "claude-fable-5-2",
      tokensUsed: 120,
      durationMs: 840,
      attempts: [
        {
          order: 1,
          gatewayId: "gw-1",
          gatewayName: "Primary",
          providerType: "anthropic-subscription",
          succeeded: true,
          failureMessage: null,
        },
      ],
    };
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse([entry]));
    vi.stubGlobal("fetch", fetchMock);

    // An older backend omits the attempt's model and the newer token counts: they are normalized to null.
    await expect(client.listRoutingHistory()).resolves.toEqual([
      { ...entry, inputTokens: null, cacheReadTokens: null, cacheWriteTokens: null, attempts: [{ ...entry.attempts[0], modelId: null }] },
    ]);
    expect(fetchMock).toHaveBeenCalledWith("/api/routing-history?limit=50", expect.anything());
  });

  it("keeps the model each routing attempt used", async () => {
    const entry = {
      id: "h-2",
      occurredAt: "2026-06-01T12:00:00Z",
      outcome: "succeeded",
      servedByGatewayId: "gw-1",
      servedByGatewayName: "Primary",
      modelUsed: "model-b",
      tokensUsed: 12,
      inputTokens: 1000,
      cacheReadTokens: 0,
      cacheWriteTokens: null,
      durationMs: 40,
      attempts: [
        { order: 1, gatewayId: "gw-1", gatewayName: "Primary", providerType: "api-key", succeeded: false, failureMessage: "HTTP 404", modelId: "model-a" },
        { order: 2, gatewayId: "gw-1", gatewayName: "Primary", providerType: "api-key", succeeded: true, failureMessage: null, modelId: "model-b" },
      ],
    };
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(jsonResponse([entry])));

    await expect(client.listRoutingHistory()).resolves.toEqual([entry]);
  });

  it("rejects routing history entries with malformed attempts", async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse([
        {
          id: "h-1",
          occurredAt: "2026-06-01T12:00:00Z",
          outcome: "failed",
          servedByGatewayName: null,
          modelUsed: null,
          durationMs: 10,
          attempts: [{ order: 1 }],
        },
      ]),
    );
    vi.stubGlobal("fetch", fetchMock);

    const error = await client.listRoutingHistory().catch((e: unknown) => e);
    expect(error).toBeInstanceOf(ApiError);
    expect((error as ApiError).problem.title).toBe("Malformed response");
    expect((error as ApiError).message).toContain("GET /api/routing-history");
  });

  it("rejects routing history entries with non-numeric token counts", async () => {
    const entry = {
      id: "h-1",
      occurredAt: "2026-06-01T12:00:00Z",
      outcome: "succeeded",
      servedByGatewayName: "Primary",
      modelUsed: "m",
      durationMs: 10,
      attempts: [],
      cacheReadTokens: "5000",
    };
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(jsonResponse([entry])));

    await expect(client.listRoutingHistory()).rejects.toThrow("GET /api/routing-history");
  });

  describe("getUsage", () => {
    const totals = { requests: 12, inputTokens: 1000, cacheReadTokens: 5000, cacheWriteTokens: 200, outputTokens: 900 };
    const gateway = { gatewayId: "gw-1", gatewayName: "8token", ...totals, models: [{ modelId: "claude-opus-5-5", ...totals }] };
    const report = { days: 7, from: "2026-12-19", to: "2026-12-25", gateways: [gateway] };

    it("requests the period and returns the report", async () => {
      const fetchMock = vi.fn().mockResolvedValue(jsonResponse(report));
      vi.stubGlobal("fetch", fetchMock);

      await expect(client.getUsage(7)).resolves.toEqual(report);
      expect(fetchMock).toHaveBeenCalledWith("/api/usage?days=7", expect.anything());
    });

    it.each([
      ["a list", []],
      ["no gateways", { ...report, gateways: undefined }],
      ["a gateway without a token count", { ...report, gateways: [{ ...gateway, outputTokens: undefined }] }],
      ["a gateway without models", { ...report, gateways: [{ ...gateway, models: null }] }],
      ["a model with a text count", { ...report, gateways: [{ ...gateway, models: [{ modelId: "m", ...totals, requests: "12" }] }] }],
    ])("rejects %s", async (_label, body) => {
      vi.stubGlobal("fetch", vi.fn().mockResolvedValue(jsonResponse(body)));

      const error = await client.getUsage(7).catch((e: unknown) => e);
      expect(error).toBeInstanceOf(ApiError);
      expect((error as ApiError).problem.title).toBe("Malformed response");
      expect((error as ApiError).message).toContain("GET /api/usage");
    });
  });

  it("rejects a non-object single gateway payload", async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse("not-a-gateway"));
    vi.stubGlobal("fetch", fetchMock);

    const error = await client.getGatewayConfiguration("gw-1").catch((e: unknown) => e);
    expect(error).toBeInstanceOf(ApiError);
    expect((error as ApiError).message).toContain("gateway configuration");
  });

  describe("sendPrompt", () => {
    const promptRequest: PromptRequest = {
      messages: [
        { role: "system", content: "Be brief." },
        { role: "user", content: "Hello" },
      ],
    };

    it("posts the messages and returns the routed reply", async () => {
      const reply = { content: "Hi!", modelUsed: "claude-fable-5-2", tokensUsed: 42 };
      const fetchMock = vi.fn().mockResolvedValue(jsonResponse(reply));
      vi.stubGlobal("fetch", fetchMock);

      await expect(client.sendPrompt(promptRequest)).resolves.toEqual(reply);
      const [url, init] = fetchMock.mock.calls[0];
      expect(url).toBe("/api/prompts");
      expect(init.method).toBe("POST");
      expect(new Headers(init.headers).get("Content-Type")).toBe("application/json");
      expect(JSON.parse(init.body)).toEqual(promptRequest);
    });

    it("returns the routing details when the backend sends them", async () => {
      const reply = {
        content: "Hi!",
        modelUsed: "m",
        tokensUsed: 1,
        servedByGatewayName: "Backup",
        attempts: 2,
        historyEntryId: null,
      };
      vi.stubGlobal("fetch", vi.fn().mockResolvedValue(jsonResponse(reply)));

      await expect(client.sendPrompt(promptRequest)).resolves.toEqual(reply);
    });

    it.each([
      [400, "Invalid prompt", "At least one message is required."],
      [502, "All gateways failed", "Every configured gateway failed to answer."],
      [503, "No gateway available", "No gateway is configured."],
    ])("surfaces a %i ProblemDetails as ApiError", async (status, title, detail) => {
      const fetchMock = vi
        .fn()
        .mockResolvedValue(problemResponse({ status, title, detail }, status));
      vi.stubGlobal("fetch", fetchMock);

      const error = await client.sendPrompt(promptRequest).catch((e: unknown) => e);
      expect(error).toBeInstanceOf(ApiError);
      const apiError = error as ApiError;
      expect(apiError.status).toBe(status);
      expect(apiError.problem).toEqual({ status, title, detail });
      expect(apiError.message).toBe(detail);
    });

    it("uses the first validation error as the message for a 400 with errors", async () => {
      const fetchMock = vi.fn().mockResolvedValue(
        problemResponse(
          {
            status: 400,
            title: "One or more validation errors occurred.",
            errors: { "Messages[0].Role": ["Role must be system, user or assistant."] },
          },
          400,
        ),
      );
      vi.stubGlobal("fetch", fetchMock);

      const error = await client.sendPrompt(promptRequest).catch((e: unknown) => e);
      expect((error as ApiError).message).toBe("Role must be system, user or assistant.");
    });

    it.each([
      ["a non-object", "plain text"],
      ["a missing content", { modelUsed: "m", tokensUsed: 1 }],
      ["a non-numeric tokensUsed", { content: "Hi", modelUsed: "m", tokensUsed: "1" }],
      ["a non-numeric attempts", { content: "Hi", modelUsed: "m", tokensUsed: 1, attempts: "2" }],
      ["a non-string historyEntryId", { content: "Hi", modelUsed: "m", tokensUsed: 1, historyEntryId: 7 }],
    ])("rejects %s payload as a malformed response", async (_label, payload) => {
      const fetchMock = vi.fn().mockResolvedValue(jsonResponse(payload));
      vi.stubGlobal("fetch", fetchMock);

      const error = await client.sendPrompt(promptRequest).catch((e: unknown) => e);
      expect(error).toBeInstanceOf(ApiError);
      const apiError = error as ApiError;
      expect(apiError.status).toBe(200);
      expect(apiError.problem.title).toBe("Malformed response");
      expect(apiError.message).toContain("POST /api/prompts");
    });
  });

  describe("compatibility", () => {
    const result = {
      gatewayId: "gw-1",
      gatewayName: "Primary",
      providerType: "api-key",
      baseUrl: "https://example.test",
      modelId: "claude-fable-5-2",
      checkedAt: "2026-12-09T20:50:00Z",
      checks: [
        { id: "openai-chat", label: "OpenAI chat completions", outcome: "passed", httpStatus: 200, durationMs: 1830, detail: null },
        { id: "anthropic-messages", label: "Anthropic messages", outcome: "failed", httpStatus: null, durationMs: 640, detail: "timeout" },
        { id: "anthropic-stream", label: "Anthropic streaming", outcome: "skipped", httpStatus: null, durationMs: 0, detail: null },
      ],
      claudeCode: { verdict: "unsupported", message: "No stream." },
    };

    it("posts to run the checks and returns the result", async () => {
      const fetchMock = vi.fn().mockResolvedValue(jsonResponse(result));
      vi.stubGlobal("fetch", fetchMock);

      await expect(client.runGatewayCompatibility("gw 1")).resolves.toEqual(result);
      expect(fetchMock).toHaveBeenCalledWith(
        "/api/gateway-configurations/gw%201/compatibility",
        expect.objectContaining({ method: "POST", body: undefined }),
      );
    });

    it("surfaces a 404 from the checks endpoint as ApiError", async () => {
      vi.stubGlobal(
        "fetch",
        vi.fn().mockResolvedValue(problemResponse({ status: 404, title: "Not Found", detail: "No such gateway" }, 404)),
      );

      const error = await client.runGatewayCompatibility("nope").catch((e: unknown) => e);
      expect(error).toBeInstanceOf(ApiError);
      expect((error as ApiError).status).toBe(404);
      expect((error as ApiError).message).toBe("No such gateway");
    });

    it.each([
      ["a missing claudeCode", { ...result, claudeCode: undefined }],
      ["an unknown verdict", { ...result, claudeCode: { verdict: "maybe", message: "x" } }],
      ["an unknown outcome", { ...result, checks: [{ ...result.checks[0], outcome: "partial" }] }],
      ["a non-numeric durationMs", { ...result, checks: [{ ...result.checks[0], durationMs: "1" }] }],
    ])("rejects %s as a malformed response", async (_label, payload) => {
      vi.stubGlobal("fetch", vi.fn().mockResolvedValue(jsonResponse(payload)));

      const error = await client.runGatewayCompatibility("gw-1").catch((e: unknown) => e);
      expect(error).toBeInstanceOf(ApiError);
      expect((error as ApiError).problem.title).toBe("Malformed response");
      expect((error as ApiError).message).toContain("/compatibility");
    });

    it("posts to create the Claude Code copy and parses the 201 body", async () => {
      const copy = { ...gateway, id: "gw-2", name: "Primary (Claude Code)", providerType: "anthropic-api-key", priority: 4 };
      const fetchMock = vi.fn().mockResolvedValue(jsonResponse(copy, 201));
      vi.stubGlobal("fetch", fetchMock);

      await expect(client.createClaudeCodeCopy("gw-1")).resolves.toEqual(copy);
      expect(fetchMock).toHaveBeenCalledWith(
        "/api/gateway-configurations/gw-1/claude-code-copy",
        expect.objectContaining({ method: "POST" }),
      );
    });

    it("surfaces a 400 from the copy endpoint with its ProblemDetails detail", async () => {
      const detail = "Only api-key gateways can be copied as anthropic-api-key gateways.";
      vi.stubGlobal(
        "fetch",
        vi.fn().mockResolvedValue(problemResponse({ status: 400, title: "Bad Request", detail }, 400)),
      );

      const error = await client.createClaudeCodeCopy("gw-1").catch((e: unknown) => e);
      expect(error).toBeInstanceOf(ApiError);
      expect((error as ApiError).message).toBe(detail);
    });
  });
});

describe("HttpApiClient: gateway enable switch", () => {
  const { enabled: _enabled, providerTypeEnabled: _typeEnabled, ...legacyGateway } = gateway;

  it("defaults missing enable flags to true (older backends)", async () => {
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(jsonResponse([legacyGateway])));

    const [listed] = await client.listGatewayConfigurations();
    expect(listed.enabled).toBe(true);
    expect(listed.providerTypeEnabled).toBe(true);
  });

  it("keeps the flags the server sends", async () => {
    const off = { ...gateway, enabled: false, providerTypeEnabled: false };
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(jsonResponse(off)));

    await expect(client.getGatewayConfiguration("gw-1")).resolves.toEqual(off);
  });

  it("rejects a non-boolean enabled flag as a malformed response", async () => {
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(jsonResponse([{ ...gateway, enabled: "no" }])));

    await expect(client.listGatewayConfigurations()).rejects.toThrow(/unexpected payload/);
  });

  it("PATCHes the enabled flag and returns the updated gateway", async () => {
    const off = { ...gateway, enabled: false };
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(off));
    vi.stubGlobal("fetch", fetchMock);

    await expect(client.setGatewayEnabled("gw 1", false)).resolves.toEqual(off);
    const [url, init] = fetchMock.mock.calls[0];
    expect(url).toBe("/api/gateway-configurations/gw%201/enabled");
    expect(init.method).toBe("PATCH");
    expect(JSON.parse(init.body)).toEqual({ enabled: false });
  });

  it("surfaces a 404 from the enable PATCH as ApiError with the detail", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn().mockResolvedValue(problemResponse({ status: 404, detail: "Gateway gw-9 not found" }, 404)),
    );

    const error = await client.setGatewayEnabled("gw-9", true).catch((e: unknown) => e);
    expect(error).toBeInstanceOf(ApiError);
    expect((error as ApiError).status).toBe(404);
    expect((error as ApiError).message).toBe("Gateway gw-9 not found");
  });

  it("rejects a malformed enable PATCH response", async () => {
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(jsonResponse({ ok: true })));

    await expect(client.setGatewayEnabled("gw-1", true)).rejects.toThrow(/unexpected payload/);
  });

  it("fetches provider types with their server flags; a missing schema (older backend) is null", async () => {
    const types = [
      { providerType: "anthropic-subscription", enabled: false },
      { providerType: "anthropic-api-key", enabled: true },
      { providerType: "api-key", enabled: true },
    ];
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(types));
    vi.stubGlobal("fetch", fetchMock);

    await expect(client.fetchProviderTypes()).resolves.toEqual(
      types.map((type) => ({ ...type, credentials: null })),
    );
    expect(fetchMock).toHaveBeenCalledWith("/api/provider-types", expect.anything());
  });

  it("fetches provider types with their credential schema", async () => {
    const types = [
      {
        providerType: "api-key",
        enabled: true,
        credentials: [
          { key: "baseUrl", required: true, secret: false, example: "https://api.openai.com", description: "Base URL." },
          { key: "apiKey", required: true, secret: true, example: "sk-...", description: "API key." },
        ],
      },
    ];
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(jsonResponse(types)));

    await expect(client.fetchProviderTypes()).resolves.toEqual(types);
  });

  it("rejects a provider type whose credential field is malformed", async () => {
    const types = [{ providerType: "api-key", enabled: true, credentials: [{ key: "apiKey", required: "yes" }] }];
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(jsonResponse(types)));

    await expect(client.fetchProviderTypes()).rejects.toThrow(/unexpected payload/);
  });

  it("rejects a malformed provider types payload", async () => {
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(jsonResponse([{ providerType: "api-key" }])));

    await expect(client.fetchProviderTypes()).rejects.toThrow(/unexpected payload/);
  });

  it("accepts the disabled routing status with its detail", async () => {
    const body = {
      gatewayId: "gw-1",
      providerType: "anthropic-subscription",
      status: "disabled",
      checkedAt: null,
      detail: "turned off for this gateway",
    };
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(jsonResponse(body)));

    await expect(client.getGatewayRoutingStatus("gw-1")).resolves.toEqual(body);
  });
});

describe("HttpApiClient: model catalog", () => {
  const catalog = {
    groups: [
      {
        source: "gateway",
        gatewayId: "gw-1",
        gatewayName: "ghost-cli",
        providerType: "api-key",
        models: [{ id: "claude-fable-5.2", name: "claude-fable-5.2", supportsUltraMode: true }],
        error: null,
      },
      {
        source: "gateway",
        gatewayId: "gw-2",
        gatewayName: "8token",
        providerType: "api-key",
        models: [],
        error: "API key gateway returned 401 (Unauthorized)",
      },
      {
        source: "built-in",
        gatewayId: null,
        gatewayName: null,
        providerType: "anthropic-subscription",
        models: [{ id: "claude-fable-5-2", name: "Claude Fable 5.2", supportsUltraMode: true }],
        error: null,
      },
    ],
    fetchedAt: "2026-12-10T01:00:00+00:00",
  };

  it("fetches the catalog without refresh by default", async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(catalog));
    vi.stubGlobal("fetch", fetchMock);

    await expect(client.fetchModelCatalog()).resolves.toEqual(catalog);
    expect(fetchMock).toHaveBeenCalledWith("/api/models/catalog", expect.anything());
  });

  it("asks the server to refresh its cache with refresh=true", async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(catalog));
    vi.stubGlobal("fetch", fetchMock);

    await client.fetchModelCatalog({ refresh: true });
    expect(fetchMock).toHaveBeenCalledWith("/api/models/catalog?refresh=true", expect.anything());
  });

  it("normalizes missing nullable group fields to null", async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse({
        groups: [{ source: "built-in", providerType: "anthropic-subscription", models: [] }],
        fetchedAt: "2026-12-10T01:00:00+00:00",
      }),
    );
    vi.stubGlobal("fetch", fetchMock);

    const result = await client.fetchModelCatalog();
    expect(result.groups[0]).toEqual({
      source: "built-in",
      gatewayId: null,
      gatewayName: null,
      providerType: "anthropic-subscription",
      models: [],
      error: null,
    });
  });

  it("rejects a malformed catalog with an ApiError", async () => {
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(jsonResponse({ groups: [{ source: "gateway" }] })));

    const error = await client.fetchModelCatalog().catch((e: unknown) => e);
    expect(error).toBeInstanceOf(ApiError);
    expect((error as ApiError).message).toMatch(/unexpected payload/);
  });

  it("surfaces a server error as an ApiError", async () => {
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(problemResponse({ status: 500, title: "Server error" }, 500)));

    const error = await client.fetchModelCatalog().catch((e: unknown) => e);
    expect(error).toBeInstanceOf(ApiError);
    expect((error as ApiError).status).toBe(500);
  });
});
