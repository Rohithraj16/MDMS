import { useState } from "react";
import type { FormEvent } from "react";
import { Link } from "react-router-dom";
import { SubmitButton, useToast } from "../../../components/common";
import { forgotPassword } from "../../../services/authService";
import { validateEmail } from "../utils/validators";
import AuthLayout from "../components/AuthLayout";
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
			toast.success("If an account exists for this email, a reset link has been sent.");
		} catch {
			setSent(true);
			toast.success("If an account exists for this email, a reset link has been sent.");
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
					<h1>Check your email</h1>
					<div className="forgot-password__icon" aria-hidden="true">
						@
					</div>
					<p className="auth-card__subtitle">
						If an account exists for this email, a reset link has been sent.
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
			</AuthLayout>
		);
	}

	return (
		<AuthLayout>
			<form className="auth-card" onSubmit={handleSubmit} noValidate>
				<h1>Forgot your password?</h1>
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
		</AuthLayout>
	);
}
