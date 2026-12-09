import { render, screen } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { describe, expect, it } from "vitest";

import { App } from "./App";

function renderApp(initialPath: string) {
  return render(
    <MemoryRouter initialEntries={[initialPath]}>
      <App />
    </MemoryRouter>,
  );
}

describe("App", () => {
  it("shows the app title and primary navigation", () => {
    renderApp("/");

    expect(screen.getByText("AI Gateway Orchestrator")).toBeInTheDocument();
    expect(screen.getByRole("navigation", { name: "Primary" })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Dashboard" })).toHaveAttribute("href", "/");
    expect(screen.getByRole("link", { name: "Gateways" })).toHaveAttribute("href", "/gateways");
    expect(screen.getByRole("link", { name: "History" })).toHaveAttribute("href", "/history");
    expect(screen.getByRole("link", { name: "Playground" })).toHaveAttribute("href", "/playground");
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
