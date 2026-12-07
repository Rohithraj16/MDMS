import { createContext } from "react";
import type { AuthUser, LoginRole } from "../types/auth";

export interface AuthContextValue {
  user: AuthUser | null;
  token: string | null;
  isAuthenticated: boolean;
  login: (email: string, password: string, role: LoginRole, rememberMe: boolean) => Promise<AuthUser>;
  logout: () => void;
  updateUser: (updates: Pick<AuthUser, "name" | "email">) => void;
}

export const AuthContext = createContext<AuthContextValue | null>(null);
