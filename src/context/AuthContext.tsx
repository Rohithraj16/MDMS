import {
  useCallback,
  useEffect,
  useState,
} from "react";
import type { ReactNode } from "react";
import { login as authenticate } from "../services/authService";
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

  useEffect(() => {
    const syncSession = () => setSession(getStoredAuthSession());
    const handleStorage = (event: StorageEvent) => {
      if (event.key === null || event.key === AUTH_SESSION_KEY) {
        syncSession();
      }
    };

    window.addEventListener(AUTH_SESSION_CHANGED_EVENT, syncSession);
    window.addEventListener("storage", handleStorage);
    return () => {
      window.removeEventListener(AUTH_SESSION_CHANGED_EVENT, syncSession);
      window.removeEventListener("storage", handleStorage);
    };
  }, []);

  const login = useCallback(async (email: string, password: string) => {
    const response = await authenticate(email, password);
    const nextSession: AuthSession = {
      user: response.user,
      token: response.token,
    };
    storeAuthSession(nextSession);
    setSession(nextSession);
    return response.user;
  }, []);

  const logout = useCallback(() => {
    try {
      clearAuthSession();
    } catch (error) {
      console.error("Could not clear the stored authentication session:", error);
    } finally {
      setSession(null);
    }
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
