import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";

import { ErrorBoundary } from "./ErrorBoundary";

describe("ErrorBoundary", () => {
  afterEach(() => {
    vi.restoreAllMocks();
  });

  it("renders a recoverable error state with the thrown message", () => {
    vi.spyOn(console, "error").mockImplementation(() => {});

    function Bomb(): never {
      throw new Error("page exploded");
    }

    render(
      <ErrorBoundary>
        <Bomb />
      </ErrorBoundary>,
    );

    expect(screen.getByRole("alert")).toHaveTextContent("page exploded");
    expect(screen.getByRole("button", { name: /retry/i })).toBeInTheDocument();
  });

  it("renders children again after retry", async () => {
    vi.spyOn(console, "error").mockImplementation(() => {});
    let shouldThrow = true;

    function Bomb() {
      if (shouldThrow) throw new Error("page exploded");
      return <p>page content</p>;
    }

    render(
      <ErrorBoundary>
        <Bomb />
      </ErrorBoundary>,
    );

    expect(screen.getByRole("alert")).toHaveTextContent("page exploded");

    shouldThrow = false;
    await userEvent.click(screen.getByRole("button", { name: /retry/i }));

    expect(screen.getByText("page content")).toBeInTheDocument();
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });
});
