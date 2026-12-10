import { createContext } from "react";
import type { AuthUser, UserRole } from "../types/auth";

export interface AuthContextValue {
  user: AuthUser | null;
  token: string | null;
  isAuthenticated: boolean;
  isLoading?: boolean;
  login: (
    email: string,
    password: string,
    role?: UserRole,
    rememberMe?: boolean,
  ) => Promise<AuthUser>;
  logout: () => void;
  updateUser: (updates: Pick<AuthUser, "name" | "email">) => void;
}

export const AuthContext = createContext<AuthContextValue | null>(null);
