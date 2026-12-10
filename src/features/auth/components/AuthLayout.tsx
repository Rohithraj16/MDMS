import { useContext } from "react";
import type { ReactNode } from "react";
import { ThemeContext } from "../../../shared/theme/ThemeContext";
import ThemeToggle from "../../../shared/theme/ThemeToggle";

interface AuthLayoutProps {
	children: ReactNode;
}

const HERO_FEATURES = [
	{
		id: "consumption",
		label: "Real-time consumption",
		description: "Track hourly, daily and monthly kWh load profiles",
	},
	{
		id: "zones",
		label: "Zone-wise monitoring",
		description: "Isolate feeders, meters and field alerts by zone",
	},
	{
		id: "billing",
		label: "Bills and alerts",
		description: "Automated tariff statements and threshold notices",
	},
] as const;

const HERO_CHIPS = ["Live readings", "Multi-zone", "Role-based access"] as const;

function BrandMark() {
	return (
		<svg
			className="auth-brand-mark"
			viewBox="0 0 36 36"
			fill="none"
			aria-hidden="true"
			focusable="false"
		>
			<rect width="36" height="36" rx="10" fill="url(#mdmsLogoGrad)" />
			<path
				d="M19.5 7.5L11 19.5h6.5L16.5 28.5L25 16.5h-6.5l1-9z"
				fill="#ffffff"
				stroke="#fde68a"
				strokeWidth="0.75"
				strokeLinejoin="round"
			/>
			<defs>
				<linearGradient id="mdmsLogoGrad" x1="0" y1="0" x2="36" y2="36" gradientUnits="userSpaceOnUse">
					<stop stopColor="#2563eb" />
					<stop offset="1" stopColor="#0d9488" />
				</linearGradient>
			</defs>
		</svg>
	);
}

function FeatureIcon({ id }: { id: (typeof HERO_FEATURES)[number]["id"] }) {
	switch (id) {
		case "consumption":
			return (
				<svg viewBox="0 0 20 20" fill="none" stroke="currentColor" strokeWidth={1.75} aria-hidden="true">
					<path d="M2.5 13.5l4-4 3 3 5-6 3 2.5" strokeLinecap="round" strokeLinejoin="round" />
					<path d="M2.5 17h15" strokeLinecap="round" />
				</svg>
			);
		case "zones":
			return (
				<svg viewBox="0 0 20 20" fill="none" stroke="currentColor" strokeWidth={1.75} aria-hidden="true">
					<path
						d="M10 17.5s5.5-4.5 5.5-9a5.5 5.5 0 1 0-11 0c0 4.5 5.5 9 5.5 9z"
						strokeLinecap="round"
						strokeLinejoin="round"
					/>
					<circle cx="10" cy="8.5" r="2" />
				</svg>
			);
		case "billing":
			return (
				<svg viewBox="0 0 20 20" fill="none" stroke="currentColor" strokeWidth={1.75} aria-hidden="true">
					<path
						d="M5 3.5h10a1.5 1.5 0 0 1 1.5 1.5v11.5l-2.5-1.5-2 1.5-2-1.5-2 1.5-2-1.5L3.5 16.5V5A1.5 1.5 0 0 1 5 3.5z"
						strokeLinejoin="round"
					/>
					<path d="M7 8h6M7 11h4" strokeLinecap="round" />
				</svg>
			);
	}
}

export default function AuthLayout({ children }: AuthLayoutProps) {
	const themeContext = useContext(ThemeContext);

	return (
		<div className="auth-shell">
			<aside className="auth-hero" aria-label="MDMS platform overview">
				<div className="auth-hero__backdrop" aria-hidden="true">
					<svg
						className="auth-hero__grid"
						viewBox="0 0 800 900"
						preserveAspectRatio="xMidYMid slice"
						fill="none"
					>
						<defs>
							<pattern id="mdmsGrid" width="44" height="44" patternUnits="userSpaceOnUse">
								<path d="M 44 0 L 0 0 0 44" stroke="rgba(148, 163, 184, 0.1)" strokeWidth="1" />
							</pattern>
							<linearGradient id="pulseFill" x1="0" y1="0" x2="0" y2="1">
								<stop offset="0%" stopColor="#14b8a6" stopOpacity="0.24" />
								<stop offset="100%" stopColor="#0ea5e9" stopOpacity="0" />
							</linearGradient>
							<linearGradient id="pulseStroke" x1="0" y1="0" x2="1" y2="0">
								<stop offset="0%" stopColor="#38bdf8" />
								<stop offset="55%" stopColor="#2dd4bf" />
								<stop offset="100%" stopColor="#f59e0b" />
							</linearGradient>
						</defs>
						<rect width="800" height="900" fill="url(#mdmsGrid)" />
						<path
							d="M0 700 L110 665 L195 685 L285 605 L360 635 L455 545 L535 580 L635 485 L715 520 L800 450 L800 900 L0 900 Z"
							fill="url(#pulseFill)"
						/>
						<path
							className="auth-hero__wave"
							d="M0 700 L110 665 L195 685 L285 605 L360 635 L455 545 L535 580 L635 485 L715 520 L800 450"
							stroke="url(#pulseStroke)"
							strokeWidth="2.5"
							strokeLinecap="round"
							strokeLinejoin="round"
						/>
						<path
							className="auth-hero__pulse"
							d="M0 700 L110 665 L195 685 L285 605 L360 635 L455 545 L535 580 L635 485 L715 520 L800 450"
							stroke="#fbbf24"
							strokeWidth="3"
							strokeLinecap="round"
							strokeLinejoin="round"
						/>
						<circle className="auth-hero__node" cx="285" cy="605" r="4.5" fill="#38bdf8" />
						<circle className="auth-hero__node auth-hero__node--teal" cx="455" cy="545" r="5" fill="#2dd4bf" />
						<circle className="auth-hero__node auth-hero__node--amber" cx="635" cy="485" r="5" fill="#f59e0b" />
					</svg>
				</div>

				<div className="auth-hero__content">
					<div className="auth-hero__brand">
						<BrandMark />
						<div>
							<span className="auth-hero__brand-code">MDMS</span>
							<p className="auth-hero__brand-name">Meter Data Management System</p>
						</div>
					</div>

					<div className="auth-hero__copy">
						<h2 className="auth-hero__headline">Smarter metering. Clearer insight.</h2>
						<p className="auth-hero__subtitle">
							Monitor consumption, manage zones and control billing from one platform
						</p>
					</div>

					<ul className="auth-hero__features">
						{HERO_FEATURES.map((feature) => (
							<li key={feature.id} className="auth-hero__feature">
								<span className="auth-hero__feature-icon" aria-hidden="true">
									<FeatureIcon id={feature.id} />
								</span>
								<div>
									<strong>{feature.label}</strong>
									<span>{feature.description}</span>
								</div>
							</li>
						))}
					</ul>

					<div className="auth-hero__chips" aria-label="Platform capabilities">
						{HERO_CHIPS.map((chip) => (
							<span key={chip} className="auth-hero__chip">
								<span className="auth-hero__chip-dot" aria-hidden="true" />
								{chip}
							</span>
						))}
					</div>
				</div>
			</aside>

			<main className="auth-main">
				<div className="auth-mobile-header">
					<div className="auth-mobile-header__brand">
						<BrandMark />
						<div>
							<span className="auth-mobile-header__code">MDMS</span>
							<span className="auth-mobile-header__name">Meter Data Management System</span>
						</div>
					</div>
					{themeContext && <ThemeToggle />}
				</div>

				{themeContext && (
					<div className="auth-desktop-theme">
						<ThemeToggle />
					</div>
				)}

				<div className="auth-card-wrap">
					{children}
					<footer className="auth-footer">
						<span className="auth-footer__security">
							<svg viewBox="0 0 16 16" fill="none" stroke="currentColor" strokeWidth={1.5} aria-hidden="true">
								<path
									d="M8 1.5l5 2v4.2c0 3.2-2.1 5.6-5 6.8-2.9-1.2-5-3.6-5-6.8V3.5l5-2z"
									strokeLinejoin="round"
								/>
								<path d="M6 8.2l1.4 1.4 2.8-3" strokeLinecap="round" strokeLinejoin="round" />
							</svg>
							Protected by role-based access
						</span>
						<span className="auth-footer__meta">© 2026 MDMS · v2.0</span>
					</footer>
				</div>
			</main>
		</div>
	);
}
