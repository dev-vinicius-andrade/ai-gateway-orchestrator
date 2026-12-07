import { render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";

import { StatusBadge } from "./StatusBadge";

describe("StatusBadge", () => {
  it.each(["ok", "warn", "error", "neutral"] as const)(
    "renders children with the %s tone",
    (tone) => {
      render(<StatusBadge tone={tone}>{tone}</StatusBadge>);

      expect(screen.getByText(tone)).toHaveClass(`status-badge--${tone}`);
    },
  );
});
