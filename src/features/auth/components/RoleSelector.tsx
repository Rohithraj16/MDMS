import { useRef } from "react";
import type { KeyboardEvent } from "react";
import type { UserRole } from "../../../types/auth";

export interface RoleOption {
	value: UserRole;
	label: string;
	caption: string;
}

const AUTH_ROLE_OPTIONS: readonly RoleOption[] = [
	{
		value: "EndUser",
		label: "End User",
		caption: "View usage, bills and alerts",
	},
	{
		value: "ZoneAdmin",
		label: "Zone Admin",
		caption: "Manage meters and users in your zone",
	},
	{
		value: "Enterprise",
		label: "Enterprise Admin",
		caption: "Oversee all zones and reports",
	},
];

interface RoleSelectorProps {
	value: UserRole;
	onChange: (role: UserRole) => void;
	disabled?: boolean;
}

function RoleIcon({ role }: { role: UserRole }) {
	switch (role) {
		case "EndUser":
			return (
				<svg viewBox="0 0 20 20" fill="none" stroke="currentColor" strokeWidth={1.7} aria-hidden="true">
					<path d="M11.2 2.5L5.8 10.5H10l-.8 7 5.4-8h-4.2l.8-7z" strokeLinejoin="round" />
				</svg>
			);
		case "ZoneAdmin":
			return (
				<svg viewBox="0 0 20 20" fill="none" stroke="currentColor" strokeWidth={1.7} aria-hidden="true">
					<path
						d="M10 17.2s5-4.2 5-8.4a5 5 0 1 0-10 0c0 4.2 5 8.4 5 8.4z"
						strokeLinejoin="round"
					/>
					<circle cx="10" cy="8.8" r="1.8" />
				</svg>
			);
		case "Enterprise":
			return (
				<svg viewBox="0 0 20 20" fill="none" stroke="currentColor" strokeWidth={1.7} aria-hidden="true">
					<rect x="3" y="4" width="6.5" height="13" rx="1" />
					<rect x="10.5" y="7.5" width="6.5" height="9.5" rx="1" />
					<path d="M5.5 7.5h1.5M5.5 10.5h1.5M13 10.5h1.5M13 13.5h1.5" strokeLinecap="round" />
				</svg>
			);
	}
}

export default function RoleSelector({ value, onChange, disabled = false }: RoleSelectorProps) {
	const buttonRefs = useRef<(HTMLButtonElement | null)[]>([]);

	const handleKeyDown = (index: number, event: KeyboardEvent<HTMLButtonElement>) => {
		if (disabled) return;

		let nextIndex: number;
		switch (event.key) {
			case "ArrowRight":
			case "ArrowDown":
				nextIndex = (index + 1) % AUTH_ROLE_OPTIONS.length;
				break;
			case "ArrowLeft":
			case "ArrowUp":
				nextIndex = (index - 1 + AUTH_ROLE_OPTIONS.length) % AUTH_ROLE_OPTIONS.length;
				break;
			case "Home":
				nextIndex = 0;
				break;
			case "End":
				nextIndex = AUTH_ROLE_OPTIONS.length - 1;
				break;
			default:
				return;
		}

		event.preventDefault();
		const nextOption = AUTH_ROLE_OPTIONS[nextIndex];
		onChange(nextOption.value);
		buttonRefs.current[nextIndex]?.focus();
	};

	return (
		<div className="auth-role-group">
			<span id="login-role-label" className="auth-role-group__label">
				Account role
			</span>
			<div
				className="auth-role-cards"
				role="radiogroup"
				aria-labelledby="login-role-label"
			>
				{AUTH_ROLE_OPTIONS.map((option, index) => {
					const selected = value === option.value;
					return (
						<button
							key={option.value}
							ref={(el) => {
								buttonRefs.current[index] = el;
							}}
							type="button"
							role="radio"
							aria-checked={selected}
							tabIndex={selected ? 0 : -1}
							disabled={disabled}
							className={selected ? "auth-role-card is-selected" : "auth-role-card"}
							onClick={() => onChange(option.value)}
							onKeyDown={(event) => handleKeyDown(index, event)}
						>
							<span className="auth-role-card__icon" aria-hidden="true">
								<RoleIcon role={option.value} />
							</span>
							<span className="auth-role-card__text">
								<span className="auth-role-card__title">{option.label}</span>
								<span className="auth-role-card__caption">{option.caption}</span>
							</span>
							<span className="auth-role-card__indicator" aria-hidden="true">
								{selected && <span className="auth-role-card__indicator-dot" />}
							</span>
						</button>
					);
				})}
			</div>
		</div>
	);
}
