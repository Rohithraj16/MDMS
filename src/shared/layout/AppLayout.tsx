import { useEffect, useState } from "react";
import { Outlet, useLocation } from "react-router-dom";
import Header from "./Header";
import Sidebar from "./Sidebar";
import Breadcrumbs from "../components/Breadcrumbs";
import SessionTimeoutMonitor from "../session/SessionTimeoutMonitor";
import { stampCurrentHistoryEpoch } from "../session/navHistory";
import "./AppLayout.css";

export default function AppLayout() {
	const [menuOpen, setMenuOpen] = useState(false);
	const location = useLocation();

	useEffect(() => {
		stampCurrentHistoryEpoch();
	}, [location.pathname, location.search]);

	// Close the mobile menu with the Escape key
	useEffect(() => {
		if (!menuOpen) return;
		const onKey = (e: KeyboardEvent) => {
			if (e.key === "Escape") setMenuOpen(false);
		};
		window.addEventListener("keydown", onKey);
		return () => window.removeEventListener("keydown", onKey);
	}, [menuOpen]);

	return (
		<div className="app-layout">
			<SessionTimeoutMonitor />
			<Sidebar
				open={menuOpen}
				onNavigate={() => setMenuOpen(false)}
			/>
			{menuOpen && (
				<div
					className="app-layout__overlay"
					onClick={() => setMenuOpen(false)}
				/>
			)}
			<div className="app-layout__main">
				<Header
					menuOpen={menuOpen}
					onToggleMenu={() => setMenuOpen((v) => !v)}
				/>
				<main className="app-layout__content">
					<Breadcrumbs />
					<Outlet />
				</main>
			</div>
		</div>
	);
}
