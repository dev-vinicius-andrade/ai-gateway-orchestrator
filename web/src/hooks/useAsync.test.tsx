import { act, renderHook, waitFor } from "@testing-library/react";
import { describe, expect, it } from "vitest";

import { useAsync } from "./useAsync";

describe("useAsync", () => {
  it("starts loading and settles on the loaded data", async () => {
    const { result } = renderHook(() => useAsync(async () => "data"));

    expect(result.current.state.status).toBe("loading");

    await waitFor(() => expect(result.current.state.status).toBe("ready"));
    expect(result.current.state).toEqual({ status: "ready", data: "data" });
  });

  it("exposes errors thrown by the loader", async () => {
    const { result } = renderHook(() =>
      useAsync<never>(async () => {
        throw new Error("boom");
      }),
    );

    await waitFor(() => expect(result.current.state.status).toBe("error"));
    const state = result.current.state;
    if (state.status === "error") expect(state.error.message).toBe("boom");
  });

  it("wraps non-Error rejections into an Error", async () => {
    const { result } = renderHook(() =>
      useAsync<never>(async () => {
        throw "boom";
      }),
    );

    await waitFor(() => expect(result.current.state.status).toBe("error"));
    const state = result.current.state;
    if (state.status === "error") expect(state.error.message).toBe("boom");
  });

  it("re-runs the loader on reload", async () => {
    let calls = 0;
    const { result } = renderHook(() =>
      useAsync(async () => {
        calls += 1;
        return calls;
      }),
    );

    await waitFor(() => expect(result.current.state.status).toBe("ready"));

    act(() => result.current.reload());

    await waitFor(() =>
      expect(result.current.state).toMatchObject({ status: "ready", data: 2 }),
    );
    expect(calls).toBe(2);
  });

  it("re-runs the loader when the refresh key changes", async () => {
    let calls = 0;
    const { result, rerender } = renderHook(
      ({ key }) =>
        useAsync(
          async () => {
            calls += 1;
            return calls;
          },
          key,
        ),
      { initialProps: { key: 1 } },
    );

    await waitFor(() => expect(result.current.state.status).toBe("ready"));

    rerender({ key: 2 });

    await waitFor(() =>
      expect(result.current.state).toMatchObject({ status: "ready", data: 2 }),
    );
    expect(calls).toBe(2);
  });
});
