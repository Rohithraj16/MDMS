import { useNavigate } from "react-router-dom";
import { useAuth } from "../../context";
import { getActiveRole, ROLE_DASHBOARD_PATHS } from "../layout/menuConfig";
import { useDevSession } from "../session/DevSession";
import "./AccessDeniedPage.css";

export default function NotFoundPage() {
	const navigate = useNavigate();
	const { user } = useAuth();
	const { session: devSession } = useDevSession();
	const role = getActiveRole(user?.role ?? null, devSession?.role ?? null);
	const homePath = role ? ROLE_DASHBOARD_PATHS[role] : "/login";

	return (
		<main className="access-denied">
			<div className="access-denied__content">
				<h1>404 — Page Not Found</h1>
				<p>The page you requested does not exist or may have been moved.</p>
				<button
					type="button"
					className="access-denied__button"
					onClick={() => navigate(homePath, { replace: true })}
				>
					{role ? "Go to my dashboard" : "Go to login"}
				</button>
			</div>
		</main>
	);
}
