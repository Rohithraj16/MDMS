import type { AuthSession, AuthUser, UserRole } from "../types/auth";

export const AUTH_SESSION_KEY = "mdms_auth_session";
export const AUTH_SESSION_CHANGED_EVENT = "mdms:auth-session-changed";

const userRoles: UserRole[] = ["EndUser", "ZoneAdmin", "Enterprise"];
let legacyAuthStorageState: "pending" | "cleared" | "failed" = "pending";

function clearLegacyAuthSession(): boolean {
  if (legacyAuthStorageState === "cleared") {
    return true;
  }
  if (legacyAuthStorageState === "failed") {
    return false;
  }

  try {
    window.localStorage.removeItem(AUTH_SESSION_KEY);
    window.localStorage.removeItem("mdms_remembered_email");
    legacyAuthStorageState = "cleared";
    return true;
  } catch {
    legacyAuthStorageState = "failed";
    console.error("Could not remove the legacy authentication session.");
    return false;
  }
}

function isAuthUser(value: unknown): value is AuthUser {
  if (typeof value !== "object" || value === null) {
    return false;
  }

  const user = value as Record<string, unknown>;
  return (
    typeof user.id === "string" &&
    typeof user.name === "string" &&
    typeof user.email === "string" &&
    typeof user.role === "string" &&
    userRoles.includes(user.role as UserRole) &&
    (typeof user.zoneId === "string" || user.zoneId === null)
  );
}

function isAuthSession(value: unknown): value is AuthSession {
  if (typeof value !== "object" || value === null) {
    return false;
  }

  const session = value as Record<string, unknown>;
  return (
    (typeof session.token === "string" || session.token === undefined) &&
    typeof session.expiresAt === "string" &&
    Number.isFinite(Date.parse(session.expiresAt)) &&
    isAuthUser(session.user)
  );
}

function notifySessionChanged(): void {
  window.dispatchEvent(new Event(AUTH_SESSION_CHANGED_EVENT));
}

export function getStoredAuthSession(): AuthSession | null {
  if (typeof window === "undefined") {
    return null;
  }

  if (!clearLegacyAuthSession()) {
    return null;
  }

  let storedSession: string | null;
  try {
    storedSession = window.sessionStorage.getItem(AUTH_SESSION_KEY);
  } catch {
    clearAuthSession();
    return null;
  }

  if (!storedSession) {
    return null;
  }

  let parsedSession: unknown;
  try {
    parsedSession = JSON.parse(storedSession);
  } catch {
    clearAuthSession();
    return null;
  }

  if (
    !isAuthSession(parsedSession) ||
    Date.parse(parsedSession.expiresAt) <= Date.now()
  ) {
    clearAuthSession();
    return null;
  }

  return {
    user: parsedSession.user,
    token: parsedSession.token ?? "",
    expiresAt: parsedSession.expiresAt,
  };
}

export function storeAuthSession(session: AuthSession): void {
  if (!clearLegacyAuthSession()) {
    throw new Error("Could not safely store the authentication session.");
  }

  // Never persist JWTs in browser storage; authentication uses the HttpOnly cookie.
  const sanitized: AuthSession = {
    user: session.user,
    token: "",
    expiresAt: session.expiresAt,
  };
  window.sessionStorage.setItem(AUTH_SESSION_KEY, JSON.stringify(sanitized));
  notifySessionChanged();
}

export function clearAuthSession(): void {
  if (typeof window === "undefined") {
    return;
  }

  try {
    window.sessionStorage.removeItem(AUTH_SESSION_KEY);
  } catch {
    console.error("Could not clear the stored authentication session.");
  }

  try {
    window.localStorage.removeItem(AUTH_SESSION_KEY);
    window.localStorage.removeItem("mdms_remembered_email");
    legacyAuthStorageState = "cleared";
  } catch {
    console.error("Could not clear the legacy authentication session.");
  }

  notifySessionChanged();
}
