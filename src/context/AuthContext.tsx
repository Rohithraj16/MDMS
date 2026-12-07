import { useCallback, useEffect, useRef, useState } from "react";
import type { ReactNode } from "react";
import { getMe, login as authenticate } from "../services/authService";
import {
  AUTH_SESSION_CHANGED_EVENT,
  AUTH_SESSION_KEY,
  clearAuthSession,
  getStoredAuthSession,
  storeAuthSession,
} from "../services/authSession";
import type { AuthSession, AuthUser } from "../types/auth";
import { AuthContext } from "./AuthContextValue";

interface AuthProviderProps {
  children: ReactNode;
}

export function AuthProvider({ children }: AuthProviderProps) {
  const [session, setSession] = useState<AuthSession | null>(getStoredAuthSession);
  const revalidatedTokens = useRef(new Set<string>());

  const logout = useCallback(() => {
    try {
      clearAuthSession();
    } catch (error) {
      console.error("Could not clear the stored authentication session:", error);
    } finally {
      setSession(null);
    }
  }, []);

  const revalidateSession = useCallback(async (candidate: AuthSession) => {
    if (revalidatedTokens.current.has(candidate.token)) {
      return;
    }
    revalidatedTokens.current.add(candidate.token);

    try {
      const user = await getMe(candidate.token);
      const currentSession = getStoredAuthSession();
      if (!currentSession || currentSession.token !== candidate.token) {
        setSession(currentSession);
        return;
      }

      const nextSession = { ...currentSession, user };
      storeAuthSession(nextSession);
      setSession(nextSession);
    } catch {
      const currentSession = getStoredAuthSession();
      if (!currentSession || currentSession.token !== candidate.token) {
        setSession(currentSession);
      }
    }
  }, []);

  useEffect(() => {
    const syncSession = () => setSession(getStoredAuthSession());
    const handleStorage = (event: StorageEvent) => {
      if (event.key === null || event.key === AUTH_SESSION_KEY) {
        const nextSession = getStoredAuthSession();
        setSession(nextSession);
        if (event.key === AUTH_SESSION_KEY && nextSession) {
          void revalidateSession(nextSession);
        }
      }
    };

    const storedSession = getStoredAuthSession();
    if (storedSession) {
      void Promise.resolve().then(() => revalidateSession(storedSession));
    }

    window.addEventListener(AUTH_SESSION_CHANGED_EVENT, syncSession);
    window.addEventListener("storage", handleStorage);
    return () => {
      window.removeEventListener(AUTH_SESSION_CHANGED_EVENT, syncSession);
      window.removeEventListener("storage", handleStorage);
    };
  }, [revalidateSession]);

  useEffect(() => {
    if (!session) {
      return;
    }

    const expiryTime = Date.parse(session.expiresAt);
    if (!Number.isFinite(expiryTime) || expiryTime <= Date.now()) {
      logout();
      return;
    }

    let timer: number;
    const expireSession = () => {
      const remaining = expiryTime - Date.now();
      if (remaining <= 0) {
        logout();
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

  const login = useCallback(async (email: string, password: string, role: import("../types/auth").LoginRole, rememberMe: boolean) => {
    const response = await authenticate(email, password, role, rememberMe);
    const nextSession: AuthSession = {
      user: response.user,
      token: response.token,
      expiresAt: response.expiresAt,
    };
    storeAuthSession(nextSession);
    setSession(nextSession);
    return response.user;
  }, []);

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
    login,
    logout,
    updateUser,
  };

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}
