import { render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";

import { Field } from "./Field";

function exampleInput() {
  return <input id="name" type="text" />;
}

describe("Field", () => {
  it("associates the label with the control via htmlFor", () => {
    render(
      <Field label="Gateway name" htmlFor="name">
        {exampleInput()}
      </Field>,
    );

    expect(screen.getByLabelText("Gateway name")).toHaveAttribute("id", "name");
  });

  it("shows the hint when there is no error", () => {
    render(
      <Field label="Priority" htmlFor="priority" hint="1 is highest">
        {exampleInput()}
      </Field>,
    );

    expect(screen.getByText("1 is highest")).toBeInTheDocument();
  });

  it("shows the error instead of the hint and announces it", () => {
    render(
      <Field
        label="Priority"
        htmlFor="priority"
        hint="1 is highest"
        error="Priority is required"
      >
        {exampleInput()}
      </Field>,
    );

    expect(screen.getByRole("alert")).toHaveTextContent("Priority is required");
    expect(screen.queryByText("1 is highest")).not.toBeInTheDocument();
  });

  it("renders no hint or error when neither is given", () => {
    const { container } = render(
      <Field label="Name" htmlFor="name">
        {exampleInput()}
      </Field>,
    );

    expect(container.querySelector(".field__hint")).toBeNull();
    expect(container.querySelector(".field__error")).toBeNull();
  });
});
