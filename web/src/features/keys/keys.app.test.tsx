import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";

import type { ApiKey } from "../../api/types";
import { TEST_ADMIN, TEST_NEW_KEY, installFetchStub, renderApp } from "../../testing/appHarness";

afterEach(() => {
  vi.unstubAllGlobals();
});

const ACTIVE: ApiKey = {
  id: "key-a",
  name: "Claude Code",
  prefix: "Q1w2E3r4",
  createdAt: "2026-12-01T10:00:00Z",
  lastUsedAt: "2026-12-08T09:30:00Z",
  revokedAt: null,
};

const UNUSED: ApiKey = {
  id: "key-b",
  name: "CI runner",
  prefix: "Zz99Yy88",
  createdAt: "2026-12-02T10:00:00Z",
  lastUsedAt: null,
  revokedAt: null,
};

const REVOKED: ApiKey = {
  id: "key-c",
  name: "Old laptop",
  prefix: "Oo11Pp22",
  createdAt: "2026-11-01T10:00:00Z",
  lastUsedAt: "2026-11-02T10:00:00Z",
  revokedAt: "2026-11-20T10:00:00Z",
};

function row(name: string) {
  return screen.getByRole("rowheader", { name }).closest("tr") as HTMLTableRowElement;
}

describe("Keys page", () => {
  it("is in the primary navigation", async () => {
    installFetchStub();
    renderApp("/");

    expect(screen.getByRole("link", { name: "Keys" })).toHaveAttribute("href", "/keys");
  });

  it("lists keys by masked prefix, last use and status", async () => {
    installFetchStub({ auth: { apiKeys: [UNUSED, ACTIVE, REVOKED] } });
    renderApp("/keys");

    await screen.findByRole("table", { name: "API keys" });

    expect(within(row("Claude Code")).getByText("aigw_Q1w2E3r4…")).toBeInTheDocument();
    expect(within(row("Claude Code")).getByText("Active")).toBeInTheDocument();
    expect(within(row("CI runner")).getByText("Never")).toBeInTheDocument();
    expect(within(row("Old laptop")).getByText("Revoked")).toBeInTheDocument();
    expect(within(row("Old laptop")).queryByRole("button", { name: /Revoke/ })).not.toBeInTheDocument();
    expect(within(row("CI runner")).getByRole("button", { name: "Revoke CI runner" })).toBeInTheDocument();
  });

  it("never shows a full key in the list", async () => {
    const secretLookalike = { ...ACTIVE, key: "aigw_FULLSECRETshouldneverrender" } as ApiKey;
    installFetchStub({ auth: { apiKeys: [secretLookalike] } });
    renderApp("/keys");

    await screen.findByRole("table", { name: "API keys" });

    expect(screen.queryByText(/FULLSECRET/)).not.toBeInTheDocument();
    expect(screen.queryByDisplayValue(/FULLSECRET/)).not.toBeInTheDocument();
  });

  it("explains an empty list", async () => {
    installFetchStub();
    renderApp("/keys");

    expect(await screen.findByText("No API keys yet.")).toBeInTheDocument();
  });

  it("warns while the legacy GATEWAY_API_KEY is configured", async () => {
    installFetchStub({ auth: { legacyApiKeyConfigured: true } });
    renderApp("/keys");

    expect(
      await screen.findByText(
        "GATEWAY_API_KEY is still set on the server. It works as an API key until you remove it from the environment.",
      ),
    ).toBeInTheDocument();
  });

  it("does not warn without a legacy key", async () => {
    installFetchStub();
    renderApp("/keys");

    await screen.findByText("No API keys yet.");
    expect(screen.queryByText(/GATEWAY_API_KEY is still set/)).not.toBeInTheDocument();
  });

  it("validates the name before creating", async () => {
    const user = userEvent.setup();
    const stub = installFetchStub();
    renderApp("/keys");

    await user.click(await screen.findByRole("button", { name: "Create key" }));

    const name = screen.getByLabelText("Key name");
    expect(name).toHaveFocus();
    expect(name).toHaveAccessibleDescription("Enter a name.");
    expect(stub.requests("POST", "/api/api-keys")).toHaveLength(0);
  });

  it("creates a key, reveals it once and lists it masked after Done", async () => {
    const user = userEvent.setup();
    const stub = installFetchStub();
    renderApp("/keys");

    await user.type(await screen.findByLabelText("Key name"), "  Build server ");
    await user.click(screen.getByRole("button", { name: "Create key" }));

    expect(await screen.findByRole("heading", { name: "New key: Build server" })).toHaveFocus();
    expect(stub.requests("POST", "/api/api-keys")[0].body).toEqual({ name: "Build server" });
    expect(screen.getByLabelText("API key")).toHaveValue(TEST_NEW_KEY);
    expect(screen.getByText("This key is shown only once. Store it now.")).toBeInTheDocument();
    expect(screen.getByLabelText("bash / zsh")).toHaveTextContent(`ANTHROPIC_API_KEY=${TEST_NEW_KEY}`);
    expect(await screen.findByRole("rowheader", { name: "Build server" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Create key" })).not.toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "I have stored the key" }));

    expect(screen.queryByLabelText("API key")).not.toBeInTheDocument();
    expect(screen.queryByDisplayValue(TEST_NEW_KEY)).not.toBeInTheDocument();
    expect(screen.queryByText(new RegExp(TEST_NEW_KEY))).not.toBeInTheDocument();
    expect(within(row("Build server")).getByText(`aigw_${TEST_NEW_KEY.slice(5, 13)}…`)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Create key" })).toBeInTheDocument();
  });

  it("rejects a name longer than 100 characters", async () => {
    const user = userEvent.setup();
    installFetchStub();
    renderApp("/keys");

    await user.click(await screen.findByLabelText("Key name"));
    await user.paste("x".repeat(101));
    await user.click(screen.getByRole("button", { name: "Create key" }));
    expect(screen.getByLabelText("Key name")).toHaveAccessibleDescription("Use at most 100 characters.");
  });

  it("revokes only after confirming", async () => {
    const user = userEvent.setup();
    const stub = installFetchStub({ auth: { apiKeys: [UNUSED] } });
    renderApp("/keys");

    await user.click(await screen.findByRole("button", { name: "Revoke CI runner" }));
    const dialog = screen.getByRole("dialog", { name: "Revoke CI runner?" });
    await user.click(within(dialog).getByRole("button", { name: "Cancel" }));

    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(stub.requests("DELETE", "/api/api-keys")).toHaveLength(0);

    await user.click(screen.getByRole("button", { name: "Revoke CI runner" }));
    await user.click(within(screen.getByRole("dialog")).getByRole("button", { name: "Revoke key" }));

    expect(await screen.findByText("Revoked CI runner.")).toBeInTheDocument();
    expect(stub.requests("DELETE", "/api/api-keys/key-b")).toHaveLength(1);
    await waitFor(() => expect(within(row("CI runner")).getByText("Revoked")).toBeInTheDocument());
    expect(within(row("CI runner")).queryByRole("button", { name: /Revoke/ })).not.toBeInTheDocument();
  });

  it("explains a failed revoke", async () => {
    const user = userEvent.setup();
    const stub = installFetchStub({ auth: { apiKeys: [UNUSED] } });
    renderApp("/keys");

    await user.click(await screen.findByRole("button", { name: "Revoke CI runner" }));
    stub.fetchStub.mockRejectedValueOnce(new TypeError("Failed to fetch"));
    await user.click(within(screen.getByRole("dialog")).getByRole("button", { name: "Revoke key" }));

    expect(await screen.findByText(/Could not revoke the key: The gateway API is not reachable/)).toBeInTheDocument();
  });
});

describe("change password", () => {
  async function fill(
    user: ReturnType<typeof userEvent.setup>,
    current: string,
    next: string,
    confirm = next,
  ) {
    await user.type(await screen.findByLabelText("Current password"), current);
    await user.type(screen.getByLabelText("New password"), next);
    await user.type(screen.getByLabelText("Confirm new password"), confirm);
    await user.click(screen.getByRole("button", { name: "Change password" }));
  }

  it("uses password manager hints", async () => {
    installFetchStub();
    renderApp("/keys");

    expect(await screen.findByLabelText("Current password")).toHaveAttribute("autocomplete", "current-password");
    expect(screen.getByLabelText("New password")).toHaveAttribute("autocomplete", "new-password");
    expect(screen.getByLabelText("Confirm new password")).toHaveAttribute("autocomplete", "new-password");
  });

  it("checks length and confirmation before sending", async () => {
    const user = userEvent.setup();
    const stub = installFetchStub();
    renderApp("/keys");

    await fill(user, TEST_ADMIN.password, "short");

    expect(screen.getByLabelText("New password")).toHaveFocus();
    expect(screen.getByLabelText("New password")).toHaveAccessibleDescription("Password must be at least 12 characters.");
    expect(screen.getByLabelText("Confirm new password")).not.toHaveAccessibleDescription("Passwords do not match.");
    expect(stub.requests("PUT", "/api/auth/password")).toHaveLength(0);
  });

  it("flags a mismatched confirmation", async () => {
    const user = userEvent.setup();
    installFetchStub();
    renderApp("/keys");

    await fill(user, TEST_ADMIN.password, "a-new-long-password", "a-new-long-passw0rd");

    expect(screen.getByLabelText("Confirm new password")).toHaveFocus();
    expect(screen.getByLabelText("Confirm new password")).toHaveAccessibleDescription("Passwords do not match.");
  });

  it("shows the server's message for a wrong current password", async () => {
    const user = userEvent.setup();
    installFetchStub();
    renderApp("/keys");

    await fill(user, "not-the-password", "a-new-long-password");

    expect(await screen.findByRole("alert")).toHaveTextContent("The current password is wrong.");
  });

  it("changes the password and clears the form", async () => {
    const user = userEvent.setup();
    const stub = installFetchStub();
    renderApp("/keys");

    await fill(user, TEST_ADMIN.password, "a-new-long-password");

    expect(await screen.findByText("Password changed.")).toBeInTheDocument();
    expect(stub.requests("PUT", "/api/auth/password")[0].body).toEqual({
      currentPassword: TEST_ADMIN.password,
      newPassword: "a-new-long-password",
    });
    expect(stub.auth.password).toBe("a-new-long-password");
    expect(screen.getByLabelText("Current password")).toHaveValue("");
    expect(screen.getByLabelText("New password")).toHaveValue("");
  });
});
