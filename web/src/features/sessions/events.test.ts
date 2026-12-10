import { describe, expect, it } from "vitest";

import type { RelayEvent } from "../../api/types";
import { groupByRequest, kindLabel, kindTone, mergeEvents, shortSessionKey } from "./events";
import { formatRelative } from "./time";

function ev(id: string, overrides: Partial<RelayEvent> = {}): RelayEvent {
  return {
    id,
    requestId: "req-1",
    occurredAt: `2026-06-01T12:00:0${id.slice(-1)}Z`,
    kind: "request-started",
    gatewayId: null,
    gatewayName: null,
    detail: null,
    model: null,
    inputTokens: null,
    outputTokens: null,
    promptPreview: null,
    ...overrides,
  };
}

describe("session events", () => {
  it("labels kinds in words and falls back to the raw kind", () => {
    expect(kindLabel("attempt-failed")).toBe("Attempt failed");
    expect(kindTone("attempt-failed")).toBe("error");
    expect(kindTone("takeover")).toBe("warn");
    expect(kindTone("request-completed")).toBe("ok");
    expect(kindTone("retry-wait")).toBe("neutral");
    expect(kindLabel("brand-new-kind")).toBe("brand-new-kind");
    expect(kindTone("brand-new-kind")).toBe("neutral");
    expect(kindLabel("toString")).toBe("toString");
  });

  it("merges by id, skipping duplicates, ordered by time", () => {
    const merged = mergeEvents([ev("e1"), ev("e3")], [ev("e3"), ev("e2"), ev("e4")]);
    expect(merged.map((event) => event.id)).toEqual(["e1", "e2", "e3", "e4"]);
  });

  it("groups by request and summarizes each one", () => {
    const groups = groupByRequest([
      ev("e1", { promptPreview: "fix it", model: "m-1" }),
      ev("e2", { kind: "attempt-failed", gatewayName: "A", detail: "HTTP 529" }),
      ev("e3", { requestId: null, kind: "gateway-down", gatewayName: "A" }),
      ev("e4", { requestId: "req-2", kind: "request-started" }),
      ev("e5", {
        kind: "request-completed",
        gatewayName: "B",
        model: "m-1",
        inputTokens: 10,
        outputTokens: 20,
      }),
    ]);
    expect(groups.map((group) => group.key)).toEqual(["req-1", "event:e3", "req-2"]);
    expect(groups[0]).toMatchObject({
      status: "completed",
      promptPreview: "fix it",
      model: "m-1",
      finalGatewayName: "B",
      durationMs: 4000,
      inputTokens: 10,
      outputTokens: 20,
    });
    expect(groups[0].events.map((event) => event.id)).toEqual(["e1", "e2", "e5"]);
    expect(groups[1].status).toBeNull();
    expect(groups[2]).toMatchObject({ status: "in-progress", durationMs: null });
  });

  it("marks a request failed when it ended in request-failed", () => {
    const [group] = groupByRequest([ev("e1"), ev("e2", { kind: "request-failed", detail: "all down" })]);
    expect(group.status).toBe("failed");
  });

  it("shortens long session keys only", () => {
    expect(shortSessionKey("unknown")).toBe("unknown");
    expect(shortSessionKey("0123456789abcdef")).toBe("01234567…");
  });

  it("formats relative times", () => {
    const now = Date.parse("2026-06-01T12:00:00Z");
    expect(formatRelative("2026-06-01T11:59:58Z", now)).toBe("just now");
    expect(formatRelative("2026-06-01T11:59:30Z", now)).toBe("30 s ago");
    expect(formatRelative("2026-06-01T11:55:00Z", now)).toBe("5 min ago");
    expect(formatRelative("2026-06-01T09:00:00Z", now)).toBe("3 h ago");
    expect(formatRelative("2026-05-30T12:00:00Z", now)).toBe("2 d ago");
    expect(formatRelative("not a date", now)).toBe("not a date");
  });
});
