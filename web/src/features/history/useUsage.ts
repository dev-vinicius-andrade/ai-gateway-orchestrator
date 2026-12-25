import { useCallback, useEffect, useState } from "react";

import { apiClient } from "../../api/client";
import type { UsageReport, UsageTotals } from "../../api/types";
import type { AsyncState } from "../../hooks/useAsync";

export const USAGE_PERIODS = [1, 7, 30] as const;
export type UsagePeriod = (typeof USAGE_PERIODS)[number];

const DEFAULT_PERIOD: UsagePeriod = 7;

export function sumUsage(rows: readonly UsageTotals[]): UsageTotals {
  return rows.reduce<UsageTotals>(
    (total, row) => ({
      requests: total.requests + row.requests,
      inputTokens: total.inputTokens + row.inputTokens,
      cacheReadTokens: total.cacheReadTokens + row.cacheReadTokens,
      cacheWriteTokens: total.cacheWriteTokens + row.cacheWriteTokens,
      outputTokens: total.outputTokens + row.outputTokens,
    }),
    { requests: 0, inputTokens: 0, cacheReadTokens: 0, cacheWriteTokens: 0, outputTokens: 0 },
  );
}

/**
 * Usage of the selected period. The last report stays in `state` while a new
 * one loads (`refreshing`); answers for a period no longer selected are ignored.
 */
export function useUsage() {
  const [period, setPeriod] = useState<UsagePeriod>(DEFAULT_PERIOD);
  const [reloadKey, setReloadKey] = useState(0);
  const [state, setState] = useState<AsyncState<UsageReport>>({ status: "loading" });
  const [refreshing, setRefreshing] = useState(true);

  useEffect(() => {
    let stale = false;
    const settle = (next: AsyncState<UsageReport>) => {
      if (stale) return;
      setState(next);
      setRefreshing(false);
    };

    setRefreshing(true);
    setState((current) => (current.status === "ready" ? current : { status: "loading" }));
    apiClient.getUsage(period).then(
      (data) => settle({ status: "ready", data }),
      (error: unknown) =>
        settle({ status: "error", error: error instanceof Error ? error : new Error(String(error)) }),
    );
    return () => {
      stale = true;
    };
  }, [period, reloadKey]);

  const reload = useCallback(() => setReloadKey((key) => key + 1), []);

  return { state, refreshing, period, setPeriod, reload };
}
