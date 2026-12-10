import { Navigate } from "react-router-dom";
import { useAuth } from "../../context";
import { getActiveRole, ROLE_DASHBOARD_PATHS } from "../../shared/layout/menuConfig";
import { useDevSession } from "../../shared/session/DevSession";

export default function RoleHomeRedirect() {
	const { user, isLoading } = useAuth();
	const { session: devSession } = useDevSession();
	const role = getActiveRole(user?.role ?? null, devSession?.role ?? null);
	if (isLoading && !role) {
		return null;
	}
	return <Navigate to={role ? ROLE_DASHBOARD_PATHS[role] : "/login"} replace />;
}
