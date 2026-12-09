const NAV_EPOCH_STORAGE_KEY = "mdms.nav.epoch";

function createEpochToken(): string {
  if (typeof crypto !== "undefined" && typeof crypto.randomUUID === "function") {
    return crypto.randomUUID();
  }
  return `${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 10)}`;
}

export function getNavEpoch(): string {
  if (typeof window === "undefined") {
    return "server";
  }

  try {
    const existing = window.sessionStorage.getItem(NAV_EPOCH_STORAGE_KEY);
    if (existing) {
      return existing;
    }
    const created = createEpochToken();
    window.sessionStorage.setItem(NAV_EPOCH_STORAGE_KEY, created);
    return created;
  } catch {
    return "fallback";
  }
}

export function rotateNavEpoch(): string {
  const next = createEpochToken();
  if (typeof window !== "undefined") {
    try {
      window.sessionStorage.setItem(NAV_EPOCH_STORAGE_KEY, next);
    } catch {
      // sessionStorage unavailable
    }
  }
  return next;
}

export function stampCurrentHistoryEpoch(): void {
  if (typeof window === "undefined" || !window.history?.replaceState) {
    return;
  }
  try {
    const currentState =
      typeof window.history.state === "object" && window.history.state !== null
        ? (window.history.state as Record<string, unknown>)
        : {};
    const epoch = getNavEpoch();
    if (currentState.mdmsNavEpoch === epoch) {
      return;
    }
    window.history.replaceState(
      { ...currentState, mdmsNavEpoch: epoch },
      "",
    );
  } catch {
    // replaceState unsupported
  }
}

export function getHistoryEntryEpoch(): string | null {
  if (typeof window === "undefined") {
    return null;
  }
  const state = window.history.state;
  if (typeof state === "object" && state !== null && "mdmsNavEpoch" in state) {
    const value = (state as { mdmsNavEpoch?: unknown }).mdmsNavEpoch;
    return typeof value === "string" ? value : null;
  }
  return null;
}
