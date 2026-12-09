import { useState } from "react";
import type { FormEvent } from "react";
import { Link, useNavigate, useSearchParams } from "react-router-dom";
import { SubmitButton, useToast } from "../../../components/common";
import { resetPassword, setupAccount } from "../../../services/authService";
import { getErrorMessage } from "../../../services/http";
import PasswordField from "../components/PasswordField";
import { validateConfirm, validatePassword } from "../utils/validators";
import AuthLayout from "../components/AuthLayout";
import "./AuthPages.css";

interface PasswordTokenPageProps {
	mode: "reset" | "setup";
}

export default function PasswordTokenPage({ mode }: PasswordTokenPageProps) {
	const [searchParams] = useSearchParams();
	const email = searchParams.get("email") ?? "";
	const token = searchParams.get("token") ?? "";
	const navigate = useNavigate();
	const toast = useToast();
	const [password, setPassword] = useState("");
	const [confirm, setConfirm] = useState("");
	const [errors, setErrors] = useState({ password: "", confirm: "" });
	const [submitError, setSubmitError] = useState("");
	const [isSaving, setIsSaving] = useState(false);
	const isSetup = mode === "setup";

	const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
		event.preventDefault();
		setSubmitError("");
		const nextErrors = {
			password: validatePassword(password),
			confirm: validateConfirm(password, confirm),
		};
		setErrors(nextErrors);
		if (nextErrors.password || nextErrors.confirm || (isSetup && !email) || !token) {
			if ((isSetup && !email) || !token) setSubmitError("This account link is incomplete or invalid.");
			return;
		}

		setIsSaving(true);
		try {
			if (isSetup) {
				await setupAccount(email, token, password);
				toast.success("Your account is ready. You can now sign in.");
			} else {
				await resetPassword(token, password);
				toast.success("Your password has been reset. You can now sign in.");
			}
			navigate("/login", { replace: true });
		} catch (error) {
			const message = getErrorMessage(error);
			setSubmitError(message);
			toast.error(message);
		} finally {
			setIsSaving(false);
		}
	};

	if ((isSetup && !email) || !token) {
		return (
			<AuthLayout>
				<section className="auth-card">
					<h1>{isSetup ? "Setup link unavailable" : "Reset link unavailable"}</h1>
					<p className="auth-error" role="alert">
						This account link is incomplete. Request a new link or contact your
						administrator.
					</p>
					<p className="auth-links">
						{isSetup ? (
							<Link to="/login">Back to sign in</Link>
						) : (
							<Link to="/forgot-password">Request another reset link</Link>
						)}
					</p>
				</section>
			</AuthLayout>
		);
	}

	return (
		<AuthLayout>
			<form className="auth-card" onSubmit={handleSubmit} noValidate>
				<h1>{isSetup ? "Set up your account" : "Set a new password"}</h1>
				<p className="auth-card__subtitle">
					{isSetup
						? "Choose a password to finish setting up your account."
						: "Choose a new password for your account."}
				</p>
				<p className="auth-card__subtitle">Use at least 10 characters with an uppercase letter, lowercase letter, and number.</p>
				{email && <p className="auth-card__subtitle">{email}</p>}

				<PasswordField
					id="new-password"
					label="New password"
					value={password}
					onChange={(value) => {
						setPassword(value);
						setSubmitError("");
					}}
					error={errors.password}
					autoComplete="new-password"
				/>
				<PasswordField
					id="confirm-password"
					label="Confirm password"
					value={confirm}
					onChange={(value) => {
						setConfirm(value);
						setSubmitError("");
					}}
					error={errors.confirm}
					autoComplete="new-password"
				/>

				{submitError && (
					<p className="auth-error" role="alert">
						{submitError}
					</p>
				)}
				<SubmitButton isSaving={isSaving} className="auth-submit" savingText="Saving...">
					{isSetup ? "Set password" : "Reset password"}
				</SubmitButton>

				<p className="auth-links">
					<Link to="/login">Back to sign in</Link>
				</p>
			</form>
		</AuthLayout>
	);
}
