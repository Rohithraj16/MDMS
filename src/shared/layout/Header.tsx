import { Link, useNavigate } from "react-router-dom";
import { useAuth } from "../../context";
import { ROLE_LABELS } from "./menuConfig";
import ThemeToggle from "../theme/ThemeToggle";

interface HeaderProps {
	menuOpen: boolean;
	onToggleMenu: () => void;
}

export default function Header({ menuOpen, onToggleMenu }: HeaderProps) {
	const navigate = useNavigate();
	const { user, logout } = useAuth();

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
			<span className="app-header__title">Meter Data Management System</span>
			<div className="app-header__right">
				{user && <span className="app-header__badge">{ROLE_LABELS[user.role]}</span>}
				<ThemeToggle />
				<Link to="/profile">Profile</Link>
				<button
					type="button"
					className="app-header__logout"
					onClick={() => {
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
