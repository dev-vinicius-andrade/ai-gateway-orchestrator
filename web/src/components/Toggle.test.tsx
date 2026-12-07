import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";

import { Toggle } from "./Toggle";

describe("Toggle", () => {
  it("renders as a checkbox associated with its label", () => {
    render(<Toggle checked onChange={vi.fn()} label="Ultra mode" />);

    expect(screen.getByRole("checkbox", { name: "Ultra mode" })).toBeChecked();
  });

  it("emits the new boolean value on change", async () => {
    const onChange = vi.fn();
    render(<Toggle checked={false} onChange={onChange} label="Ultra mode" />);

    await userEvent.click(screen.getByRole("checkbox"));

    expect(onChange).toHaveBeenCalledWith(true);
  });

  it("is disabled when disabled is set", () => {
    render(<Toggle checked={false} onChange={vi.fn()} label="Ultra mode" disabled />);

    expect(screen.getByRole("checkbox", { name: "Ultra mode" })).toBeDisabled();
  });
});
