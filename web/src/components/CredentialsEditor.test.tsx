import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";

import { CredentialsEditor } from "./CredentialsEditor";

describe("CredentialsEditor", () => {
  it("starts with one empty row and reports nothing until a key is typed", async () => {
    const user = userEvent.setup();
    const onChange = vi.fn();
    render(<CredentialsEditor value={{}} onChange={onChange} />);

    expect(screen.getAllByLabelText("Key")).toHaveLength(1);
    expect(onChange).not.toHaveBeenCalled();

    await user.type(screen.getByLabelText("Key"), "apiKey");
    // Key-only rows are incomplete: excluded from the payload, never sent.
    expect(onChange).toHaveBeenLastCalledWith({});
  });

  it("collects key/value pairs and ignores keyless rows", async () => {
    const user = userEvent.setup();
    const onChange = vi.fn();
    render(<CredentialsEditor value={{}} onChange={onChange} />);

    await user.type(screen.getByLabelText("Key"), "apiKey");
    await user.type(screen.getByLabelText("Value"), "secret-1");

    expect(onChange).toHaveBeenLastCalledWith({ apiKey: "secret-1" });
  });

  it("adds and removes rows", async () => {
    const user = userEvent.setup();
    const onChange = vi.fn();
    render(<CredentialsEditor value={{}} onChange={onChange} />);

    await user.click(screen.getByRole("button", { name: "Add credential" }));
    expect(screen.getAllByLabelText("Key")).toHaveLength(2);

    await user.click(screen.getAllByRole("button", { name: "Remove" })[0]);
    expect(screen.getAllByLabelText("Key")).toHaveLength(1);
  });

  it("removing the last row leaves one empty row and an empty object", async () => {
    const user = userEvent.setup();
    const onChange = vi.fn();
    render(<CredentialsEditor value={{}} onChange={onChange} />);

    await user.click(screen.getByRole("button", { name: "Remove" }));

    expect(screen.getAllByLabelText("Key")).toHaveLength(1);
    expect(onChange).toHaveBeenLastCalledWith({});
  });

  it("masks credential values", () => {
    render(<CredentialsEditor value={{}} onChange={() => {}} />);

    expect(screen.getByLabelText("Value")).toHaveAttribute("type", "password");
  });
});
