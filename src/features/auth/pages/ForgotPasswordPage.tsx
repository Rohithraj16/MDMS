import { useState } from "react";
import type { FormEvent } from "react";
import { Link } from "react-router-dom";
import { SubmitButton, useToast } from "../../../components/common";
import { forgotPassword } from "../../../services/authService";
import { getErrorMessage } from "../../../services/http";
import { validateEmail } from "../utils/validators";
import "./AuthPages.css";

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
			toast.success("If an active account exists, we sent reset instructions.");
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
			<div className="auth-page">
				<section className="auth-card auth-card--check-email">
					<h1>Check your email</h1>
					<div className="forgot-password__icon" aria-hidden="true">
						@
					</div>
					<p className="auth-card__subtitle">
						We sent a reset link to <strong>{email.trim()}</strong>
					</p>
					<p className="forgot-password__validity">
						The link is valid for 30 minutes
					</p>
					{error && (
						<p className="auth-error" role="alert">
							{error}
						</p>
					)}
					<SubmitButton
						type="button"
						className="auth-submit"
						isSaving={isSending}
						savingText="Sending..."
						onClick={() => void sendResetLink()}
					>
						Resend email
					</SubmitButton>
					<p className="auth-links">
						<Link to="/login">Back to Login</Link>
					</p>
				</section>
			</div>
		);
	}

	return (
		<div className="auth-page">
			<form className="auth-card" onSubmit={handleSubmit} noValidate>
				<h1>Forgot password</h1>
				<p className="auth-card__subtitle">
					Enter your email and we will send you a reset link.
				</p>

				<div className="auth-field">
					<label htmlFor="email">Email</label>
					<input
						id="email"
						type="email"
						value={email}
						onChange={(e) => {
							setEmail(e.target.value);
							setError("");
						}}
						autoComplete="email"
						aria-invalid={!!error}
					/>
					{error && (
						<p className="auth-error" role="alert">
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
		</div>
	);
}
