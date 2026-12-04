import { useEffect, useState } from "react";
import { Outlet } from "react-router-dom";
import Header from "./Header";
import Sidebar from "./Sidebar";
import "./AppLayout.css";

export default function AppLayout() {
	const [menuOpen, setMenuOpen] = useState(false);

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
					<Outlet />
				</main>
			</div>
		</div>
	);
}
