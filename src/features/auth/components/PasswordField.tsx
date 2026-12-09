import { useState } from "react";

interface PasswordFieldProps {
	id: string;
	label: string;
	value: string;
	onChange: (value: string) => void;
	error?: string;
	autoComplete?: string;
}

export default function PasswordField({
	id,
	label,
	value,
	onChange,
	error,
	autoComplete,
}: PasswordFieldProps) {
	const [visible, setVisible] = useState(false);

	return (
		<div className="auth-field">
			<label htmlFor={id}>{label}</label>
			<div className="auth-password">
				<span className="auth-input-icon" aria-hidden="true">♙</span>
				<input
					id={id}
					type={visible ? "text" : "password"}
					value={value}
					onChange={(e) => onChange(e.target.value)}
					autoComplete={autoComplete}
					placeholder="Enter your password"
					aria-invalid={!!error}
					aria-describedby={error ? `${id}-error` : undefined}
				/>
				<button
					type="button"
					className="auth-password__toggle"
					onClick={() => setVisible((v) => !v)}
					aria-label={visible ? "Hide password" : "Show password"}
				>
					{visible ? "Hide" : "Show"}
				</button>
			</div>
			{error && (
				<p className="auth-error" id={`${id}-error`}>
					{error}
				</p>
			)}
		</div>
	);
}
