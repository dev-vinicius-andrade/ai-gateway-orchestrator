import { afterEach, describe, expect, it, vi } from "vitest";

import { ApiError, HttpApiClient, onUnauthorized } from "./client";
import type { ApiKey } from "./types";

function jsonResponse(body: unknown, status = 200) {
  return new Response(JSON.stringify(body), {
    status,
    headers: { "Content-Type": "application/json" },
  });
}

function stubFetch(response: Response) {
  const fetchMock = vi.fn().mockResolvedValue(response);
  vi.stubGlobal("fetch", fetchMock);
  return fetchMock;
}

const key: ApiKey = {
  id: "k-1",
  name: "Claude Code",
  prefix: "AbCdEfGh",
  createdAt: "2026-12-01T10:00:00Z",
  lastUsedAt: null,
  revokedAt: null,
};

const client = new HttpApiClient();

afterEach(() => {
  vi.unstubAllGlobals();
});

describe("HttpApiClient auth and keys", () => {
  it("sends same-origin cookies with every request", async () => {
    const fetchMock = stubFetch(jsonResponse({ setupRequired: false, legacyApiKeyConfigured: false }));

    await client.getSetupStatus();

    expect(fetchMock.mock.calls[0][1].credentials).toBe("same-origin");
  });

  it("reads the setup status and defaults a missing legacy flag to false", async () => {
    stubFetch(jsonResponse({ setupRequired: true }));

    await expect(client.getSetupStatus()).resolves.toEqual({
      setupRequired: true,
      legacyApiKeyConfigured: false,
    });
  });

  it("rejects a malformed setup status", async () => {
    stubFetch(jsonResponse({ setupRequired: "yes" }));

    await expect(client.getSetupStatus()).rejects.toThrow(/unexpected payload/);
  });

  it("completes setup and returns the first key", async () => {
    const fetchMock = stubFetch(
      jsonResponse({ username: "admin", apiKey: { ...key, key: "aigw_secret" } }),
    );

    const result = await client.completeSetup({
      setupCode: "ABCD-EFGH-JKLM",
      username: "admin",
      password: "correct horse battery",
    });

    expect(result).toEqual({ username: "admin", apiKey: { ...key, key: "aigw_secret" } });
    const [url, init] = fetchMock.mock.calls[0];
    expect(url).toBe("/api/setup");
    expect(init.method).toBe("POST");
    expect(JSON.parse(init.body)).toEqual({
      setupCode: "ABCD-EFGH-JKLM",
      username: "admin",
      password: "correct horse battery",
    });
  });

  it("logs in, reads the current user, logs out and changes the password", async () => {
    const fetchMock = stubFetch(jsonResponse({ username: "admin" }));
    await expect(client.login({ username: "admin", password: "pw" })).resolves.toEqual({ username: "admin" });
    expect(fetchMock.mock.calls[0][0]).toBe("/api/auth/login");

    stubFetch(jsonResponse({ username: "admin" }));
    await expect(client.getCurrentUser()).resolves.toEqual({ username: "admin" });

    const logoutMock = stubFetch(new Response(null, { status: 204 }));
    await client.logout();
    expect(logoutMock.mock.calls[0][0]).toBe("/api/auth/logout");
    expect(logoutMock.mock.calls[0][1].method).toBe("POST");

    const passwordMock = stubFetch(new Response(null, { status: 204 }));
    await client.changePassword({ currentPassword: "a", newPassword: "b" });
    expect(passwordMock.mock.calls[0][0]).toBe("/api/auth/password");
    expect(passwordMock.mock.calls[0][1].method).toBe("PUT");
    expect(JSON.parse(passwordMock.mock.calls[0][1].body)).toEqual({ currentPassword: "a", newPassword: "b" });
  });

  it("lists keys without any extra field the server might send", async () => {
    stubFetch(jsonResponse([{ ...key, key: "aigw_should_not_stay", hash: "abc" }]));

    await expect(client.listApiKeys()).resolves.toEqual([key]);
  });

  it("rejects a malformed key list", async () => {
    stubFetch(jsonResponse([{ id: "k-1" }]));

    await expect(client.listApiKeys()).rejects.toBeInstanceOf(ApiError);
  });

  it("creates a key and revokes one by encoded id", async () => {
    const createMock = stubFetch(jsonResponse({ ...key, key: "aigw_new" }, 201));
    await expect(client.createApiKey("CI")).resolves.toEqual({ ...key, key: "aigw_new" });
    expect(JSON.parse(createMock.mock.calls[0][1].body)).toEqual({ name: "CI" });

    const revokeMock = stubFetch(new Response(null, { status: 204 }));
    await client.revokeApiKey("k 1");
    expect(revokeMock.mock.calls[0][0]).toBe("/api/api-keys/k%201");
    expect(revokeMock.mock.calls[0][1].method).toBe("DELETE");
  });

  it("notifies listeners on a 401 from a session endpoint", async () => {
    const listener = vi.fn();
    const unsubscribe = onUnauthorized(listener);
    stubFetch(jsonResponse({ status: 401, title: "Unauthorized" }, 401));

    await expect(client.listGatewayConfigurations()).rejects.toMatchObject({ status: 401 });
    expect(listener).toHaveBeenCalledTimes(1);

    unsubscribe();
    stubFetch(jsonResponse({ status: 401 }, 401));
    await expect(client.listApiKeys()).rejects.toMatchObject({ status: 401 });
    expect(listener).toHaveBeenCalledTimes(1);
  });

  it("does not notify on a 401 from login or setup", async () => {
    const listener = vi.fn();
    const unsubscribe = onUnauthorized(listener);

    stubFetch(jsonResponse({ status: 401, detail: "Wrong username or password." }, 401));
    await expect(client.login({ username: "a", password: "b" })).rejects.toThrow("Wrong username or password.");
    stubFetch(jsonResponse({ status: 401 }, 401));
    await expect(
      client.completeSetup({ setupCode: "x", username: "a", password: "b" }),
    ).rejects.toMatchObject({ status: 401 });

    expect(listener).not.toHaveBeenCalled();
    unsubscribe();
  });
});
