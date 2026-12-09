import { Navigate, Outlet, useNavigationType } from "react-router-dom";
import { useAuth } from "../../context";
import { useDevSession } from "../../shared/session/DevSession";
import { getActiveRole, ROLE_DASHBOARD_PATHS } from "../../shared/layout/menuConfig";
import { getHistoryEntryEpoch, getNavEpoch } from "../../shared/session/navHistory";
import type { UserRole } from "../../types/auth";

interface RoleRouteProps {
  role: UserRole;
}

export function RoleRoute({ role }: RoleRouteProps) {
  const { user } = useAuth();
  const { session: devSession } = useDevSession();
  const navigationType = useNavigationType();
  const activeRole = getActiveRole(user?.role ?? null, devSession?.role ?? null);

  if (!activeRole) {
    return <Navigate to="/login" replace />;
  }

  if (activeRole === role) {
    return <Outlet />;
  }

  // If the user reached this cross-role URL by pressing browser Back/Forward across
  // a previous session's history stack, land cleanly on their own dashboard instead of Access Denied.
  const entryEpoch = getHistoryEntryEpoch();
  if (navigationType === "POP" && entryEpoch !== null && entryEpoch !== getNavEpoch()) {
    return <Navigate to={ROLE_DASHBOARD_PATHS[activeRole]} replace />;
  }

  return <Navigate to="/access-denied" replace />;
}
