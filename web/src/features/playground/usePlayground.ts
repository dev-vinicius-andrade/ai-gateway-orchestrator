import { useEffect, useRef, useState } from "react";

import { apiClient } from "../../api/client";
import type { PromptMessage, PromptRequest, PromptResponse } from "../../api/types";

export type PlaygroundResult =
  | { status: "idle" }
  | { status: "sending" }
  | { status: "success"; response: PromptResponse }
  | { status: "error"; error: Error };

export interface PlaygroundInput {
  systemPrompt: string;
  message: string;
}

/** Single turn: an optional system message, then the user message. */
export function buildPromptRequest({ systemPrompt, message }: PlaygroundInput): PromptRequest {
  const system: PromptMessage[] =
    systemPrompt.trim() === "" ? [] : [{ role: "system", content: systemPrompt }];
  return { messages: [...system, { role: "user", content: message }] };
}

function asError(error: unknown): Error {
  return error instanceof Error ? error : new Error(String(error));
}

/** Sends one test prompt; ignores a second send while one is in flight. */
export function usePlayground() {
  const [result, setResult] = useState<PlaygroundResult>({ status: "idle" });
  const mounted = useRef(true);
  const inFlight = useRef(false);

  useEffect(() => {
    mounted.current = true;
    return () => {
      mounted.current = false;
    };
  }, []);

  async function send(input: PlaygroundInput) {
    if (inFlight.current) return;
    inFlight.current = true;
    setResult({ status: "sending" });
    const next = await apiClient
      .sendPrompt(buildPromptRequest(input))
      .then((response): PlaygroundResult => ({ status: "success", response }))
      .catch((error: unknown): PlaygroundResult => ({ status: "error", error: asError(error) }));
    inFlight.current = false;
    if (mounted.current) setResult(next);
  }

  return { result, sending: result.status === "sending", send };
}
