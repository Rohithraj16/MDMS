import { Navigate, Outlet, useLocation } from "react-router-dom";
import { useAuth } from "../../context";
import { useDevSession } from "../../shared/session/DevSession";

export function ProtectedRoute() {
  const { isAuthenticated } = useAuth();
  const { session: devSession } = useDevSession();
  const location = useLocation();

  if (!isAuthenticated && !devSession) {
    return <Navigate to="/login" replace state={{ from: location }} />;
  }

  return <Outlet />;
}
