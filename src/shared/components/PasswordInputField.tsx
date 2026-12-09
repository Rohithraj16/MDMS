import { useId, useState } from "react";
import { validatePassword } from "../../features/auth/utils/validators";

interface PasswordInputFieldProps {
	label: string;
	value: string;
	onChange: (value: string) => void;
	placeholder?: string;
	autoComplete?: string;
	required?: boolean;
	disabled?: boolean;
	error?: string;
	showStrength?: boolean;
	id?: string;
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

export default function PasswordInputField({
	label,
	value,
	onChange,
	placeholder = "Minimum 8 chars (upper, lower, number, symbol)",
	autoComplete = "new-password",
	required = false,
	disabled = false,
	error = "",
	showStrength = false,
	id,
}: PasswordInputFieldProps) {
	const generatedId = useId();
	const inputId = id ?? generatedId;
	const [visible, setVisible] = useState(false);
	const strength = getPasswordStrength(value);
	const policyMessage = value ? validatePassword(value) : "";

	return (
		<div className="mdms-password-field">
			<label className="mdms-password-field__label" htmlFor={inputId}>
				{label}
				{required ? " *" : ""}
			</label>
			<div className="mdms-password-field__control">
				<input
					id={inputId}
					type={visible ? "text" : "password"}
					value={value}
					onChange={(e) => onChange(e.target.value)}
					placeholder={placeholder}
					autoComplete={autoComplete}
					disabled={disabled}
					aria-invalid={Boolean(error)}
				/>
				<button
					type="button"
					className="mdms-password-field__toggle"
					onClick={() => setVisible((prev) => !prev)}
					disabled={disabled}
					aria-label={visible ? `Hide ${label.toLowerCase()}` : `Show ${label.toLowerCase()}`}
				>
					{visible ? "Hide" : "Show"}
				</button>
			</div>

			{showStrength && value && (
				<div className={`mdms-password-strength mdms-password-strength--${strength.tone}`} aria-live="polite">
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
				<span className="mdms-password-field__error" role="alert">
					{error}
				</span>
			)}
		</div>
	);
}
