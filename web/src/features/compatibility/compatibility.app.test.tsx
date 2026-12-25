import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";

import type {
  ClaudeCodeVerdict,
  GatewayCompatibilityResult,
  GatewayConfiguration,
} from "../../api/types";
import { installFetchStub, jsonResponse, renderApp } from "../../testing/appHarness";

function gateway(id: string, name: string, priority: number, providerType = "api-key"): GatewayConfiguration {
  return {
    id,
    name,
    providerType,
    priority,
    modelId: "claude-fable-5.2",
    fallbackModelIds: [],
    modelMappings: [],
    effortLevel: "high",
    ultraMode: false,
    enabled: true,
    providerTypeEnabled: true,
    credentialKeys: [],
    baseUrl: null,
    createdAt: "2026-01-01T00:00:00Z",
    updatedAt: "2026-01-01T00:00:00Z",
  };
}

function result(
  config: GatewayConfiguration,
  verdict: ClaudeCodeVerdict,
  message = `Message for ${config.name}.`,
): GatewayCompatibilityResult {
  return {
    gatewayId: config.id,
    gatewayName: config.name,
    providerType: config.providerType,
    baseUrl: "https://ghostcli.cloud",
    modelId: config.modelId,
    checkedAt: "2026-12-09T20:50:00Z",
    checks: [
      { id: "openai-chat", label: "OpenAI chat completions", outcome: "passed", httpStatus: 200, durationMs: 1830, detail: null },
      { id: "anthropic-messages", label: "Anthropic messages", outcome: "failed", httpStatus: 502, durationMs: 640, detail: "HTTP 502: error code: 502" },
      { id: "anthropic-stream", label: "Anthropic streaming (used by Claude Code)", outcome: "skipped", httpStatus: null, durationMs: 0, detail: "skipped: messages failed" },
    ],
    claudeCode: { verdict, message },
  };
}

function deferred<T>() {
  let resolve!: (value: T) => void;
  const promise = new Promise<T>((r) => {
    resolve = r;
  });
  return { promise, resolve };
}

const alpha = gateway("a", "Alpha", 1);
const beta = gateway("b", "Beta", 2, "anthropic-api-key");
const gamma = gateway("c", "Gamma", 3);

async function cardFor(name: string) {
  return screen.findByRole("listitem", { name });
}

afterEach(() => {
  vi.unstubAllGlobals();
});

describe("Compatibility page", () => {
  it("is reachable from the primary navigation after Playground", async () => {
    const user = userEvent.setup();
    installFetchStub({ initialConfigs: [alpha] });
    renderApp("/");

    const nav = screen.getByRole("navigation", { name: "Primary" });
    const links = within(nav).getAllByRole("link").map((link) => link.textContent);
    expect(links.indexOf("Compatibility")).toBe(links.indexOf("Playground") + 1);

    await user.click(within(nav).getByRole("link", { name: "Compatibility" }));
    await screen.findByRole("list", { name: "Compatibility" });
    expect(screen.getByRole("heading", { level: 1, name: "Compatibility" })).toBeInTheDocument();
  });

  it("lists gateways in priority order with placeholders before a run", async () => {
    installFetchStub({ initialConfigs: [gamma, alpha, beta] });
    renderApp("/compatibility");

    const list = await screen.findByRole("list", { name: "Compatibility" });
    const names = within(list).getAllByRole("heading", { level: 2 }).map((h) => h.textContent);
    expect(names).toEqual(["Alpha", "Beta", "Gamma"]);
    expect(
      screen.getByText(/Checks each gateway with its saved credentials to see whether Claude Code can use it\./),
    ).toBeInTheDocument();

    const card = await cardFor("Alpha");
    expect(within(card).getByText("Base URL").nextElementSibling).toHaveTextContent("—");
    expect(within(card).getByText("Priority").nextElementSibling).toHaveTextContent("1");
    expect(within(card).getByText("Provider").nextElementSibling).toHaveTextContent("api-key");
    expect(within(card).queryByRole("table")).not.toBeInTheDocument();
    expect(within(card).queryByText("Not compatible")).not.toBeInTheDocument();
  });

  it("shows the Claude Code only verdict without the copy button", async () => {
    const user = userEvent.setup();
    installFetchStub({
      initialConfigs: [alpha],
      compatibility: () =>
        Promise.resolve(jsonResponse(200, result(alpha, "claude-code-only", "Anthropic accepts this subscription token only on Claude Code's own requests."))),
    });
    renderApp("/compatibility");

    const card = await cardFor("Alpha");
    await user.click(within(card).getByRole("button", { name: "Run checks" }));

    expect(await within(card).findByText("Claude Code only")).toBeInTheDocument();
    expect(within(card).getByText(/only on Claude Code's own requests/)).toBeInTheDocument();
    expect(within(card).queryByRole("button", { name: "Create Claude Code copy" })).not.toBeInTheDocument();
  });

  it("shows a busy card while checking, then the verdict, message and check rows", async () => {
    const user = userEvent.setup();
    const pending = deferred<Response>();
    installFetchStub({ initialConfigs: [alpha], compatibility: () => pending.promise });
    renderApp("/compatibility");

    const card = await cardFor("Alpha");
    await user.click(within(card).getByRole("button", { name: "Run checks" }));

    expect(card).toHaveAttribute("aria-busy", "true");
    expect(within(card).getByRole("button", { name: "Checking…" })).toBeDisabled();
    expect(within(card).getByText("This can take up to a minute and a half.")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Run all" })).toBeDisabled();

    pending.resolve(jsonResponse(200, result(alpha, "unsupported", "Claude Code needs a stream.")));

    expect(await within(card).findByText("Not compatible")).toBeInTheDocument();
    expect(card).toHaveAttribute("aria-busy", "false");
    expect(within(card).getByText("Claude Code needs a stream.")).toBeInTheDocument();
    expect(within(card).getByText("Base URL").nextElementSibling).toHaveTextContent("https://ghostcli.cloud");
    expect(within(card).getByRole("button", { name: "Run checks" })).toBeEnabled();

    const table = within(card).getByRole("table", { name: "Checks for Alpha" });
    const headers = within(table).getAllByRole("columnheader").map((h) => h.textContent);
    expect(headers).toEqual(["Check", "Result", "HTTP", "Time", "Detail"]);

    const [, chat, messages, stream] = within(table).getAllByRole("row");
    expect(within(chat).getByRole("rowheader")).toHaveTextContent("OpenAI chat completions");
    expect(chat).toHaveTextContent("Passed");
    expect(chat).toHaveTextContent("200");
    expect(chat).toHaveTextContent("1.8 s");
    expect(messages).toHaveTextContent("Failed");
    expect(messages).toHaveTextContent("0.6 s");
    expect(messages).toHaveTextContent("HTTP 502: error code: 502");
    expect(stream).toHaveTextContent("Skipped");
    const streamCells = within(stream).getAllByRole("cell").map((c) => c.textContent);
    expect(streamCells).toEqual(["Skipped", "—", "—", "skipped: messages failed"]);

    expect(within(card).queryByRole("button", { name: "Create Claude Code copy" })).not.toBeInTheDocument();
  });

  it("shows the ready verdict without a copy button", async () => {
    const user = userEvent.setup();
    installFetchStub({ initialConfigs: [beta], compatibility: { b: result(beta, "ready") } });
    renderApp("/compatibility");

    const card = await cardFor("Beta");
    await user.click(within(card).getByRole("button", { name: "Run checks" }));

    expect(await within(card).findByText("Works with Claude Code")).toBeInTheDocument();
    expect(within(card).queryByRole("button", { name: "Create Claude Code copy" })).not.toBeInTheDocument();
  });

  it("creates the Claude Code copy of a convertible gateway and shows it in the list", async () => {
    const user = userEvent.setup();
    const stub = installFetchStub({
      initialConfigs: [alpha, gamma],
      compatibility: { a: result(alpha, "convertible") },
    });
    renderApp("/compatibility");

    const card = await cardFor("Alpha");
    await user.click(within(card).getByRole("button", { name: "Run checks" }));
    expect(await within(card).findByText("Needs a Claude Code copy")).toBeInTheDocument();

    stub.hangNextRequest();
    await user.click(within(card).getByRole("button", { name: "Create Claude Code copy" }));
    expect(within(card).getByRole("button", { name: "Creating…" })).toBeDisabled();
    expect(stub.requests("POST", "/api/gateway-configurations/a/claude-code-copy")).toHaveLength(1);
  });

  it("shows the created copy with an edit link and refreshes the gateway list", async () => {
    const user = userEvent.setup();
    const stub = installFetchStub({
      initialConfigs: [alpha, gamma],
      compatibility: { a: result(alpha, "convertible") },
    });
    renderApp("/compatibility");

    const card = await cardFor("Alpha");
    await user.click(within(card).getByRole("button", { name: "Run checks" }));
    await user.click(await within(card).findByRole("button", { name: "Create Claude Code copy" }));

    const note = await within(card).findByRole("status");
    expect(note).toHaveTextContent("Created Alpha (Claude Code) at priority 4.");
    expect(within(note).getByRole("link", { name: "Edit it" })).toHaveAttribute("href", "/gateways/gw-1/edit");
    expect(within(card).queryByRole("button", { name: "Create Claude Code copy" })).not.toBeInTheDocument();

    expect(await cardFor("Alpha (Claude Code)")).toBeInTheDocument();
    expect(stub.requests("GET", "/api/gateway-configurations")).toHaveLength(2);
    // The earlier result survives the list refresh.
    expect(within(card).getByText("Needs a Claude Code copy")).toBeInTheDocument();
  });

  it("shows the ProblemDetails detail when creating the copy fails", async () => {
    const user = userEvent.setup();
    installFetchStub({
      initialConfigs: [alpha],
      compatibility: { a: result(alpha, "convertible") },
      claudeCodeCopyStatus: 400,
      claudeCodeCopyProblem: {
        status: 400,
        title: "Bad Request",
        detail: "Only api-key gateways can be copied as anthropic-api-key gateways.",
      },
    });
    renderApp("/compatibility");

    const card = await cardFor("Alpha");
    await user.click(within(card).getByRole("button", { name: "Run checks" }));
    await user.click(await within(card).findByRole("button", { name: "Create Claude Code copy" }));

    expect(await within(card).findByRole("alert")).toHaveTextContent(
      "Only api-key gateways can be copied as anthropic-api-key gateways.",
    );
    expect(within(card).getByRole("button", { name: "Create Claude Code copy" })).toBeEnabled();
  });

  it("shows the generic network error when creating the copy cannot reach the API", async () => {
    const user = userEvent.setup();
    installFetchStub({
      initialConfigs: [alpha],
      compatibility: { a: result(alpha, "convertible") },
      rejectClaudeCodeCopy: true,
    });
    renderApp("/compatibility");

    const card = await cardFor("Alpha");
    await user.click(within(card).getByRole("button", { name: "Run checks" }));
    await user.click(await within(card).findByRole("button", { name: "Create Claude Code copy" }));

    expect(await within(card).findByRole("alert")).toHaveTextContent(
      "The gateway API is not reachable — is the API container up?",
    );
  });

  it("shows a server error inline on the card and re-enables the button", async () => {
    const user = userEvent.setup();
    installFetchStub({
      initialConfigs: [alpha],
      compatibility: () =>
        jsonResponse(500, { status: 500, title: "Internal Server Error", detail: "Checks crashed" }),
    });
    renderApp("/compatibility");

    const card = await cardFor("Alpha");
    await user.click(within(card).getByRole("button", { name: "Run checks" }));

    expect(await within(card).findByRole("alert")).toHaveTextContent("Checks crashed");
    expect(within(card).getByRole("button", { name: "Run checks" })).toBeEnabled();
    expect(card).toHaveAttribute("aria-busy", "false");
  });

  it("shows the generic network error when the checks cannot reach the API", async () => {
    const user = userEvent.setup();
    installFetchStub({
      initialConfigs: [alpha],
      compatibility: () => {
        throw new TypeError("Failed to fetch");
      },
    });
    renderApp("/compatibility");

    const card = await cardFor("Alpha");
    await user.click(within(card).getByRole("button", { name: "Run checks" }));

    expect(await within(card).findByRole("alert")).toHaveTextContent(
      "The gateway API is not reachable — is the API container up?",
    );
    expect(within(card).getByRole("button", { name: "Run checks" })).toBeEnabled();
  });

  it("runs all gateways one at a time in priority order", async () => {
    const user = userEvent.setup();
    const calls: string[] = [];
    let inFlight = 0;
    let maxInFlight = 0;
    const pending = new Map<string, (response: Response) => void>();
    const byId: Record<string, GatewayConfiguration> = { a: alpha, b: beta, c: gamma };
    installFetchStub({
      initialConfigs: [gamma, beta, alpha],
      compatibility: (id) => {
        calls.push(id);
        inFlight += 1;
        maxInFlight = Math.max(maxInFlight, inFlight);
        return new Promise<Response>((resolve) => {
          pending.set(id, (response) => {
            inFlight -= 1;
            resolve(response);
          });
        });
      },
    });
    renderApp("/compatibility");

    const runAll = await screen.findByRole("button", { name: "Run all" });
    await user.click(runAll);
    expect(runAll).toBeDisabled();

    for (const id of ["a", "b", "c"]) {
      await waitFor(() => expect(pending.has(id)).toBe(true));
      expect(calls).toEqual(["a", "b", "c"].slice(0, calls.length));
      const verdict: ClaudeCodeVerdict = id === "b" ? "ready" : "unsupported";
      pending.get(id)!(jsonResponse(200, result(byId[id], verdict)));
    }

    await waitFor(() => expect(runAll).toBeEnabled());
    expect(calls).toEqual(["a", "b", "c"]);
    expect(maxInFlight).toBe(1);
    expect(within(await cardFor("Beta")).getByText("Works with Claude Code")).toBeInTheDocument();
    expect(within(await cardFor("Gamma")).getByText("Not compatible")).toBeInTheDocument();
  });

  it("keeps earlier results on other cards when running one card", async () => {
    const user = userEvent.setup();
    installFetchStub({
      initialConfigs: [alpha, beta],
      compatibility: { a: result(alpha, "unsupported"), b: result(beta, "ready") },
    });
    renderApp("/compatibility");

    await user.click(await screen.findByRole("button", { name: "Run all" }));
    const alphaCard = await cardFor("Alpha");
    await within(await cardFor("Beta")).findByText("Works with Claude Code");

    await user.click(within(alphaCard).getByRole("button", { name: "Run checks" }));
    await waitFor(() =>
      expect(within(alphaCard).getByRole("button", { name: "Run checks" })).toBeEnabled(),
    );
    expect(within(await cardFor("Beta")).getByText("Works with Claude Code")).toBeInTheDocument();
    expect(within(alphaCard).getByText("Not compatible")).toBeInTheDocument();
  });

  it("shows an empty state with a link to create a gateway", async () => {
    installFetchStub({ initialConfigs: [] });
    renderApp("/compatibility");

    expect(await screen.findByText("No gateways yet.")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Add a gateway" })).toHaveAttribute("href", "/gateways/new");
    expect(screen.queryByRole("button", { name: "Run all" })).not.toBeInTheDocument();
  });

  it("shows the error state with retry when the gateway list fails", async () => {
    const stub = installFetchStub({ initialConfigs: [alpha] });
    stub.fetchStub.mockImplementationOnce(async () => {
      throw new TypeError("Failed to fetch");
    });
    renderApp("/compatibility");

    const alert = await screen.findByRole("alert");
    expect(alert).toHaveTextContent("The gateway API is not reachable — is the API container up?");
    await userEvent.setup().click(within(alert).getByRole("button", { name: "Retry" }));
    expect(await cardFor("Alpha")).toBeInTheDocument();
  });
});
