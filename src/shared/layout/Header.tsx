import { useEffect, useRef, useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { useAuth } from "../../context";
import { getActiveRole, ROLE_LABELS } from "./menuConfig";
import ThemeToggle from "../theme/ThemeToggle";
import { useDevSession } from "../session/DevSession";
import NotificationBell from "../components/NotificationBell";
import { recordLogout } from "../../services/authService";
import { rotateNavEpoch } from "../session/navHistory";

interface HeaderProps {
	menuOpen: boolean;
	onToggleMenu: () => void;
}

export default function Header({ menuOpen, onToggleMenu }: HeaderProps) {
	const navigate = useNavigate();
	const { user, logout } = useAuth();
	const { session: devSession, clearSession: clearDevSession } = useDevSession();
	const [profileMenuOpen, setProfileMenuOpen] = useState(false);
	const profileMenuRef = useRef<HTMLDivElement>(null);

	const activeRole = getActiveRole(user?.role ?? null, devSession?.role ?? null);
	const roleLabel = activeRole ? ROLE_LABELS[activeRole] : null;
	const supportPath =
		activeRole === "EndUser"
			? "/user/support"
			: activeRole === "ZoneAdmin"
				? "/zone/support"
				: activeRole === "Enterprise"
					? "/enterprise/support"
					: "/profile";

	const displayName = user?.name || (roleLabel ? `${roleLabel} (Dev)` : "Account");
	const displayEmail = user?.email || (devSession ? `dev-${devSession.role}@mdms.local` : "");
	const initials =
		displayName
			.split(/\s+/)
			.filter(Boolean)
			.slice(0, 2)
			.map((part) => part[0]?.toUpperCase() ?? "")
			.join("") || "U";

	useEffect(() => {
		if (!profileMenuOpen) return;
		const onKey = (event: KeyboardEvent) => {
			if (event.key === "Escape") setProfileMenuOpen(false);
		};
		const onClickOutside = (event: MouseEvent) => {
			if (profileMenuRef.current && !profileMenuRef.current.contains(event.target as Node)) {
				setProfileMenuOpen(false);
			}
		};
		window.addEventListener("keydown", onKey);
		window.addEventListener("mousedown", onClickOutside);
		return () => {
			window.removeEventListener("keydown", onKey);
			window.removeEventListener("mousedown", onClickOutside);
		};
	}, [profileMenuOpen]);

	const handleLogout = () => {
		setProfileMenuOpen(false);
		void recordLogout()
			.catch(() => undefined)
			.finally(() => {
				try {
					clearDevSession();
				} catch (error) {
					console.error("Could not clear the development session:", error);
				}
				logout();
				rotateNavEpoch();
				navigate("/login", { replace: true });
			});
	};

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
				<div className="app-header__profile-wrap" ref={profileMenuRef}>
					<button
						type="button"
						className="app-header__profile-link"
						onClick={() => setProfileMenuOpen((open) => !open)}
						aria-haspopup="menu"
						aria-expanded={profileMenuOpen}
						aria-label={`Account menu for ${displayName}`}
					>
						<span className="app-header__avatar" aria-hidden="true">
							{initials}
						</span>
						<span className="app-header__profile-name">{displayName}</span>
						<span aria-hidden="true" className="app-header__caret">
							▾
						</span>
					</button>
					{profileMenuOpen && (
						<div className="app-header__profile-menu" role="menu">
							<div className="app-header__profile-summary">
								<strong>{displayName}</strong>
								{displayEmail && <span>{displayEmail}</span>}
							</div>
							<Link
								to="/profile"
								className="app-header__menu-item"
								role="menuitem"
								onClick={() => setProfileMenuOpen(false)}
							>
								Profile & Security
							</Link>
							<Link
								to={supportPath}
								className="app-header__menu-item"
								role="menuitem"
								onClick={() => setProfileMenuOpen(false)}
							>
								Help & Support
							</Link>
							{activeRole === "Enterprise" && (
								<Link
									to="/enterprise/approvals"
									className="app-header__menu-item"
									role="menuitem"
									onClick={() => setProfileMenuOpen(false)}
								>
									Approval Center
								</Link>
							)}
							<button
								type="button"
								className="app-header__menu-item app-header__menu-item--danger"
								role="menuitem"
								onClick={handleLogout}
							>
								Log out
							</button>
						</div>
					)}
				</div>
				<button
					type="button"
					className="app-header__logout"
					onClick={handleLogout}
				>
					Log out
				</button>
			</div>
		</header>
	);
}
