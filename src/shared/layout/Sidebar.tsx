import { NavLink } from "react-router-dom";
import { useAuth } from "../../context";
import { MENUS, ROLE_LABELS } from "./menuConfig";

interface SidebarProps {
	open: boolean;
	onNavigate: () => void;
}

export default function Sidebar({ open, onNavigate }: SidebarProps) {
	const { user } = useAuth();
	if (!user) return null;

	const role = user.role;

	return (
		<aside
			className={`sidebar ${open ? "sidebar--open" : ""}`}
			aria-label="Main navigation"
		>
			<div className="sidebar__brand">
				MDMS
				<span className="sidebar__role">{ROLE_LABELS[role]}</span>
			</div>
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
								{item.label}
							</NavLink>
						</li>
					))}
				</ul>
			</nav>
		</aside>
	);
}
