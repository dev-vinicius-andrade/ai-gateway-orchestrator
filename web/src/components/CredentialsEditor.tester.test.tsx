import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";

import { CredentialsEditor } from "./CredentialsEditor";

describe("CredentialsEditor tester", () => {
  it("BUG: duplicate keys collapse silently, last value wins", async () => {
    const user = userEvent.setup();
    const onChange = vi.fn();
    render(<CredentialsEditor value={{}} onChange={onChange} />);

    await user.type(screen.getByLabelText("Key"), "apiKey");
    await user.type(screen.getByLabelText("Value"), "first");
    await user.click(screen.getByRole("button", { name: "Add credential" }));
    await user.type(screen.getAllByLabelText("Key")[1], "apiKey");
    await user.type(screen.getAllByLabelText("Value")[1], "second");

    expect(onChange).toHaveBeenLastCalledWith({ apiKey: "second" });
    expect(screen.getAllByLabelText("Key")).toHaveLength(2);
  });

  it("passes unicode / markup values through unchanged", async () => {
    const user = userEvent.setup();
    const onChange = vi.fn();
    render(<CredentialsEditor value={{}} onChange={onChange} />);

    await user.type(screen.getByLabelText("Key"), "emoji");
    await user.type(screen.getByLabelText("Value"), "<img src=x onerror=alert(1)> 🤖");

    expect(onChange).toHaveBeenLastCalledWith({ emoji: "<img src=x onerror=alert(1)> 🤖" });
  });

  it("values are masked with type=password and rows are keyboard-operable", async () => {
    const user = userEvent.setup();
    render(<CredentialsEditor value={{}} onChange={() => {}} />);

    expect(screen.getByLabelText("Value")).toHaveAttribute("type", "password");
    await user.tab();
    expect(screen.getByLabelText("Key")).toHaveFocus();
    await user.tab();
    expect(screen.getByLabelText("Value")).toHaveFocus();
    await user.tab();
    expect(screen.getByRole("button", { name: "Remove credential row 1" })).toHaveFocus();
  });
});
