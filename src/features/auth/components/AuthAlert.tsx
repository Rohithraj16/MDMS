import type { ReactNode } from "react";

export type AuthAlertVariant = "error" | "success" | "info";

interface AuthAlertProps {
	variant: AuthAlertVariant;
	children: ReactNode;
	onDismiss?: () => void;
	role?: "alert" | "status";
}

function AlertIcon({ variant }: { variant: AuthAlertVariant }) {
	switch (variant) {
		case "error":
			return (
				<svg viewBox="0 0 20 20" fill="none" stroke="currentColor" strokeWidth={1.7} aria-hidden="true">
					<circle cx="10" cy="10" r="7.5" />
					<path d="M10 6.5v4.5M10 13.5h.01" strokeLinecap="round" />
				</svg>
			);
		case "success":
			return (
				<svg viewBox="0 0 20 20" fill="none" stroke="currentColor" strokeWidth={1.7} aria-hidden="true">
					<circle cx="10" cy="10" r="7.5" />
					<path d="M6.8 10.2l2.1 2.1 4.3-4.6" strokeLinecap="round" strokeLinejoin="round" />
				</svg>
			);
		case "info":
			return (
				<svg viewBox="0 0 20 20" fill="none" stroke="currentColor" strokeWidth={1.7} aria-hidden="true">
					<circle cx="10" cy="10" r="7.5" />
					<path d="M10 9v4.5M10 6.5h.01" strokeLinecap="round" />
				</svg>
			);
	}
}

export default function AuthAlert({ variant, children, onDismiss, role }: AuthAlertProps) {
	const resolvedRole = role ?? (variant === "error" ? "alert" : "status");

	return (
		<div className={`auth-alert auth-alert--${variant}`} role={resolvedRole}>
			<span className="auth-alert__icon" aria-hidden="true">
				<AlertIcon variant={variant} />
			</span>
			<span className="auth-alert__body">{children}</span>
			{onDismiss && (
				<button
					type="button"
					className="auth-alert__dismiss"
					onClick={onDismiss}
					aria-label="Dismiss message"
				>
					<svg viewBox="0 0 16 16" fill="none" stroke="currentColor" strokeWidth={1.75} aria-hidden="true">
						<path d="M4.5 4.5l7 7M11.5 4.5l-7 7" strokeLinecap="round" />
					</svg>
				</button>
			)}
		</div>
	);
}
