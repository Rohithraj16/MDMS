import { useState } from "react";
import type { FormEvent } from "react";
import { Link } from "react-router-dom";
import { SubmitButton, useToast } from "../../../components/common";
import { forgotPassword } from "../../../services/authService";
import { getErrorMessage } from "../../../services/http";
import AuthAlert from "../components/AuthAlert";
import AuthLayout from "../components/AuthLayout";
import { validateEmail } from "../utils/validators";
import "./AuthPages.css";

const GENERIC_SUCCESS_MESSAGE =
	"If an account exists for this email, a reset link has been sent.";

export default function ForgotPasswordPage() {
	const [email, setEmail] = useState("");
	const [error, setError] = useState("");
	const [sent, setSent] = useState(false);
	const [isSending, setIsSending] = useState(false);
	const toast = useToast();

	const sendResetLink = async () => {
		if (isSending) return;
		const message = validateEmail(email);
		setError(message);
		if (message) return;

		setError("");
		setIsSending(true);
		try {
			await forgotPassword(email.trim());
			setSent(true);
			toast.success(GENERIC_SUCCESS_MESSAGE);
		} catch (requestError) {
			const requestMessage = getErrorMessage(requestError);
			setError(requestMessage);
			toast.error(requestMessage);
		} finally {
			setIsSending(false);
		}
	};

	const handleSubmit = (e: FormEvent<HTMLFormElement>) => {
		e.preventDefault();
		void sendResetLink();
	};

	if (sent) {
		return (
			<AuthLayout>
				<section className="auth-card auth-card--check-email">
					<header className="auth-card__header">
						<h1>Check your email</h1>
						<p className="auth-card__subtitle">Password recovery instructions</p>
					</header>

					<div className="forgot-password__icon" aria-hidden="true">
						<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth={1.75}>
							<rect x="3" y="5" width="18" height="14" rx="2.5" />
							<path d="M4 7l8 6 8-6" strokeLinecap="round" strokeLinejoin="round" />
						</svg>
					</div>

					<AuthAlert variant="success" role="status">
						{GENERIC_SUCCESS_MESSAGE}
					</AuthAlert>

					<p className="forgot-password__validity">
						Reset links expire in 30 minutes and can only be used once.
					</p>

					{error && (
						<AuthAlert variant="error" role="alert" onDismiss={() => setError("")}>
							{error}
						</AuthAlert>
					)}

					<SubmitButton
						type="button"
						className="auth-submit"
						isSaving={isSending}
						savingText="Sending..."
						onClick={() => void sendResetLink()}
					>
						Resend reset link
					</SubmitButton>
					<p className="auth-links">
						<Link to="/login">Back to sign in</Link>
					</p>
				</section>
			</AuthLayout>
		);
	}

	return (
		<AuthLayout>
			<form className="auth-card" onSubmit={handleSubmit} noValidate>
				<header className="auth-card__header">
					<h1>Forgot password</h1>
					<p className="auth-card__subtitle">
						Enter your account email and we will send you a password reset link.
					</p>
				</header>

				<div className="auth-field">
					<label htmlFor="email">Email</label>
					<div className="auth-input-wrap">
						<span className="auth-input-icon" aria-hidden="true">
							<svg viewBox="0 0 20 20" fill="none" stroke="currentColor" strokeWidth={1.6}>
								<rect x="2.75" y="4.5" width="14.5" height="11" rx="2" />
								<path d="M3.5 5.5l6.5 5 6.5-5" strokeLinecap="round" strokeLinejoin="round" />
							</svg>
						</span>
						<input
							id="email"
							type="email"
							value={email}
							placeholder="you@example.com"
							onChange={(e) => {
								setEmail(e.target.value);
								setError("");
							}}
							autoComplete="email"
							aria-invalid={Boolean(error)}
							aria-describedby={error ? "forgot-email-error" : undefined}
						/>
					</div>
					{error && (
						<p id="forgot-email-error" className="auth-error" role="alert">
							{error}
						</p>
					)}
				</div>

				<SubmitButton
					type="submit"
					className="auth-submit"
					isSaving={isSending}
					savingText="Sending..."
				>
					Send reset link
				</SubmitButton>

				<p className="auth-links">
					<Link to="/login">Back to sign in</Link>
				</p>
			</form>
		</AuthLayout>
	);
}
