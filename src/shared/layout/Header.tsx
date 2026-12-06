import { Link, useNavigate } from "react-router-dom";
import { useAuth } from "../../context";
import { ROLE_LABELS } from "./menuConfig";
import ThemeToggle from "../theme/ThemeToggle";
import { useDevSession } from "../session/DevSession";
import NotificationBell from "../components/NotificationBell";

interface HeaderProps {
	menuOpen: boolean;
	onToggleMenu: () => void;
}

export default function Header({ menuOpen, onToggleMenu }: HeaderProps) {
	const navigate = useNavigate();
	const { user, logout } = useAuth();
	const { session: devSession, clearSession: clearDevSession } = useDevSession();

	const devRoleLabels = {
		"end-user": ROLE_LABELS.EndUser,
		zone: ROLE_LABELS.ZoneAdmin,
		enterprise: ROLE_LABELS.Enterprise,
	} as const;
	const roleLabel = devSession
		? devRoleLabels[devSession.role]
		: user
			? ROLE_LABELS[user.role]
			: null;

	const displayName = user?.name || (devSession ? devRoleLabels[devSession.role] : "Account");
	const initials = displayName
		.split(/\s+/)
		.filter(Boolean)
		.slice(0, 2)
		.map((part) => part[0]?.toUpperCase() ?? "")
		.join("") || "U";

	return (
		<header className="app-header">
			<button
				type="button"
				className="app-header__menu"
				onClick={onToggleMenu}
				aria-label={menuOpen ? "Close menu" : "Open menu"}
				aria-expanded={menuOpen}
			>
				☰
			</button>
			<div className="app-header__title-group">
				<span className="app-header__title">Meter Data Management System</span>
			</div>
			<div className="app-header__right">
				{roleLabel && <span className="app-header__badge">{roleLabel}</span>}
				<ThemeToggle />
				<NotificationBell />
				<Link to="/profile" className="app-header__profile-link" aria-label={`Open profile for ${displayName}`}>
					<span className="app-header__avatar" aria-hidden="true">{initials}</span>
					<span className="app-header__profile-name">{displayName}</span>
				</Link>
				<button
					type="button"
					className="app-header__logout"
					onClick={() => {
						try {
							clearDevSession();
						} catch (error) {
							console.error("Could not clear the development session:", error);
						}
						logout();
						navigate("/login", { replace: true });
					}}
				>
					Log out
				</button>
			</div>
		</header>
	);
}
