import { useNavigate } from "react-router-dom";
import { useAuth } from "../../context";
import { getActiveRole, ROLE_DASHBOARD_PATHS } from "../layout/menuConfig";
import { useDevSession } from "../session/DevSession";
import "./AccessDeniedPage.css";

export default function ServerErrorPage() {
	const navigate = useNavigate();
	const { user } = useAuth();
	const { session: devSession } = useDevSession();
	const role = getActiveRole(user?.role ?? null, devSession?.role ?? null);
	const homePath = role ? ROLE_DASHBOARD_PATHS[role] : "/login";

	return (
		<main className="access-denied">
			<div className="access-denied__content">
				<h1>Something went wrong</h1>
				<p>An unexpected error occurred while rendering this page. You can return safely and try again.</p>
				<button
					type="button"
					className="access-denied__button"
					onClick={() => navigate(homePath, { replace: true })}
				>
					{role ? "Return to dashboard" : "Go to login"}
				</button>
			</div>
		</main>
	);
}
