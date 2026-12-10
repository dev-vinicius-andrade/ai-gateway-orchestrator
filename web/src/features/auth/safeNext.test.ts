import { describe, expect, it } from "vitest";

import { loginPath, safeNext } from "./safeNext";

describe("safeNext", () => {
  it.each([
    ["/gateways", "/gateways"],
    ["/history?entry=abc", "/history?entry=abc"],
    ["/", "/"],
  ])("keeps the same-origin path %s", (next, expected) => {
    expect(safeNext(next)).toBe(expected);
  });

  it.each([
    [null],
    [undefined],
    [""],
    ["https://evil.example"],
    ["//evil.example"],
    ["/\\evil.example"],
    ["javascript:alert(1)"],
    ["gateways"],
    ["/\nfoo"],
  ])("falls back to / for %s", (next) => {
    expect(safeNext(next)).toBe("/");
  });
});

describe("loginPath", () => {
  it("encodes the remembered path", () => {
    expect(loginPath("/history?entry=a b")).toBe("/login?next=%2Fhistory%3Fentry%3Da%20b");
  });

  it("omits next without a path", () => {
    expect(loginPath()).toBe("/login");
  });
});
