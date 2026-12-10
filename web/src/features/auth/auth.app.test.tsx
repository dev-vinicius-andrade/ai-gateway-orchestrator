import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";

import {
  TEST_ADMIN,
  TEST_NEW_KEY,
  TEST_SETUP_CODE,
  installFetchStub,
  renderApp,
} from "../../testing/appHarness";

afterEach(() => {
  vi.unstubAllGlobals();
});

function locationOf(router: ReturnType<typeof renderApp>["router"]) {
  return router.state.location.pathname + router.state.location.search;
}

describe("auth gate", () => {
  it.each(["/", "/gateways", "/keys", "/history", "/login", "/no/such/page"])(
    "sends %s to /setup while setup is required",
    async (path) => {
      installFetchStub({ auth: { setupRequired: true } });
      const { router } = renderApp(path, { auth: "server" });

      expect(await screen.findByRole("heading", { name: "First-run setup" })).toBeInTheDocument();
      expect(router.state.location.pathname).toBe("/setup");
      expect(screen.queryByRole("navigation", { name: "Primary" })).not.toBeInTheDocument();
    },
  );

  it("sends an anonymous visitor to /login, remembering the path", async () => {
    installFetchStub({ auth: { loggedIn: false } });
    const { router } = renderApp("/history?entry=e-1", { auth: "server" });

    expect(await screen.findByRole("heading", { name: "Sign in" })).toBeInTheDocument();
    expect(locationOf(router)).toBe("/login?next=%2Fhistory%3Fentry%3De-1");
  });

  it("shows the app for a valid session", async () => {
    installFetchStub();
    renderApp("/", { auth: "server" });

    expect(await screen.findByRole("navigation", { name: "Primary" })).toBeInTheDocument();
    expect(screen.getByText(TEST_ADMIN.username)).toBeInTheDocument();
  });

  it("offers a retry when the session check cannot reach the API", async () => {
    const user = userEvent.setup();
    const stub = installFetchStub();
    stub.fetchStub.mockRejectedValueOnce(new TypeError("Failed to fetch"));
    renderApp("/", { auth: "server" });

    expect(await screen.findByRole("alert")).toHaveTextContent("The gateway API is not reachable");
    await user.click(screen.getByRole("button", { name: "Retry" }));

    expect(await screen.findByRole("navigation", { name: "Primary" })).toBeInTheDocument();
  });

  it("sends the admin to /login when a request answers 401 mid-session", async () => {
    const stub = installFetchStub({ initialConfigs: [] });
    stub.expireSession();
    const { router } = renderApp("/gateways");

    expect(await screen.findByRole("heading", { name: "Sign in" })).toBeInTheDocument();
    expect(locationOf(router)).toBe("/login?next=%2Fgateways");
  });
});

describe("login", () => {
  async function signIn(user: ReturnType<typeof userEvent.setup>, username: string, password: string) {
    await user.type(await screen.findByLabelText("Username"), username);
    await user.type(screen.getByLabelText("Password"), password);
    await user.click(screen.getByRole("button", { name: "Sign in" }));
  }

  it("uses the browser's credential hints", async () => {
    installFetchStub({ auth: { loggedIn: false } });
    renderApp("/login", { auth: "server" });

    expect(await screen.findByLabelText("Username")).toHaveAttribute("autocomplete", "username");
    expect(screen.getByLabelText("Password")).toHaveAttribute("autocomplete", "current-password");
  });

  it("asks for both fields and focuses the first missing one", async () => {
    const user = userEvent.setup();
    const stub = installFetchStub({ auth: { loggedIn: false } });
    renderApp("/login", { auth: "server" });

    await user.click(await screen.findByRole("button", { name: "Sign in" }));

    expect(screen.getByLabelText("Username")).toHaveFocus();
    expect(screen.getByLabelText("Username")).toHaveAccessibleDescription("Enter your username.");
    expect(screen.getByLabelText("Password")).toHaveAccessibleDescription("Enter your password.");
    expect(stub.requests("POST", "/api/auth/login")).toHaveLength(0);
  });

  it("shows the server's message for a wrong password", async () => {
    const user = userEvent.setup();
    installFetchStub({ auth: { loggedIn: false } });
    const { router } = renderApp("/login", { auth: "server" });

    await signIn(user, TEST_ADMIN.username, "wrong password!");

    expect(await screen.findByRole("alert")).toHaveTextContent("Wrong username or password.");
    expect(router.state.location.pathname).toBe("/login");
  });

  it("goes to next after signing in", async () => {
    const user = userEvent.setup();
    installFetchStub({ auth: { loggedIn: false }, initialConfigs: [] });
    const { router } = renderApp("/gateways", { auth: "server" });

    await signIn(user, TEST_ADMIN.username, TEST_ADMIN.password);

    expect(await screen.findByRole("navigation", { name: "Primary" })).toBeInTheDocument();
    expect(router.state.location.pathname).toBe("/gateways");
  });

  it.each(["https://evil.example/", "//evil.example/", "/\\evil.example"])(
    "ignores the off-site next %s",
    async (next) => {
      const user = userEvent.setup();
      installFetchStub({ auth: { loggedIn: false } });
      const { router } = renderApp(`/login?next=${encodeURIComponent(next)}`, { auth: "server" });

      await signIn(user, TEST_ADMIN.username, TEST_ADMIN.password);

      await waitFor(() => expect(locationOf(router)).toBe("/"));
    },
  );

  it("sends a signed-in admin away from /login", async () => {
    installFetchStub();
    const { router } = renderApp("/login?next=%2Fhistory");

    await waitFor(() => expect(router.state.location.pathname).toBe("/history"));
  });
});

describe("logout", () => {
  it("ends the session and shows the sign-in form without a next", async () => {
    const user = userEvent.setup();
    const stub = installFetchStub();
    const { router } = renderApp("/history");

    await user.click(screen.getByRole("button", { name: "Log out" }));

    expect(await screen.findByRole("heading", { name: "Sign in" })).toBeInTheDocument();
    expect(locationOf(router)).toBe("/login");
    expect(stub.requests("POST", "/api/auth/logout")).toHaveLength(1);
    expect(stub.auth.loggedIn).toBe(false);
  });
});

describe("setup", () => {
  async function fillSetup(
    user: ReturnType<typeof userEvent.setup>,
    { code = TEST_SETUP_CODE, password = "a-long-password", confirm = undefined as string | undefined } = {},
  ) {
    await user.type(await screen.findByLabelText("Setup code"), code);
    await user.type(screen.getByLabelText("Username"), "owner");
    await user.type(screen.getByLabelText("Password"), password);
    await user.type(screen.getByLabelText("Confirm password"), confirm ?? password);
    await user.click(screen.getByRole("button", { name: "Create admin" }));
  }

  it("explains where the code is and uses credential hints", async () => {
    installFetchStub({ auth: { setupRequired: true } });
    renderApp("/setup", { auth: "server" });

    const code = await screen.findByLabelText("Setup code");
    expect(code).toHaveAttribute("autocomplete", "one-time-code");
    expect(code).toHaveAccessibleDescription(/docker compose logs api/);
    expect(screen.getByLabelText("Username")).toHaveAttribute("autocomplete", "username");
    expect(screen.getByLabelText("Password")).toHaveAttribute("autocomplete", "new-password");
    expect(screen.getByLabelText("Confirm password")).toHaveAttribute("autocomplete", "new-password");
  });

  it("requires a 12-character password", async () => {
    const user = userEvent.setup();
    const stub = installFetchStub({ auth: { setupRequired: true } });
    renderApp("/setup", { auth: "server" });

    await fillSetup(user, { password: "short", confirm: "short" });

    const password = screen.getByLabelText("Password");
    expect(password).toHaveFocus();
    expect(password).toHaveAccessibleDescription("Password must be at least 12 characters.");
    expect(stub.requests("POST", "/api/setup")).toHaveLength(0);
  });

  it("requires the confirmation to match", async () => {
    const user = userEvent.setup();
    const stub = installFetchStub({ auth: { setupRequired: true } });
    renderApp("/setup", { auth: "server" });

    await fillSetup(user, { password: "a-long-password", confirm: "a-long-passw0rd" });

    const confirm = screen.getByLabelText("Confirm password");
    expect(confirm).toHaveFocus();
    expect(confirm).toHaveAccessibleDescription("Passwords do not match.");
    expect(stub.requests("POST", "/api/setup")).toHaveLength(0);
  });

  it("shows the server's message for a wrong code", async () => {
    const user = userEvent.setup();
    installFetchStub({ auth: { setupRequired: true } });
    renderApp("/setup", { auth: "server" });

    await fillSetup(user, { code: "WRONG-CODE-0000" });

    expect(await screen.findByRole("alert")).toHaveTextContent("The setup code is not valid.");
    expect(screen.getByRole("heading", { name: "First-run setup" })).toBeInTheDocument();
  });

  it("shows the first key once with snippets, copies it, then continues to the dashboard", async () => {
    const user = userEvent.setup();
    const stub = installFetchStub({ auth: { setupRequired: true }, initialConfigs: [] });
    const { router } = renderApp("/setup", { auth: "server" });

    await fillSetup(user, { code: "abcd efgh jklm" });

    expect(await screen.findByRole("heading", { name: "Your first API key" })).toHaveFocus();
    expect(stub.requests("POST", "/api/setup")[0].body).toEqual({
      setupCode: "abcd efgh jklm",
      username: "owner",
      password: "a-long-password",
    });
    expect(screen.getByText("This key is shown only once. Store it now.")).toBeInTheDocument();
    const keyField = screen.getByLabelText("API key");
    expect(keyField).toHaveValue(TEST_NEW_KEY);
    expect(keyField).toHaveAttribute("readonly");

    const origin = window.location.origin;
    expect(screen.getByLabelText("bash / zsh")).toHaveTextContent(
      `export ANTHROPIC_BASE_URL=${origin} export ANTHROPIC_API_KEY=${TEST_NEW_KEY}`,
    );
    expect(screen.getByLabelText("PowerShell")).toHaveTextContent(
      `$env:ANTHROPIC_BASE_URL = "${origin}" $env:ANTHROPIC_API_KEY = "${TEST_NEW_KEY}"`,
    );

    const copyKey = screen.getByRole("button", { name: "Copy API key" });
    await user.click(copyKey);
    expect(await navigator.clipboard.readText()).toBe(TEST_NEW_KEY);
    expect(copyKey).toHaveTextContent("Copied");

    await user.click(screen.getByRole("button", { name: "Copy PowerShell snippet" }));
    expect(await navigator.clipboard.readText()).toContain(`$env:ANTHROPIC_API_KEY = "${TEST_NEW_KEY}"`);

    await user.click(screen.getByRole("button", { name: "Continue to dashboard" }));
    expect(await screen.findByRole("navigation", { name: "Primary" })).toBeInTheDocument();
    expect(router.state.location.pathname).toBe("/");
    expect(within(screen.getByRole("banner")).getByText("owner")).toBeInTheDocument();
    expect(screen.queryByText(TEST_NEW_KEY)).not.toBeInTheDocument();
  });

  it("selects the key for a manual copy when the clipboard is unavailable", async () => {
    const user = userEvent.setup();
    installFetchStub({ auth: { setupRequired: true } });
    renderApp("/setup", { auth: "server" });
    await fillSetup(user);
    await screen.findByRole("heading", { name: "Your first API key" });
    vi.spyOn(navigator.clipboard, "writeText").mockRejectedValue(new Error("denied"));

    await user.click(screen.getByRole("button", { name: "Copy API key" }));

    expect(await screen.findByText("Selected. Press Ctrl+C to copy.")).toBeInTheDocument();
    const keyField = screen.getByLabelText<HTMLInputElement>("API key");
    expect(keyField).toHaveFocus();
    expect(keyField.selectionStart).toBe(0);
    expect(keyField.selectionEnd).toBe(TEST_NEW_KEY.length);
  });

  it("sends a finished install away from /setup", async () => {
    installFetchStub({ auth: { loggedIn: false } });
    const { router } = renderApp("/setup", { auth: "server" });

    await waitFor(() => expect(router.state.location.pathname).toBe("/login"));
  });
});
