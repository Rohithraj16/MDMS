import { Navigate, Outlet } from "react-router-dom";
import { useAuth } from "../../context";
import { useDevSession } from "../../shared/session/DevSession";
import { getActiveRole } from "../../shared/layout/menuConfig";
import type { UserRole } from "../../types/auth";

interface RoleRouteProps {
  role: UserRole;
}

export function RoleRoute({ role }: RoleRouteProps) {
  const { user } = useAuth();
  const { session: devSession } = useDevSession();
  const activeRole = getActiveRole(user?.role ?? null, devSession?.role ?? null);

  if (!activeRole) {
    return <Navigate to="/login" replace />;
  }

  return activeRole === role
    ? <Outlet />
    : <Navigate to="/access-denied" replace />;
}
