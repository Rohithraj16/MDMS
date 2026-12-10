import { NavLink } from "react-router-dom";
import { useAuth } from "../../context";
import { useDevSession } from "../session/DevSession";
import { getActiveRole, MENUS, ROLE_LABELS } from "./menuConfig";

interface SidebarProps {
	open: boolean;
	onNavigate: () => void;
}

function SidebarIcon({ path }: { path: string }) {
	const common = {
		viewBox: "0 0 24 24",
		fill: "none",
		stroke: "currentColor",
		strokeWidth: 1.9,
		strokeLinecap: "round" as const,
		strokeLinejoin: "round" as const,
		"aria-hidden": true,
	};

	if (path.endsWith("/dashboard")) {
		return (
			<svg {...common}>
				<rect x="3" y="3" width="7" height="9" rx="1.5" />
				<rect x="14" y="3" width="7" height="5" rx="1.5" />
				<rect x="14" y="12" width="7" height="9" rx="1.5" />
				<rect x="3" y="16" width="7" height="5" rx="1.5" />
			</svg>
		);
	}
	if (path.includes("/zones")) {
		return (
			<svg {...common}>
				<path d="M12 21s-6-5.2-6-10a6 6 0 1 1 12 0c0 4.8-6 10-6 10Z" />
				<circle cx="12" cy="11" r="2.2" />
			</svg>
		);
	}
	if (path.includes("/meters") || path.includes("/meter-data")) {
		return (
			<svg {...common}>
				<path d="M13 2 4.5 13.5H12L11 22l8.5-11.5H12L13 2Z" />
			</svg>
		);
	}
	if (path.includes("/users")) {
		return (
			<svg {...common}>
				<path d="M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2" />
				<circle cx="9" cy="7" r="3.5" />
				<path d="M22 21v-2a4 4 0 0 0-3-3.87" />
				<path d="M16 3.13a3.5 3.5 0 0 1 0 6.75" />
			</svg>
		);
	}
	if (path.includes("/bills") || path.includes("/billing")) {
		return (
			<svg {...common}>
				<path d="M4 2v20l2-1 2 1 2-1 2 1 2-1 2 1 2-1 2 1V2l-2 1-2-1-2 1-2-1-2 1-2-1-2 1-2-1Z" />
				<path d="M8 8h8" />
				<path d="M8 12h8" />
				<path d="M8 16h5" />
			</svg>
		);
	}
	if (path.includes("/payments")) {
		return (
			<svg {...common}>
				<rect x="2" y="5" width="20" height="14" rx="2" />
				<path d="M2 10h20" />
				<path d="M6 15h4" />
			</svg>
		);
	}
	if (path.includes("/approvals")) {
		return (
			<svg {...common}>
				<path d="M9 11l3 3L22 4" />
				<path d="M21 12v7a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h11" />
			</svg>
		);
	}
	if (path.includes("/support")) {
		return (
			<svg {...common}>
				<path d="M21 15a2 2 0 0 1-2 2H7l-4 4V5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2z" />
				<path d="M9.5 9a2.5 2.5 0 0 1 5 0c0 1.5-2.5 2-2.5 3.5" />
				<path d="M12 16h.01" />
			</svg>
		);
	}
	if (path.includes("/reports")) {
		return (
			<svg {...common}>
				<path d="M3 3v18h18" />
				<path d="M7 15v-4" />
				<path d="M12 15V7" />
				<path d="M17 15v-6" />
			</svg>
		);
	}
	if (path.includes("/alerts")) {
		return (
			<svg {...common}>
				<path d="M10.3 4.3a2 2 0 0 1 3.4 0l7.1 12.2A2 2 0 0 1 19.1 19H4.9a2 2 0 0 1-1.7-2.5Z" />
				<path d="M12 9v4" />
				<path d="M12 16.5h.01" />
			</svg>
		);
	}
	if (path.includes("/audit-logs")) {
		return (
			<svg {...common}>
				<path d="M9 5H7a2 2 0 0 0-2 2v12a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V7a2 2 0 0 0-2-2h-2" />
				<rect x="9" y="3" width="6" height="4" rx="1" />
				<path d="M9 12h6" />
				<path d="M9 16h4" />
			</svg>
		);
	}
	if (path.includes("/settings")) {
		return (
			<svg {...common}>
				<circle cx="12" cy="12" r="3" />
				<path d="M19.4 15a1.7 1.7 0 0 0 .3 1.8l.1.1a2 2 0 1 1-2.8 2.8l-.1-.1a1.7 1.7 0 0 0-1.8-.3 1.7 1.7 0 0 0-1 1.5V21a2 2 0 1 1-4 0v-.2a1.7 1.7 0 0 0-1-1.5 1.7 1.7 0 0 0-1.8.3l-.1.1a2 2 0 1 1-2.8-2.8l.1-.1a1.7 1.7 0 0 0 .3-1.8 1.7 1.7 0 0 0-1.5-1H3a2 2 0 1 1 0-4h.2a1.7 1.7 0 0 0 1.5-1 1.7 1.7 0 0 0-.3-1.8l-.1-.1a2 2 0 1 1 2.8-2.8l.1.1a1.7 1.7 0 0 0 1.8.3h.1a1.7 1.7 0 0 0 1-1.5V3a2 2 0 1 1 4 0v.2a1.7 1.7 0 0 0 1 1.5 1.7 1.7 0 0 0 1.8-.3l.1-.1a2 2 0 1 1 2.8 2.8l-.1.1a1.7 1.7 0 0 0-.3 1.8v.1a1.7 1.7 0 0 0 1.5 1H21a2 2 0 1 1 0 4h-.2a1.7 1.7 0 0 0-1.5 1Z" />
			</svg>
		);
	}
	return (
		<svg {...common}>
			<circle cx="12" cy="8" r="4" />
			<path d="M20 21a8 8 0 1 0-16 0" />
		</svg>
	);
}

export default function Sidebar({ open, onNavigate }: SidebarProps) {
	const { user } = useAuth();
	const { session: devSession } = useDevSession();
	const role = getActiveRole(user?.role ?? null, devSession?.role ?? null);
	if (!role) return null;

	return (
		<aside
			className={`sidebar ${open ? "sidebar--open" : ""}`}
			aria-label="Main navigation"
		>
			<div className="sidebar__brand">
				<span className="sidebar__logo" aria-hidden="true">M</span>
				<div className="sidebar__brand-text">
					<span className="sidebar__brand-name">MDMS</span>
					<span className="sidebar__role">{ROLE_LABELS[role]}</span>
				</div>
			</div>
			<p className="sidebar__section-label">Workspace</p>
			<nav>
				<ul className="sidebar__list">
					{MENUS[role].map((item) => (
						<li key={item.path}>
							<NavLink
								to={item.path}
								onClick={onNavigate}
								className={({ isActive }) =>
									`sidebar__link ${isActive ? "sidebar__link--active" : ""}`
								}
							>
								<SidebarIcon path={item.path} />
								<span>{item.label}</span>
							</NavLink>
						</li>
					))}
				</ul>
			</nav>
		</aside>
	);
}
