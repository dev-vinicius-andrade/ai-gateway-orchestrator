import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";

import { EmptyState } from "./EmptyState";
import { ErrorState } from "./ErrorState";
import { Spinner } from "./Spinner";
import { ApiError } from "../api/client";

describe("EmptyState", () => {
  it("renders title and description", () => {
    render(<EmptyState title="No gateways yet" description="Add your first gateway." />);

    expect(screen.getByText("No gateways yet")).toBeInTheDocument();
    expect(screen.getByText("Add your first gateway.")).toBeInTheDocument();
  });

  it("renders the action button and calls onClick", async () => {
    const onClick = vi.fn();
    render(
      <EmptyState
        title="No gateways yet"
        description="Add your first gateway."
        action={{ label: "Add gateway", onClick }}
      />,
    );

    await userEvent.click(screen.getByRole("button", { name: "Add gateway" }));

    expect(onClick).toHaveBeenCalledOnce();
  });
});

describe("ErrorState", () => {
  it("shows the error message", () => {
    render(<ErrorState error={new Error("Network unreachable")} />);

    expect(screen.getByRole("alert")).toHaveTextContent("Network unreachable");
  });

  it("shows the ApiError message and calls onRetry", async () => {
    const onRetry = vi.fn();
    const error = new ApiError(503, { title: "Service Unavailable", detail: "Backend down" });
    render(<ErrorState error={error} onRetry={onRetry} />);

    expect(screen.getByRole("alert")).toHaveTextContent("Backend down");
    await userEvent.click(screen.getByRole("button", { name: /retry/i }));

    expect(onRetry).toHaveBeenCalledOnce();
  });

  it("renders no retry button without onRetry", () => {
    render(<ErrorState error={new Error("boom")} />);

    expect(screen.queryByRole("button")).not.toBeInTheDocument();
  });
});

describe("Spinner", () => {
  it("announces a default status", () => {
    render(<Spinner />);

    expect(screen.getByRole("status")).toHaveTextContent("Loading");
  });

  it("uses the provided label", () => {
    render(<Spinner label="Fetching gateways" />);

    expect(screen.getByRole("status")).toHaveTextContent("Fetching gateways");
  });
});