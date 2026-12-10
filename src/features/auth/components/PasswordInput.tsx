import { useId, useState } from "react";
import { validatePassword } from "../utils/validators";

export interface PasswordInputProps {
	id?: string;
	label: string;
	value: string;
	onChange: (value: string) => void;
	placeholder?: string;
	autoComplete?: string;
	required?: boolean;
	disabled?: boolean;
	error?: string;
	showStrength?: boolean;
}

interface StrengthSummary {
	label: string;
	score: number;
	tone: "weak" | "fair" | "good" | "strong";
}

function getPasswordStrength(value: string): StrengthSummary {
	if (!value) return { label: "Enter password", score: 0, tone: "weak" };
	let checks = 0;
	if (value.length >= 8) checks += 1;
	if (/[A-Z]/.test(value)) checks += 1;
	if (/[a-z]/.test(value)) checks += 1;
	if (/[0-9]/.test(value)) checks += 1;
	if (/[^A-Za-z0-9]/.test(value)) checks += 1;

	if (checks <= 2) return { label: "Weak", score: checks, tone: "weak" };
	if (checks <= 3) return { label: "Fair", score: checks, tone: "fair" };
	if (checks === 4) return { label: "Good", score: checks, tone: "good" };
	return { label: "Strong", score: checks, tone: "strong" };
}

export default function PasswordInput({
	id,
	label,
	value,
	onChange,
	placeholder = "",
	autoComplete = "current-password",
	required = false,
	disabled = false,
	error = "",
	showStrength = false,
}: PasswordInputProps) {
	const generatedId = useId();
	const inputId = id ?? generatedId;
	const errorId = `${inputId}-error`;
	const strengthId = `${inputId}-strength`;
	const [visible, setVisible] = useState(false);

	const strength = getPasswordStrength(value);
	const policyMessage = value ? validatePassword(value) : "";

	const describedByIds = [
		error ? errorId : null,
		showStrength && value ? strengthId : null,
	]
		.filter(Boolean)
		.join(" ") || undefined;

	return (
		<div className="auth-field">
			<label htmlFor={inputId}>
				{label}
				{required ? " *" : ""}
			</label>
			<div className="auth-input-wrap auth-password">
				<span className="auth-input-icon" aria-hidden="true">
					<svg viewBox="0 0 20 20" fill="none" stroke="currentColor" strokeWidth={1.6}>
						<rect x="4" y="9" width="12" height="8.5" rx="2" />
						<path d="M7 9V6.5a3 3 0 1 1 6 0V9" strokeLinecap="round" />
					</svg>
				</span>
				<input
					id={inputId}
					type={visible ? "text" : "password"}
					value={value}
					placeholder={placeholder}
					onChange={(e) => onChange(e.target.value)}
					autoComplete={autoComplete}
					disabled={disabled}
					aria-invalid={Boolean(error)}
					aria-describedby={describedByIds}
				/>
				<button
					type="button"
					className="auth-password__toggle"
					onClick={() => setVisible((prev) => !prev)}
					disabled={disabled}
					aria-label={visible ? `Hide ${label.toLowerCase()}` : `Show ${label.toLowerCase()}`}
					aria-pressed={visible}
				>
					{visible ? "Hide" : "Show"}
				</button>
			</div>

			{showStrength && value && (
				<div
					id={strengthId}
					className={`mdms-password-strength mdms-password-strength--${strength.tone}`}
					aria-live="polite"
				>
					<div className="mdms-password-strength__bars" aria-hidden="true">
						{[1, 2, 3, 4, 5].map((segment) => (
							<span
								key={segment}
								className={
									segment <= strength.score
										? "mdms-password-strength__bar mdms-password-strength__bar--filled"
										: "mdms-password-strength__bar"
								}
							/>
						))}
					</div>
					<span className="mdms-password-strength__text">
						{strength.label}
						{policyMessage ? ` — ${policyMessage}` : " — meets password policy"}
					</span>
				</div>
			)}

			{error && (
				<p id={errorId} className="auth-error" role="alert">
					{error}
				</p>
			)}
		</div>
	);
}
