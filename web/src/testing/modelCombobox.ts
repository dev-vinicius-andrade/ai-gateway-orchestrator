import { screen, waitFor, within } from "@testing-library/react";
import type { UserEvent } from "@testing-library/user-event";

/** The gateway form's Model combobox input. */
export function modelCombobox(): HTMLElement {
  return screen.getByRole("combobox", { name: "Model" });
}

/**
 * Model options whose id or name is exactly `text`. Closed popups count too,
 * so a test can wait for a list to load without opening it.
 */
export function queryModelOptions(text: string): HTMLElement[] {
  return screen
    .queryAllByRole("option", { hidden: true })
    .filter((option) => within(option).queryByText(text, { exact: true }) !== null);
}

export function queryModelOption(text: string): HTMLElement | null {
  return queryModelOptions(text)[0] ?? null;
}

export function getModelOption(text: string): HTMLElement {
  const option = queryModelOption(text);
  if (option === null) throw new Error(`No model option "${text}"`);
  return option;
}

export function findModelOption(text: string): Promise<HTMLElement> {
  return waitFor(() => getModelOption(text));
}

/** Opens the combobox and clicks the first option whose id or name is `text`. */
export async function chooseModel(user: UserEvent, text: string): Promise<void> {
  await user.click(modelCombobox());
  const option = await waitFor(() => {
    const visible = screen
      .getAllByRole("option")
      .find((candidate) => within(candidate).queryByText(text, { exact: true }) !== null);
    if (visible === undefined) throw new Error(`No visible model option "${text}"`);
    return visible;
  });
  await user.click(option);
}
