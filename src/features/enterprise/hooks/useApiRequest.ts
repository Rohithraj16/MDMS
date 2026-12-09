import { useCallback, useEffect, useRef, useState } from "react";
import { getErrorMessage } from "../../../services/http";

interface ApiRequestResult<T> {
  baseKey: string;
  key: string;
  data?: T;
  error?: string;
  updatedAt?: string;
}

export function useApiRequest<T>(
  requestKey: string,
  load: (signal: AbortSignal) => Promise<T>,
) {
  const loadRef = useRef(load);
  const [attempt, setAttempt] = useState(0);
  const [result, setResult] = useState<ApiRequestResult<T>>({ baseKey: "", key: "" });
  const effectiveKey = requestKey ? `${requestKey}:${attempt}` : "";
  const isCurrent = result.key === effectiveKey;
  const hasSameBaseData = result.baseKey === requestKey && result.data !== undefined;

  useEffect(() => {
    loadRef.current = load;
  }, [load]);

  useEffect(() => {
    if (!requestKey) return;

    const controller = new AbortController();
    loadRef.current(controller.signal)
      .then((data) => {
        if (!controller.signal.aborted) {
          setResult({
            baseKey: requestKey,
            key: effectiveKey,
            data,
            updatedAt: new Date().toISOString(),
          });
        }
      })
      .catch((error: unknown) => {
        if (!controller.signal.aborted) {
          setResult((prev) => ({
            baseKey: requestKey,
            key: effectiveKey,
            data: prev.baseKey === requestKey ? prev.data : undefined,
            updatedAt: prev.baseKey === requestKey ? prev.updatedAt : undefined,
            error: getErrorMessage(error),
          }));
        }
      });

    return () => controller.abort();
  }, [effectiveKey, requestKey]);

  return {
    data: isCurrent || hasSameBaseData ? result.data : undefined,
    error: isCurrent ? result.error : undefined,
    isLoading:
      Boolean(requestKey) &&
      !hasSameBaseData &&
      (!isCurrent || (result.data === undefined && result.error === undefined)),
    lastSyncedAt: isCurrent || hasSameBaseData ? result.updatedAt : undefined,
    retry: useCallback(() => setAttempt((current) => current + 1), []),
  };
}
