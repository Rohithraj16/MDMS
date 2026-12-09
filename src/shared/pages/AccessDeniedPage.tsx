import { useNavigate } from "react-router-dom";
import { useAuth } from "../../context";
import { getActiveRole, ROLE_DASHBOARD_PATHS } from "../layout/menuConfig";
import { useDevSession } from "../session/DevSession";
import "./AccessDeniedPage.css";

export default function AccessDeniedPage() {
  const navigate = useNavigate();
  const { user } = useAuth();
  const { session: devSession } = useDevSession();
  const role = getActiveRole(user?.role ?? null, devSession?.role ?? null);
  const dashboardPath = role ? ROLE_DASHBOARD_PATHS[role] : "/login";

  const handleGoBack = () => {
    if (typeof window !== "undefined" && window.history.length > 1) {
      navigate(-1);
      return;
    }
    navigate(dashboardPath, { replace: true });
  };

  return (
    <main className="access-denied">
      <div className="access-denied__content">
        <h1>Access denied</h1>
        <p>You do not have permission to open this page.</p>
        <div className="access-denied__actions">
          <button
            type="button"
            className="access-denied__button access-denied__button--secondary"
            onClick={handleGoBack}
          >
            Go back
          </button>
          <button
            type="button"
            className="access-denied__button"
            onClick={() => navigate(dashboardPath, { replace: true })}
          >
            Go to my dashboard
          </button>
        </div>
      </div>
    </main>
  );
}
