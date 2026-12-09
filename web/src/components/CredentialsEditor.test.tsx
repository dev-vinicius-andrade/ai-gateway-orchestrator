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

    await user.click(screen.getByRole("button", { name: "Remove credential row 1" }));
    expect(screen.getAllByLabelText("Key")).toHaveLength(1);
  });

  it("removing the last row leaves one empty row and an empty object", async () => {
    const user = userEvent.setup();
    const onChange = vi.fn();
    render(<CredentialsEditor value={{}} onChange={onChange} />);

    await user.click(screen.getByRole("button", { name: "Remove credential row 1" }));

    expect(screen.getAllByLabelText("Key")).toHaveLength(1);
    expect(onChange).toHaveBeenLastCalledWith({});
  });

  it("flags only the later rows that repeat a trimmed key and reports their count", async () => {
    const user = userEvent.setup();
    const onDuplicateCountChange = vi.fn();
    render(
      <CredentialsEditor
        value={{}}
        onChange={() => {}}
        onDuplicateCountChange={onDuplicateCountChange}
      />,
    );

    await user.click(screen.getByRole("button", { name: "Add credential" }));
    await user.click(screen.getByRole("button", { name: "Add credential" }));
    const keys = screen.getAllByLabelText("Key");
    const values = screen.getAllByLabelText("Value");
    await user.type(keys[0], "apiKey");
    await user.type(values[0], "one");
    await user.type(keys[1], "  apiKey ");
    await user.type(values[1], "two");
    await user.type(keys[2], "apikey");
    await user.type(values[2], "three");

    expect(keys[0]).not.toHaveAttribute("aria-invalid");
    expect(keys[1]).toHaveAttribute("aria-invalid", "true");
    // Matching is exact: a different case is a different key.
    expect(keys[2]).not.toHaveAttribute("aria-invalid");
    expect(onDuplicateCountChange).toHaveBeenLastCalledWith(1);

    await user.clear(keys[1]);
    await user.type(keys[1], "orgId");
    expect(keys[1]).not.toHaveAttribute("aria-invalid");
    expect(onDuplicateCountChange).toHaveBeenLastCalledWith(0);
  });

  it("masks credential values", () => {
    render(<CredentialsEditor value={{}} onChange={() => {}} />);

    expect(screen.getByLabelText("Value")).toHaveAttribute("type", "password");
  });
});
