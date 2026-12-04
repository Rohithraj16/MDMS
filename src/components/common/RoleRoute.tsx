import { Navigate, Outlet } from "react-router-dom";
import { useAuth } from "../../context";
import { useDevSession } from "../../shared/session/DevSession";
import type { UserRole } from "../../types/auth";

interface RoleRouteProps {
  role: UserRole;
}

export function RoleRoute({ role }: RoleRouteProps) {
  const { user } = useAuth();
  const { session: devSession } = useDevSession();

  if (devSession) {
    const devRoleToUserRole = {
      "end-user": "EndUser",
      zone: "ZoneAdmin",
      enterprise: "Enterprise",
    } as const;
    return devRoleToUserRole[devSession.role] === role
      ? <Outlet />
      : <Navigate to="/access-denied" replace />;
  }

  if (!user || user.role !== role) {
    return <Navigate to={user ? "/access-denied" : "/login"} replace />;
  }

  return <Outlet />;
}
