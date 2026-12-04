import { Navigate, Outlet } from "react-router-dom";
import { useAuth } from "../../context";
import type { UserRole } from "../../types/auth";

interface RoleRouteProps {
  role: UserRole;
}

export function RoleRoute({ role }: RoleRouteProps) {
  const { user } = useAuth();

  if (!user || user.role !== role) {
    return <Navigate to={user ? "/access-denied" : "/login"} replace />;
  }

  return <Outlet />;
}
