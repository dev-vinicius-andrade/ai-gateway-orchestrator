import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";

import { installFetchStub, renderApp } from "./testing/appHarness";

afterEach(() => {
  vi.unstubAllGlobals();
});

describe("App", () => {
  it("shows the app title and primary navigation", () => {
    renderApp("/");

    expect(screen.getByText("AI Gateway Orchestrator")).toBeInTheDocument();
    expect(screen.getByRole("navigation", { name: "Primary" })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Dashboard" })).toHaveAttribute("href", "/");
    expect(screen.getByRole("link", { name: "Gateways" })).toHaveAttribute("href", "/gateways");
    expect(screen.getByRole("link", { name: "History" })).toHaveAttribute("href", "/history");
    expect(screen.getByRole("link", { name: "Playground" })).toHaveAttribute("href", "/playground");
    expect(screen.getByRole("link", { name: "Compatibility" })).toHaveAttribute("href", "/compatibility");
  });

  it("offers a skip link as the first focusable element, targeting the main region", async () => {
    const user = userEvent.setup();
    renderApp("/");

    await user.tab();

    const skip = screen.getByRole("link", { name: "Skip to content" });
    expect(skip).toHaveFocus();
    expect(skip).toHaveAttribute("href", "#main-content");
    expect(screen.getByRole("main")).toHaveAttribute("id", "main-content");
  });

  it("shows a not-found view inside the shell for an unknown address", async () => {
    const user = userEvent.setup();
    installFetchStub();
    const { router } = renderApp("/no/such/page");

    expect(screen.getByRole("navigation", { name: "Primary" })).toBeInTheDocument();
    const main = screen.getByRole("main");
    expect(main).toHaveTextContent("Page not found");
    expect(main).toHaveTextContent("This address does not match any page.");

    await user.click(screen.getByRole("button", { name: "Go to dashboard" }));
    expect(router.state.location.pathname).toBe("/");
    expect(screen.queryByText("Page not found")).not.toBeInTheDocument();
  });

  it("does not show the not-found view on a known page", () => {
    renderApp("/playground");

    expect(screen.queryByText("Page not found")).not.toBeInTheDocument();
  });

  it.each(["/", "/gateways", "/gateways/new", "/gateways/gw-1/edit", "/history", "/playground"])(
    "routes %s to a rendered page",
    (path) => {
      renderApp(path);

      expect(
        screen.getByRole("navigation", { name: "Primary" }),
      ).toBeInTheDocument();
    },
  );
});
