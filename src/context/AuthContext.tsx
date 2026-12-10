import { useCallback, useEffect, useRef, useState } from "react";
import type { ReactNode } from "react";
import { getMe, login as authenticate } from "../services/authService";
import { refreshCsrfToken } from "../services/http";
import {
  AUTH_SESSION_CHANGED_EVENT,
  AUTH_SESSION_KEY,
  clearAuthSession,
  getStoredAuthSession,
  storeAuthSession,
} from "../services/authSession";
import { getStoredDevSession } from "../shared/session/DevSession";
import type { AuthSession, AuthUser, UserRole } from "../types/auth";
import { AuthContext } from "./AuthContextValue";
import { rotateNavEpoch } from "../shared/session/navHistory";

interface AuthProviderProps {
  children: ReactNode;
}

export function AuthProvider({ children }: AuthProviderProps) {
  const [session, setSession] = useState<AuthSession | null>(getStoredAuthSession);
  const [isLoading, setIsLoading] = useState<boolean>(
    () => !getStoredAuthSession() && !getStoredDevSession(),
  );
  const hasRevalidatedCookie = useRef(false);

  const logout = useCallback(() => {
    try {
      clearAuthSession();
    } catch (error) {
      console.error("Could not clear the stored authentication session:", error);
    } finally {
      rotateNavEpoch();
      setSession(null);
    }
  }, []);

  const syncFromCookie = useCallback(async () => {
    try {
      const user = await getMe();
      const existing = getStoredAuthSession();
      const nextSession: AuthSession = {
        user,
        token: "",
        expiresAt:
          existing?.expiresAt ?? new Date(Date.now() + 60 * 60 * 1000).toISOString(),
      };
      storeAuthSession(nextSession);
      setSession(nextSession);
      void refreshCsrfToken();
    } catch {
      if (getStoredAuthSession()) {
        clearAuthSession();
      }
      setSession(null);
    } finally {
      setIsLoading(false);
    }
  }, []);

  useEffect(() => {
    const syncSession = () => setSession(getStoredAuthSession());
    const handleStorage = (event: StorageEvent) => {
      if (event.key === null || event.key === AUTH_SESSION_KEY) {
        const nextSession = getStoredAuthSession();
        setSession(nextSession);
      }
    };

    if (!hasRevalidatedCookie.current) {
      hasRevalidatedCookie.current = true;
      if (!getStoredDevSession()) {
        void Promise.resolve().then(() => syncFromCookie());
      }
    }

    window.addEventListener(AUTH_SESSION_CHANGED_EVENT, syncSession);
    window.addEventListener("storage", handleStorage);
    return () => {
      window.removeEventListener(AUTH_SESSION_CHANGED_EVENT, syncSession);
      window.removeEventListener("storage", handleStorage);
    };
  }, [syncFromCookie]);

  useEffect(() => {
    if (!session) {
      return;
    }

    const expiryTime = Date.parse(session.expiresAt);
    const redirectExpired = () => {
      logout();
      if (
        typeof window !== "undefined" &&
        window.location.pathname !== "/login" &&
        window.location.pathname !== "/session-expired"
      ) {
        rotateNavEpoch();
        window.location.replace("/session-expired");
      }
    };

    if (!Number.isFinite(expiryTime) || expiryTime <= Date.now()) {
      redirectExpired();
      return;
    }

    let timer: number;
    const expireSession = () => {
      const remaining = expiryTime - Date.now();
      if (remaining <= 0) {
        redirectExpired();
        return;
      }
      timer = window.setTimeout(
        expireSession,
        Math.min(remaining, 2_147_483_647),
      );
    };

    expireSession();
    return () => window.clearTimeout(timer);
  }, [logout, session]);

  const login = useCallback(
    async (
      email: string,
      password: string,
      role: UserRole = "EndUser",
      rememberMe = false,
    ) => {
      const response = await authenticate(email, password, role, rememberMe);
      const nextSession: AuthSession = {
        user: response.user,
        token: "",
        expiresAt: response.expiresAt,
      };
      storeAuthSession(nextSession);
      rotateNavEpoch();
      setSession(nextSession);
      setIsLoading(false);
      return response.user;
    },
    [],
  );

  const updateUser = useCallback((updates: Pick<AuthUser, "name" | "email">) => {
    const currentSession = getStoredAuthSession();
    if (!currentSession) {
      return;
    }

    const nextSession: AuthSession = {
      ...currentSession,
      user: { ...currentSession.user, ...updates },
    };
    storeAuthSession(nextSession);
    setSession(nextSession);
  }, []);

  const value = {
    user: session?.user ?? null,
    token: session?.token ?? null,
    isAuthenticated: Boolean(session),
    isLoading,
    login,
    logout,
    updateUser,
  };

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}
