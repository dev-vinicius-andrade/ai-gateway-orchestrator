import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";

import { installFetchStub, renderApp, type StubOptions } from "../../testing/appHarness";

afterEach(() => {
  vi.unstubAllGlobals();
});

function setup(options: StubOptions = {}) {
  const stub = installFetchStub(options);
  const user = userEvent.setup();
  renderApp("/playground");
  return { stub, user };
}

function messageBox(): HTMLElement {
  return screen.getByLabelText("Message");
}

function sendButton(): HTMLElement {
  return screen.getByRole("button", { name: /^Send/ });
}

describe("Playground navigation", () => {
  it("routes the Playground nav link, placed after History, to the page", async () => {
    installFetchStub();
    const user = userEvent.setup();
    renderApp("/");

    const nav = screen.getByRole("navigation", { name: "Primary" });
    const labels = within(nav).getAllByRole("link").map((link) => link.textContent);
    expect(labels.indexOf("Playground")).toBe(labels.indexOf("History") + 1);

    await user.click(within(nav).getByRole("link", { name: "Playground" }));
    expect(screen.getByRole("heading", { level: 1, name: "Playground" })).toBeInTheDocument();
    expect(within(nav).getByRole("link", { name: "Playground" })).toHaveClass("active");
  });
});

describe("Playground form", () => {
  it("ties labels to the inputs and sizes the textareas", () => {
    setup();

    expect(screen.getByLabelText("System prompt")).toHaveAttribute("rows", "3");
    expect(messageBox()).toHaveAttribute("rows", "6");
  });

  it("blocks an empty or whitespace-only message with a field error and no request", async () => {
    const { stub, user } = setup();

    await user.click(sendButton());
    expect(screen.getByRole("alert")).toHaveTextContent("Message is required.");

    await user.type(messageBox(), "   ");
    await user.click(sendButton());
    expect(screen.getByRole("alert")).toHaveTextContent("Message is required.");
    expect(messageBox()).toHaveAttribute("aria-invalid", "true");
    expect(stub.requests("POST", "/api/prompts")).toHaveLength(0);
  });

  it("clears the field error once the message is edited", async () => {
    const { user } = setup();

    await user.click(sendButton());
    await user.type(messageBox(), "hi");
    expect(screen.queryByText("Message is required.")).not.toBeInTheDocument();
  });

  it("sends only the user message when the system prompt is empty", async () => {
    const { stub, user } = setup();

    await user.type(messageBox(), "ping");
    await user.click(sendButton());

    await screen.findByText("pong");
    expect(stub.requests("POST", "/api/prompts").map((entry) => entry.body)).toEqual([
      { messages: [{ role: "user", content: "ping" }] },
    ]);
  });

  it("sends the system prompt first, then the user message", async () => {
    const { stub, user } = setup();

    await user.type(screen.getByLabelText("System prompt"), "Be terse.");
    await user.type(messageBox(), "ping");
    await user.click(sendButton());

    await screen.findByText("pong");
    expect(stub.requests("POST", "/api/prompts")[0].body).toEqual({
      messages: [
        { role: "system", content: "Be terse." },
        { role: "user", content: "ping" },
      ],
    });
  });

  it("submits with Ctrl+Enter and Cmd+Enter from the message", async () => {
    const { stub, user } = setup();

    await user.type(messageBox(), "ping");
    await user.keyboard("{Control>}{Enter}{/Control}");
    await screen.findByText("pong");

    await user.keyboard("{Meta>}{Enter}{/Meta}");
    await waitFor(() => expect(stub.requests("POST", "/api/prompts")).toHaveLength(2));
    expect(messageBox()).toHaveValue("ping");
  });

  it("disables Send while in flight, ignores repeat submits and clears the previous result", async () => {
    const { stub, user } = setup();

    await user.type(messageBox(), "ping");
    await user.click(sendButton());
    await screen.findByText("pong");

    stub.hangNextRequest();
    await user.click(sendButton());
    expect(sendButton()).toBeDisabled();
    expect(sendButton()).toHaveTextContent("Sending…");
    expect(screen.queryByText("pong")).not.toBeInTheDocument();

    await user.click(messageBox());
    await user.keyboard("{Control>}{Enter}{/Control}");
    expect(stub.requests("POST", "/api/prompts")).toHaveLength(2);
  });
});

describe("Playground result", () => {
  it("renders the response as plain text with newlines kept and the meta line", async () => {
    const { user } = setup({
      promptResponse: {
        content: "line one\nline two <b>not bold</b>",
        modelUsed: "gpt-x",
        tokensUsed: 42,
      },
    });

    await user.type(messageBox(), "ping");
    await user.click(sendButton());

    const response = await screen.findByText(/line one/);
    expect(response.textContent).toBe("line one\nline two <b>not bold</b>");
    expect(response).toHaveClass("playground-result__content");
    expect(response.querySelector("b")).toBeNull();
    expect(screen.getByText("gpt-x · 42 tokens")).toHaveClass("playground-result__meta");
    expect(response.closest("[aria-live='polite']")).not.toBeNull();
  });

  it("shows the 503 detail with a link to add a gateway", async () => {
    const { user } = setup({
      promptStatus: 503,
      promptProblem: { status: 503, title: "No gateways", detail: "No gateways are configured." },
    });

    await user.type(messageBox(), "ping");
    await user.click(sendButton());

    expect(await screen.findByRole("alert")).toHaveTextContent("No gateways are configured.");
    expect(screen.getByRole("link", { name: "Add a gateway" })).toHaveAttribute(
      "href",
      "/gateways/new",
    );
    expect(screen.queryByRole("link", { name: "See what failed" })).not.toBeInTheDocument();
  });

  it("shows the 502 detail with a link to the routing history", async () => {
    const { user } = setup({
      promptStatus: 502,
      promptProblem: { status: 502, title: "Bad Gateway", detail: "All gateways failed." },
    });

    await user.type(messageBox(), "ping");
    await user.click(sendButton());

    expect(await screen.findByRole("alert")).toHaveTextContent("All gateways failed.");
    expect(screen.getByRole("link", { name: "See what failed" })).toHaveAttribute(
      "href",
      "/history",
    );
    expect(screen.queryByRole("link", { name: "Add a gateway" })).not.toBeInTheDocument();
  });

  it("shows the 400 detail without a follow-up link", async () => {
    const { user } = setup({
      promptStatus: 400,
      promptProblem: { status: 400, title: "Invalid prompt", detail: "The last message must be from the user." },
    });

    await user.type(messageBox(), "ping");
    await user.click(sendButton());

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "The last message must be from the user.",
    );
    expect(screen.queryByRole("link", { name: "Add a gateway" })).not.toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "See what failed" })).not.toBeInTheDocument();
    expect(sendButton()).toBeEnabled();
  });

  it("explains a network failure and lets the owner send again", async () => {
    const { stub, user } = setup({ rejectPrompt: true });

    await user.type(messageBox(), "ping");
    await user.click(sendButton());

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "The gateway API is not reachable — is the API container up?",
    );
    expect(sendButton()).toBeEnabled();
    await user.click(sendButton());
    await waitFor(() => expect(stub.requests("POST", "/api/prompts")).toHaveLength(2));
  });

  it("follows the 502 link to the history page", async () => {
    const { user } = setup({
      promptStatus: 502,
      promptProblem: { status: 502, detail: "All gateways failed." },
    });

    await user.type(messageBox(), "ping");
    await user.click(sendButton());
    await user.click(await screen.findByRole("link", { name: "See what failed" }));

    expect(await screen.findByRole("heading", { level: 1, name: "History" })).toBeInTheDocument();
  });
});
