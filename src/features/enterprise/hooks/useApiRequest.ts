import { useEffect, useRef, useState } from "react";
import { getErrorMessage } from "../../../services/http";

interface ApiRequestResult<T> {
  key: string;
  data?: T;
  error?: string;
}

export function useApiRequest<T>(
  requestKey: string,
  load: (signal: AbortSignal) => Promise<T>,
) {
  const loadRef = useRef(load);
  const [attempt, setAttempt] = useState(0);
  const [result, setResult] = useState<ApiRequestResult<T>>({ key: "" });
  const effectiveKey = requestKey ? `${requestKey}:${attempt}` : "";
  const isCurrent = result.key === effectiveKey;

  useEffect(() => {
    loadRef.current = load;
  }, [load]);

  useEffect(() => {
    if (!requestKey) return;

    const controller = new AbortController();
    loadRef.current(controller.signal)
      .then((data) => {
        if (!controller.signal.aborted) {
          setResult({ key: effectiveKey, data });
        }
      })
      .catch((error: unknown) => {
        if (!controller.signal.aborted) {
          setResult({ key: effectiveKey, error: getErrorMessage(error) });
        }
      });

    return () => controller.abort();
  }, [effectiveKey, requestKey]);

  return {
    data: isCurrent ? result.data : undefined,
    error: isCurrent ? result.error : undefined,
    isLoading:
      Boolean(requestKey) &&
      (!isCurrent || (result.data === undefined && result.error === undefined)),
    retry: () => setAttempt((current) => current + 1),
  };
}
