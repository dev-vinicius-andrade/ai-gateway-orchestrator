import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useState } from "react";
import { describe, expect, it, vi } from "vitest";

import { ModelCombobox } from "./ModelCombobox";
import type { ModelOptionGroup } from "./modelOptions";

const groups: ModelOptionGroup[] = [
  {
    key: "credentials",
    label: "From these credentials",
    models: [
      { id: "model-a", name: "Model A", supportsUltraMode: true },
      { id: "model-b", name: "Model B", supportsUltraMode: false },
    ],
  },
  {
    key: "gateway-1",
    label: "ghost-cli (api-key)",
    models: [{ id: "claude-fable-5.2", name: "claude-fable-5.2", supportsUltraMode: true }],
  },
  { key: "gateway-2", label: "8token (api-key)", models: [], error: "API key gateway returned 401 (Unauthorized)" },
  {
    key: "built-in",
    label: "Built-in Claude models",
    models: [{ id: "claude-fable-5-2", name: "Claude Fable 5.2", supportsUltraMode: true }],
  },
];

interface HarnessProps {
  initial?: string;
  groupsOverride?: ModelOptionGroup[];
  loading?: boolean;
  notice?: string;
  onChange?: (value: string) => void;
}

function Harness({ initial = "", groupsOverride, loading, notice, onChange }: HarnessProps) {
  const [value, setValue] = useState(initial);
  return (
    <div>
      <label htmlFor="model">Model</label>
      <ModelCombobox
        id="model"
        value={value}
        onChange={(next) => {
          setValue(next);
          onChange?.(next);
        }}
        groups={groupsOverride ?? groups}
        loading={loading}
        notice={notice}
      />
      <button type="button">Elsewhere</button>
    </div>
  );
}

function renderCombobox(props: HarnessProps = {}) {
  const user = userEvent.setup();
  render(<Harness {...props} />);
  return { user, input: screen.getByRole("combobox", { name: "Model" }) };
}

function optionTexts(): string[] {
  return screen.getAllByRole("option").map((option) => option.querySelector(".model-combobox__id")?.textContent ?? "");
}

describe("ModelCombobox", () => {
  it("exposes the WAI-ARIA combobox attributes and starts closed", () => {
    const { input } = renderCombobox();

    expect(input).toHaveAttribute("aria-autocomplete", "list");
    expect(input).toHaveAttribute("aria-expanded", "false");
    expect(input).toHaveAttribute("aria-controls", "model-listbox");
    expect(document.getElementById("model-listbox")).toHaveAttribute("role", "listbox");
    expect(screen.queryByRole("listbox")).not.toBeInTheDocument();
  });

  it("opens on focus with labelled groups in the given order", async () => {
    const { user, input } = renderCombobox();

    await user.click(input);

    expect(input).toHaveAttribute("aria-expanded", "true");
    const listbox = screen.getByRole("listbox", { name: "Models" });
    const labels = within(listbox)
      .getAllByRole("group")
      .map((group) => group.getAttribute("aria-labelledby"))
      .map((id) => document.getElementById(id ?? "")?.textContent);
    expect(labels).toEqual([
      "From these credentials",
      "ghost-cli (api-key)",
      "8token (api-key)",
      "Built-in Claude models",
    ]);
    expect(optionTexts()).toEqual(["model-a", "model-b", "claude-fable-5.2", "claude-fable-5-2"]);
    const credentials = screen.getByRole("group", { name: "From these credentials" });
    expect(within(credentials).getAllByRole("option")).toHaveLength(2);
  });

  it("shows the id, the name when different and an ultra tag", async () => {
    const { user, input } = renderCombobox();
    await user.click(input);

    const option = screen.getByRole("option", { name: "model-a Model A ultra" });
    expect(within(option).getByText("model-a")).toHaveClass("model-combobox__id");
    expect(screen.getByRole("option", { name: "model-b Model B" })).toBeInTheDocument();
    // Same id and name: the name is not repeated.
    expect(screen.getByRole("option", { name: "claude-fable-5.2 ultra" })).toBeInTheDocument();
  });

  it("shows a group's listing error as a muted row", async () => {
    const { user, input } = renderCombobox();
    await user.click(input);

    const group = screen.getByRole("group", { name: "8token (api-key)" });
    expect(group).toHaveTextContent("Could not list models: API key gateway returned 401 (Unauthorized)");
    expect(within(group).queryByRole("option")).not.toBeInTheDocument();
  });

  it("opens with ArrowDown on the first option and moves the active option with the arrows", async () => {
    const { user, input } = renderCombobox();
    input.focus();
    await user.keyboard("{Escape}");
    expect(screen.queryByRole("listbox")).not.toBeInTheDocument();

    await user.keyboard("{ArrowDown}");
    const first = screen.getByRole("option", { name: /^model-a / });
    expect(input).toHaveAttribute("aria-activedescendant", first.id);
    expect(first).toHaveAttribute("aria-selected", "true");

    await user.keyboard("{ArrowDown}{ArrowDown}");
    const third = screen.getByRole("option", { name: /^claude-fable-5\.2 / });
    expect(input).toHaveAttribute("aria-activedescendant", third.id);
    expect(first).toHaveAttribute("aria-selected", "false");

    await user.keyboard("{ArrowUp}{ArrowUp}{ArrowUp}");
    const last = screen.getByRole("option", { name: /^claude-fable-5-2 / });
    expect(input).toHaveAttribute("aria-activedescendant", last.id);
  });

  it("selects the active option with Enter, fills the input and closes", async () => {
    const onChange = vi.fn();
    const { user, input } = renderCombobox({ onChange });
    await user.click(input);

    await user.keyboard("{ArrowDown}{ArrowDown}{Enter}");

    expect(input).toHaveValue("model-b");
    expect(onChange).toHaveBeenLastCalledWith("model-b");
    expect(input).toHaveAttribute("aria-expanded", "false");
    expect(input).not.toHaveAttribute("aria-activedescendant");
  });

  it("keeps the typed text when Enter is pressed with no active option", async () => {
    const { user, input } = renderCombobox();

    await user.type(input, "my-custom-model{Enter}");

    expect(input).toHaveValue("my-custom-model");
    expect(screen.queryByRole("listbox")).not.toBeInTheDocument();
  });

  it("filters case-insensitively on id and name and hides groups without a match", async () => {
    const { user, input } = renderCombobox();

    await user.type(input, "FABLE 5.2");
    expect(optionTexts()).toEqual(["claude-fable-5-2"]);
    expect(screen.getByRole("group", { name: "Built-in Claude models" })).toBeInTheDocument();
    expect(screen.queryByRole("group", { name: "From these credentials" })).not.toBeInTheDocument();
    expect(screen.queryByRole("group", { name: "8token (api-key)" })).not.toBeInTheDocument();

    await user.clear(input);
    await user.type(input, "fable-5");
    expect(optionTexts()).toEqual(["claude-fable-5.2", "claude-fable-5-2"]);
  });

  it("explains that an ID nothing matches will be used as typed", async () => {
    const { user, input } = renderCombobox();

    await user.type(input, "zzz-model");

    expect(screen.queryAllByRole("option")).toHaveLength(0);
    expect(screen.getByRole("listbox")).toHaveTextContent(
      "No match: “zzz-model” will be used as a custom model ID.",
    );
  });

  it("closes on Escape and on Tab, keeping the text", async () => {
    const { user, input } = renderCombobox();

    await user.type(input, "model");
    await user.keyboard("{Escape}");
    expect(input).toHaveValue("model");
    expect(input).toHaveAttribute("aria-expanded", "false");

    await user.keyboard("{ArrowDown}");
    expect(input).toHaveAttribute("aria-expanded", "true");
    await user.tab();
    expect(input).toHaveValue("model");
    expect(screen.queryByRole("listbox")).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Elsewhere" })).toHaveFocus();
  });

  it("selects an option with a mouse click", async () => {
    const { user, input } = renderCombobox();
    await user.click(input);

    await user.click(screen.getByRole("option", { name: /^claude-fable-5-2 / }));

    expect(input).toHaveValue("claude-fable-5-2");
    expect(input).toHaveFocus();
    expect(screen.queryByRole("listbox")).not.toBeInTheDocument();
  });

  it("shows every option again when reopened after a selection", async () => {
    const { user, input } = renderCombobox({ initial: "model-a" });
    await user.click(input);

    expect(optionTexts()).toHaveLength(4);
  });

  it("closes on a click outside", async () => {
    const { user, input } = renderCombobox();
    await user.click(input);
    expect(screen.getByRole("listbox")).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Elsewhere" }));

    expect(screen.queryByRole("listbox")).not.toBeInTheDocument();
  });

  it("shows a loading row while lists load and still accepts typing", async () => {
    const { user, input } = renderCombobox({ groupsOverride: [], loading: true });

    await user.type(input, "claude-x");

    expect(input).toHaveValue("claude-x");
    expect(screen.getByRole("listbox")).toHaveTextContent("Loading models…");
    expect(screen.getByRole("listbox")).not.toHaveTextContent("No match");
  });

  it("shows a notice row that belongs to no group", async () => {
    const { user, input } = renderCombobox({ groupsOverride: [], notice: "Could not list models: offline" });
    await user.click(input);

    expect(screen.getByRole("listbox")).toHaveTextContent("Could not list models: offline");
  });

  it("stays collapsed when there is nothing to suggest", async () => {
    const { user, input } = renderCombobox({ groupsOverride: [] });
    await user.click(input);

    expect(input).toHaveAttribute("aria-expanded", "false");
    expect(screen.queryByRole("listbox")).not.toBeInTheDocument();
  });
});
