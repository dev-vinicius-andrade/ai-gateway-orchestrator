import { afterEach, describe, expect, it, vi } from "vitest";

import { ApiError, HttpApiClient } from "./client";
import type { GatewayHealth, RelayEvent, SessionSummary } from "./types";

function jsonResponse(body: unknown, status = 200) {
  return new Response(JSON.stringify(body), { status, headers: { "Content-Type": "application/json" } });
}

function stubFetch(response: Response) {
  const fetchMock = vi.fn().mockResolvedValue(response);
  vi.stubGlobal("fetch", fetchMock);
  return fetchMock;
}

const client = new HttpApiClient();

const downHealth: GatewayHealth = {
  state: "down",
  downUntil: "2026-06-01T14:05:00Z",
  consecutiveFailures: 0,
  tripCount: 2,
  lastFailureAt: "2026-06-01T14:00:00Z",
  lastFailureReason: "HTTP 529: overloaded",
  lastSuccessAt: null,
};

const gatewayPayload = {
  id: "gw-1",
  name: "Primary",
  providerType: "anthropic-api-key",
  priority: 1,
  modelId: "m",
  effortLevel: "high",
  ultraMode: false,
  enabled: true,
  providerTypeEnabled: true,
  credentialKeys: [],
  baseUrl: null,
  createdAt: "2026-01-01T00:00:00Z",
  updatedAt: "2026-01-01T00:00:00Z",
};

const session: SessionSummary = {
  sessionKey: "abc-123",
  firstSeenAt: "2026-06-01T12:00:00Z",
  lastActivityAt: "2026-06-01T12:05:00Z",
  requests: 4,
  failedRequests: 1,
  switches: 2,
  takeovers: 0,
  lastGatewayName: "Primary",
  lastPromptPreview: "fix the build",
};

const event: RelayEvent = {
  id: "ev-1",
  requestId: "req-1",
  occurredAt: "2026-06-01T12:00:00Z",
  kind: "request-started",
  gatewayId: null,
  gatewayName: null,
  detail: null,
  model: "claude-fable-5-2",
  inputTokens: null,
  outputTokens: null,
  promptPreview: "hello",
};

afterEach(() => {
  vi.unstubAllGlobals();
});

describe("HttpApiClient: relay resilience endpoints", () => {
  it("passes gateway health through and rejects a malformed one", async () => {
    stubFetch(jsonResponse([{ ...gatewayPayload, health: downHealth }]));
    const [gateway] = await client.listGatewayConfigurations();
    expect(gateway.health).toEqual(downHealth);

    stubFetch(jsonResponse([{ ...gatewayPayload, health: { state: "sideways" } }]));
    await expect(client.listGatewayConfigurations()).rejects.toBeInstanceOf(ApiError);
  });

  it("accepts gateways without health (older backends)", async () => {
    stubFetch(jsonResponse([gatewayPayload]));
    const [gateway] = await client.listGatewayConfigurations();
    expect(gateway.health ?? null).toBeNull();
  });

  it("accepts the down routing status", async () => {
    stubFetch(
      jsonResponse({ gatewayId: "gw-1", providerType: "x", status: "down", checkedAt: null, detail: "marked down" }),
    );
    await expect(client.getGatewayRoutingStatus("gw-1")).resolves.toMatchObject({ status: "down" });
  });

  it("resets a gateway's health with POST and accepts 204", async () => {
    const fetchMock = stubFetch(new Response(null, { status: 204 }));
    await expect(client.resetGatewayHealth("gw 1")).resolves.toBeUndefined();
    expect(fetchMock).toHaveBeenCalledWith(
      "/api/gateway-configurations/gw%201/health/reset",
      expect.objectContaining({ method: "POST", credentials: "same-origin" }),
    );
  });

  it("surfaces the ProblemDetails of a failed reset", async () => {
    stubFetch(jsonResponse({ status: 404, title: "Not Found", detail: "Gateway gw-1 not found" }, 404));
    await expect(client.resetGatewayHealth("gw-1")).rejects.toMatchObject({
      status: 404,
      message: "Gateway gw-1 not found",
    });
  });

  it("lists sessions with the limit and fills missing nullable fields", async () => {
    const { lastGatewayName: _gateway, lastPromptPreview: _preview, ...older } = session;
    const fetchMock = stubFetch(jsonResponse([session, { ...older, sessionKey: "old" }]));
    const sessions = await client.listSessions();
    expect(fetchMock).toHaveBeenCalledWith("/api/sessions?limit=50", expect.anything());
    expect(sessions[0]).toEqual(session);
    expect(sessions[1]).toMatchObject({ sessionKey: "old", lastGatewayName: null, lastPromptPreview: null });
  });

  it("rejects a malformed session list", async () => {
    stubFetch(jsonResponse([{ sessionKey: 4 }]));
    await expect(client.listSessions()).rejects.toMatchObject({ problem: { title: "Malformed response" } });
  });

  it("lists a session's events with the after cursor, encoded", async () => {
    const fetchMock = stubFetch(jsonResponse([event]));
    await expect(
      client.listSessionEvents("a/b c", { after: "2026-06-01T12:00:00.123Z", limit: 500 }),
    ).resolves.toEqual([event]);
    expect(fetchMock).toHaveBeenCalledWith(
      "/api/sessions/a%2Fb%20c/events?after=2026-06-01T12%3A00%3A00.123Z&limit=500",
      expect.anything(),
    );
  });

  it("asks for every event when no cursor is given and fills missing fields", async () => {
    const fetchMock = stubFetch(jsonResponse([{ id: "e", occurredAt: "t", kind: "gateway-down", requestId: null }]));
    const [only] = await client.listSessionEvents("s");
    expect(fetchMock).toHaveBeenCalledWith("/api/sessions/s/events", expect.anything());
    expect(only).toEqual({
      id: "e",
      requestId: null,
      occurredAt: "t",
      kind: "gateway-down",
      gatewayId: null,
      gatewayName: null,
      detail: null,
      model: null,
      inputTokens: null,
      outputTokens: null,
      promptPreview: null,
    });
  });

  it("rejects malformed events", async () => {
    stubFetch(jsonResponse([{ ...event, inputTokens: "many" }]));
    await expect(client.listSessionEvents("s")).rejects.toBeInstanceOf(ApiError);
  });

  it("lists recent events across sessions, keeping their session key", async () => {
    const fetchMock = stubFetch(jsonResponse([{ ...event, sessionKey: "abc" }]));
    await expect(client.listRecentEvents({ limit: 10 })).resolves.toEqual([{ ...event, sessionKey: "abc" }]);
    expect(fetchMock).toHaveBeenCalledWith("/api/events/recent?limit=10", expect.anything());

    stubFetch(jsonResponse({ not: "a list" }));
    await expect(client.listRecentEvents()).rejects.toBeInstanceOf(ApiError);
  });
});
