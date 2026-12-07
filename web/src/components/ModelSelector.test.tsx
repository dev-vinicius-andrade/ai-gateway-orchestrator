import { useState } from "react";

import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";

import type { ModelInfo } from "../api/types";
import { ModelSelector } from "./ModelSelector";

const listModelsMock = vi.hoisted(() => vi.fn());

vi.mock("../api/client", () => ({
  apiClient: { listModels: listModelsMock },
}));

const models: ModelInfo[] = [
  { id: "model-a", name: "Model A", supportsUltraMode: true },
  { id: "model-b", name: "Model B", supportsUltraMode: false },
];

const noop = (): void => {};

beforeEach(() => {
  listModelsMock.mockReset();
  listModelsMock.mockResolvedValue(models);
});

describe("ModelSelector", () => {
  it("renders a select with the fetched models", async () => {
    render(<ModelSelector providerType="anthropic-subscription" value="" onChange={noop} />);

    await waitFor(() => expect(screen.getByRole("combobox")).toBeInTheDocument());
    expect(screen.getByRole("option", { name: "Model A" })).toHaveValue("model-a");
    expect(screen.getByRole("option", { name: "Model B" })).toHaveValue("model-b");
  });

  it("falls back to a manual text input when the fetch fails", async () => {
    listModelsMock.mockRejectedValue(new Error("down"));
    render(<ModelSelector providerType="api-key" value="" onChange={noop} />);

    await waitFor(() => expect(screen.getByRole("textbox")).toBeInTheDocument());
    expect(screen.queryByRole("combobox")).not.toBeInTheDocument();
  });

  it("falls back to manual entry when the provider exposes no models", async () => {
    listModelsMock.mockResolvedValue([]);
    render(<ModelSelector providerType="api-key" value="" onChange={noop} />);

    await waitFor(() => expect(screen.getByRole("textbox")).toBeInTheDocument());
  });

  it("manual entry reports typed values", async () => {
    const user = userEvent.setup();
    const onChange = vi.fn();
    listModelsMock.mockRejectedValue(new Error("down"));

    function Harness() {
      const [value, setValue] = useState("");
      return (
        <ModelSelector
          providerType="api-key"
          value={value}
          onChange={(v) => {
            onChange(v);
            setValue(v);
          }}
        />
      );
    }
    render(<Harness />);

    const input = await screen.findByRole("textbox");
    await user.type(input, "claude-fable-5-2");

    expect(onChange).toHaveBeenLastCalledWith("claude-fable-5-2");
    expect(input).toHaveValue("claude-fable-5-2");
  });

  it("keeps the stored model selectable even when it is not in the fetched list", async () => {
    render(
      <ModelSelector
        providerType="anthropic-subscription"
        value="legacy-model"
        onChange={noop}
      />,
    );

    await waitFor(() => expect(screen.getByRole("combobox")).toBeInTheDocument());
    expect(screen.getByRole("option", { name: "legacy-model" })).toBeInTheDocument();
  });

  it("re-fetches models when the provider type changes", async () => {
    listModelsMock.mockResolvedValueOnce(models).mockResolvedValueOnce([]);
    const { rerender } = render(
      <ModelSelector providerType="anthropic-subscription" value="" onChange={noop} />,
    );

    await waitFor(() => expect(screen.getByRole("combobox")).toBeInTheDocument());

    rerender(<ModelSelector providerType="api-key" value="" onChange={noop} />);

    await waitFor(() => expect(screen.getByRole("textbox")).toBeInTheDocument());
    expect(listModelsMock).toHaveBeenNthCalledWith(2, "api-key");
  });
});
