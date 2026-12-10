import { act, fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";

import type { RelayEvent, SessionSummary } from "../../api/types";
import { type EventsCall, installFetchStub, jsonResponse, renderApp } from "../../testing/appHarness";

const SESSION_KEY = "6f1c2a9e-1111-4222-8333-944455556666";

function session(overrides: Partial<SessionSummary> = {}): SessionSummary {
  return {
    sessionKey: SESSION_KEY,
    firstSeenAt: "2026-06-01T11:00:00Z",
    lastActivityAt: new Date(Date.now() - 2 * 60_000).toISOString(),
    requests: 7,
    failedRequests: 2,
    switches: 3,
    takeovers: 1,
    lastGatewayName: "Backup",
    lastPromptPreview: "Refactor the routing engine and add tests",
    ...overrides,
  };
}

function ev(id: string, second: number, overrides: Partial<RelayEvent> = {}): RelayEvent {
  return {
    id,
    requestId: "req-1",
    occurredAt: `2026-06-01T12:00:${String(second).padStart(2, "0")}Z`,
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

const FIRST_LOAD: RelayEvent[] = [
  ev("e1", 1, { promptPreview: "fix the failing build", model: "claude-fable-5-2" }),
  ev("e2", 2, { kind: "attempt-failed", gatewayName: "Primary", detail: "HTTP 529: overloaded" }),
  ev("e3", 3, { kind: "gateway-switched", gatewayName: "Backup", detail: "Primary -> Backup" }),
  ev("e4", 9, {
    kind: "request-completed",
    gatewayName: "Backup",
    model: "claude-fable-5-2",
    inputTokens: 120,
    outputTokens: 480,
  }),
  ev("e5", 10, { requestId: "req-2", promptPreview: "now add docs" }),
];

/** Serves `events` filtered by `after`, also echoing an already-known event to test dedupe. */
function eventsServer(events: RelayEvent[]) {
  const calls: EventsCall[] = [];
  const answer = (call: EventsCall) => {
    calls.push(call);
    const newer = call.after === null ? events : events.filter((event) => event.occurredAt > call.after!);
    const echo = call.after === null ? [] : events.filter((event) => event.occurredAt === call.after);
    return jsonResponse(200, [...echo, ...newer]);
  };
  return { calls, answer };
}

afterEach(() => {
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

describe("sessions list", () => {
  it("is reachable from the navigation and lists sessions with their counts", async () => {
    installFetchStub({ sessions: [session()] });
    const { router } = renderApp("/");
    await userEvent.click(screen.getByRole("link", { name: "Sessions" }));
    expect(router.state.location.pathname).toBe("/sessions");

    const table = await screen.findByRole("table", { name: "Claude Code sessions" });
    const [header, row] = within(table).getAllByRole("row");
    expect(within(header).getAllByRole("columnheader").map((cell) => cell.textContent)).toEqual([
      "Session",
      "Last activity",
      "Requests",
      "Failures",
      "Switches",
      "Takeovers",
      "Last gateway",
      "Last prompt",
    ]);
    const cells = within(row).getAllByRole("cell").map((cell) => cell.textContent);
    expect(cells).toEqual(["2 min ago", "7", "2", "3", "1", "Backup", "Refactor the routing engine and add tests"]);
    const link = within(row).getByRole("link", { name: "6f1c2a9e…" });
    expect(link).toHaveAttribute("title", SESSION_KEY);
  });

  it("opens a session's timeline from its row", async () => {
    installFetchStub({ sessions: [session()], sessionEvents: { [SESSION_KEY]: FIRST_LOAD } });
    const { router } = renderApp("/sessions");
    await userEvent.click(await screen.findByRole("link", { name: "6f1c2a9e…" }));
    expect(router.state.location.pathname).toBe(`/sessions/${SESSION_KEY}`);
    expect(await screen.findByRole("heading", { name: "Request 1" })).toBeInTheDocument();
  });

  it("shows the empty state, and an error with retry", async () => {
    installFetchStub({ sessions: [] });
    renderApp("/sessions");
    expect(await screen.findByRole("heading", { name: "No sessions yet" })).toBeInTheDocument();
    vi.unstubAllGlobals();

    let fail = true;
    installFetchStub({
      sessions: () =>
        fail ? jsonResponse(500, { status: 500, title: "Error", detail: "Database unavailable" }) : jsonResponse(200, [session()]),
    });
    renderApp("/sessions");
    const alert = await screen.findByRole("alert");
    expect(alert).toHaveTextContent("Database unavailable");
    fail = false;
    await userEvent.click(within(alert).getByRole("button", { name: "Retry" }));
    expect(await screen.findByRole("table")).toBeInTheDocument();
  });

  it("refreshes every 5 seconds", async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    let calls = 0;
    installFetchStub({
      sessions: () => {
        calls += 1;
        return jsonResponse(200, [session({ requests: calls === 1 ? 7 : 8 })]);
      },
    });
    renderApp("/sessions");
    const table = await screen.findByRole("table");
    expect(within(table).getAllByRole("cell")[1]).toHaveTextContent("7");

    await act(async () => {
      await vi.advanceTimersByTimeAsync(5000);
    });
    await waitFor(() => expect(within(table).getAllByRole("cell")[1]).toHaveTextContent("8"));
  });
});

describe("session detail timeline", () => {
  it("groups events by request with kind labels, facts and status", async () => {
    installFetchStub({ sessionEvents: { [SESSION_KEY]: FIRST_LOAD } });
    renderApp(`/sessions/${SESSION_KEY}`);

    const requests = await screen.findByRole("list", { name: "Requests in this session" });
    const [first, second] = within(requests).getAllByRole("listitem", { name: /Request \d/ });

    expect(within(first).getByText("Completed", { selector: ".timeline-request__header *" })).toBeInTheDocument();
    expect(within(first).getByText("fix the failing build")).toBeInTheDocument();
    expect(first).toHaveTextContent("claude-fable-5-2");
    expect(first).toHaveTextContent("8.0 s");
    expect(first).toHaveTextContent("120 in / 480 out");

    const steps = within(first).getAllByRole("listitem");
    expect(steps.map((step) => step.querySelector(".status-badge")?.textContent)).toEqual([
      "Started",
      "Attempt failed",
      "Switched gateway",
      "Completed",
    ]);
    expect(steps[1]).toHaveTextContent("HTTP 529: overloaded");
    expect(steps[1].querySelector(".status-badge")).toHaveClass("status-badge--error");
    expect(steps[2].querySelector(".status-badge")).toHaveClass("status-badge--warn");

    expect(within(second).getByText("In progress")).toBeInTheDocument();
    expect(within(second).getByText("now add docs")).toBeInTheDocument();
  });

  it("polls with after= the last event, appends without duplicates and announces finished requests", async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    const events = [...FIRST_LOAD];
    const server = eventsServer(events);
    installFetchStub({ sessionEvents: server.answer });
    renderApp(`/sessions/${SESSION_KEY}`);
    await screen.findByRole("heading", { name: "Request 2" });
    expect(server.calls[0].after).toBeNull();

    events.push(
      ev("e6", 20, { requestId: "req-2", kind: "request-completed", gatewayName: "Primary", outputTokens: 5 }),
    );
    await act(async () => {
      await vi.advanceTimersByTimeAsync(3000);
    });

    await waitFor(() => expect(server.calls.length).toBeGreaterThanOrEqual(2));
    expect(server.calls[1].after).toBe("2026-06-01T12:00:10Z");
    await waitFor(() =>
      expect(document.querySelector("[aria-live='polite']")).toHaveTextContent("A request completed on Primary."),
    );
    const second = screen.getByRole("listitem", { name: /Request 2/ });
    await waitFor(() => expect(within(second).getAllByText("Completed")).toHaveLength(2));
    // e5 was echoed by the server but shown once.
    expect(screen.getAllByText("now add docs")).toHaveLength(1);
    expect(within(second).getAllByRole("listitem")).toHaveLength(2);
  });

  it("does not announce requests already finished on the first load", async () => {
    installFetchStub({ sessionEvents: { [SESSION_KEY]: FIRST_LOAD } });
    renderApp(`/sessions/${SESSION_KEY}`);
    await screen.findByRole("heading", { name: "Request 1" });
    expect(document.querySelector("[aria-live='polite']")).toHaveTextContent("");
  });

  it("shows an 'N new events' pill when scrolled up, and jumps to the end on click", async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    const events = [...FIRST_LOAD];
    const server = eventsServer(events);
    installFetchStub({ sessionEvents: server.answer });
    renderApp(`/sessions/${SESSION_KEY}`);
    const scroller = await screen.findByRole("region", { name: "Session timeline" });

    Object.defineProperty(scroller, "scrollHeight", { configurable: true, value: 1000 });
    Object.defineProperty(scroller, "clientHeight", { configurable: true, value: 300 });
    scroller.scrollTop = 0;
    fireEvent.scroll(scroller);

    events.push(
      ev("e6", 20, { requestId: "req-2", kind: "attempt-failed", gatewayName: "Primary" }),
      ev("e7", 21, { requestId: "req-2", kind: "retry-wait", detail: "Round 1 failed, waiting 2 s" }),
    );
    await act(async () => {
      await vi.advanceTimersByTimeAsync(3000);
    });

    const pill = await screen.findByRole("button", { name: "2 new events" });
    expect(scroller.scrollTop).toBe(0);
    await userEvent.click(pill);
    expect(scroller.scrollTop).toBe(1000);
    expect(screen.queryByRole("button", { name: /new event/ })).not.toBeInTheDocument();
  });

  it("shows the empty state for a session without events", async () => {
    installFetchStub();
    renderApp("/sessions/unknown");
    expect(await screen.findByRole("heading", { name: "No events for this session" })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "All sessions" })).toHaveAttribute("href", "/sessions");
  });
});
