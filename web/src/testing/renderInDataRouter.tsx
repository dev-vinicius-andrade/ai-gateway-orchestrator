import { render } from "@testing-library/react";
import type { ReactElement } from "react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";

/**
 * Renders `ui` as the only route of a memory data router, for components
 * that use data-router hooks such as useBlocker.
 */
export function renderInDataRouter(ui: ReactElement, initialPath = "/") {
  const router = createMemoryRouter([{ path: "*", element: ui }], {
    initialEntries: [initialPath],
  });
  return { ...render(<RouterProvider router={router} />), router };
}
