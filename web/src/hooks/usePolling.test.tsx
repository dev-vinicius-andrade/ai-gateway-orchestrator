import { act, renderHook } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

import { usePolling } from "./usePolling";

let visibility: DocumentVisibilityState = "visible";

function setVisibility(value: DocumentVisibilityState) {
  visibility = value;
  document.dispatchEvent(new Event("visibilitychange"));
}

beforeEach(() => {
  vi.useFakeTimers();
  visibility = "visible";
  vi.spyOn(document, "visibilityState", "get").mockImplementation(() => visibility);
});

afterEach(() => {
  vi.useRealTimers();
  vi.restoreAllMocks();
});

describe("usePolling", () => {
  it("runs right away, then once per interval", async () => {
    const poll = vi.fn().mockResolvedValue(undefined);
    renderHook(() => usePolling(poll, 1000));
    await act(async () => {});
    expect(poll).toHaveBeenCalledTimes(1);

    await act(async () => {
      await vi.advanceTimersByTimeAsync(1000);
    });
    expect(poll).toHaveBeenCalledTimes(2);

    await act(async () => {
      await vi.advanceTimersByTimeAsync(3000);
    });
    expect(poll).toHaveBeenCalledTimes(5);
  });

  it("never overlaps: the next call waits for the previous one to settle", async () => {
    let finish: () => void = () => {};
    const poll = vi.fn(() => new Promise<void>((resolve) => (finish = resolve)));
    renderHook(() => usePolling(poll, 1000));
    await act(async () => {
      await vi.advanceTimersByTimeAsync(5000);
    });
    expect(poll).toHaveBeenCalledTimes(1);

    await act(async () => {
      finish();
      await vi.advanceTimersByTimeAsync(1000);
    });
    expect(poll).toHaveBeenCalledTimes(2);
  });

  it("keeps polling after a rejected call", async () => {
    const poll = vi.fn().mockRejectedValue(new Error("boom"));
    renderHook(() => usePolling(poll, 1000));
    await act(async () => {
      await vi.advanceTimersByTimeAsync(2000);
    });
    expect(poll).toHaveBeenCalledTimes(3);
  });

  it("pauses while the page is hidden and resumes at once when visible", async () => {
    const poll = vi.fn().mockResolvedValue(undefined);
    renderHook(() => usePolling(poll, 1000));
    await act(async () => {});
    expect(poll).toHaveBeenCalledTimes(1);

    act(() => setVisibility("hidden"));
    await act(async () => {
      await vi.advanceTimersByTimeAsync(10_000);
    });
    expect(poll).toHaveBeenCalledTimes(1);

    await act(async () => {
      setVisibility("visible");
    });
    expect(poll).toHaveBeenCalledTimes(2);

    await act(async () => {
      await vi.advanceTimersByTimeAsync(1000);
    });
    expect(poll).toHaveBeenCalledTimes(3);
  });

  it("does nothing when disabled and stops on unmount", async () => {
    const poll = vi.fn().mockResolvedValue(undefined);
    const { rerender, unmount } = renderHook(({ enabled }) => usePolling(poll, 1000, { enabled }), {
      initialProps: { enabled: false },
    });
    await act(async () => {
      await vi.advanceTimersByTimeAsync(5000);
    });
    expect(poll).not.toHaveBeenCalled();

    rerender({ enabled: true });
    await act(async () => {});
    expect(poll).toHaveBeenCalledTimes(1);

    unmount();
    await act(async () => {
      await vi.advanceTimersByTimeAsync(5000);
    });
    expect(poll).toHaveBeenCalledTimes(1);
  });

  it("calls the latest poll function without restarting the schedule", async () => {
    const first = vi.fn().mockResolvedValue(undefined);
    const second = vi.fn().mockResolvedValue(undefined);
    const { rerender } = renderHook(({ poll }) => usePolling(poll, 1000), { initialProps: { poll: first } });
    await act(async () => {});
    rerender({ poll: second });
    await act(async () => {
      await vi.advanceTimersByTimeAsync(1000);
    });
    expect(first).toHaveBeenCalledTimes(1);
    expect(second).toHaveBeenCalledTimes(1);
  });
});
