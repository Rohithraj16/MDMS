import { useEffect, useState } from "react";
import type { FormEvent } from "react";
import axios from "axios";
import { Link, useNavigate, useSearchParams } from "react-router-dom";
import { SubmitButton, useToast } from "../../../components/common";
import { resetPassword, setupAccount, validateResetToken } from "../../../services/authService";
import { getErrorMessage } from "../../../services/http";
import AuthAlert from "../components/AuthAlert";
import AuthLayout from "../components/AuthLayout";
import PasswordInput from "../components/PasswordInput";
import { validateConfirm, validatePassword } from "../utils/validators";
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
	const [isSuccess, setIsSuccess] = useState(false);
	const [tokenStatus, setTokenStatus] = useState<"checking" | "valid" | "invalid">(
		() => {
			if (!token) return "invalid";
			if (mode === "setup") return email ? "valid" : "invalid";
			return "checking";
		},
	);
	const isSetup = mode === "setup";

	useEffect(() => {
		if (isSetup || !token) return;

		let active = true;
		void validateResetToken(token).then((valid) => {
			if (active) {
				setTokenStatus(valid ? "valid" : "invalid");
			}
		});

		return () => {
			active = false;
		};
	}, [isSetup, token]);

	useEffect(() => {
		if (!isSuccess) return;
		const timer = window.setTimeout(() => {
			navigate("/login", {
				replace: true,
				state: {
					notice: isSetup
						? "Your account is ready. You can now sign in."
						: "Your password has been reset. You can now sign in.",
				},
			});
		}, 1200);
		return () => window.clearTimeout(timer);
	}, [isSetup, isSuccess, navigate]);

	const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
		event.preventDefault();
		if (isSaving) return;

		setSubmitError("");
		const nextErrors = {
			password: validatePassword(password),
			confirm: validateConfirm(password, confirm),
		};
		setErrors(nextErrors);
		if (nextErrors.password || nextErrors.confirm || !token || (isSetup && !email)) {
			if (!token || (isSetup && !email)) {
				setTokenStatus("invalid");
			}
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
			setIsSuccess(true);
		} catch (error) {
			const message = getErrorMessage(error);
			if (
				!isSetup &&
				axios.isAxiosError(error) &&
				error.response?.status === 400 &&
				message.toLowerCase().includes("token")
			) {
				setTokenStatus("invalid");
			}
			setSubmitError(message);
			toast.error(message);
		} finally {
			setIsSaving(false);
		}
	};

	if (tokenStatus === "checking") {
		return (
			<AuthLayout>
				<section className="auth-card">
					<header className="auth-card__header">
						<h1>Reset password</h1>
						<p className="auth-card__subtitle" role="status">
							Verifying your reset link...
						</p>
					</header>
				</section>
			</AuthLayout>
		);
	}

	if (tokenStatus === "invalid") {
		return (
			<AuthLayout>
				<section className="auth-card">
					<header className="auth-card__header">
						<h1>{isSetup ? "Setup link unavailable" : "Reset link invalid or expired"}</h1>
						<p className="auth-card__subtitle">
							{isSetup ? "Account invitation" : "Password recovery"}
						</p>
					</header>
					<AuthAlert variant="error" role="alert">
						{isSetup
							? "This account link is incomplete or expired. Contact your administrator."
							: "This password reset link is invalid, expired, or has already been used."}
					</AuthAlert>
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

	if (isSuccess) {
		return (
			<AuthLayout>
				<section className="auth-card">
					<header className="auth-card__header">
						<h1>{isSetup ? "Account ready" : "Password reset"}</h1>
						<p className="auth-card__subtitle">Redirecting you to sign in</p>
					</header>
					<AuthAlert variant="success" role="status">
						{isSetup
							? "Your password has been set. Redirecting to sign in..."
							: "Your password has been reset. Redirecting to sign in..."}
					</AuthAlert>
					<p className="auth-links">
						<Link
							to="/login"
							state={{
								notice: isSetup
									? "Your account is ready. You can now sign in."
									: "Your password has been reset. You can now sign in.",
							}}
						>
							Continue to sign in
						</Link>
					</p>
				</section>
			</AuthLayout>
		);
	}

	return (
		<AuthLayout>
			<form className="auth-card" onSubmit={handleSubmit} noValidate>
				<header className="auth-card__header">
					<h1>{isSetup ? "Set your password" : "Reset password"}</h1>
					<p className="auth-card__subtitle">
						{isSetup
							? "Choose a password to finish setting up your account."
							: "Choose a strong new password for your MDMS account."}
					</p>
					{isSetup && email && <p className="auth-card__email">{email}</p>}
				</header>

				<PasswordInput
					id="new-password"
					label="New password"
					value={password}
					placeholder="Minimum 8 chars (upper, lower, number, symbol)"
					onChange={(value) => {
						setPassword(value);
						setErrors((current) => ({ ...current, password: "" }));
						setSubmitError("");
					}}
					error={errors.password}
					autoComplete="new-password"
					showStrength
					required
				/>

				<PasswordInput
					id="confirm-password"
					label="Confirm password"
					value={confirm}
					placeholder="Re-enter your new password"
					onChange={(value) => {
						setConfirm(value);
						setErrors((current) => ({ ...current, confirm: "" }));
						setSubmitError("");
					}}
					error={errors.confirm}
					autoComplete="new-password"
					required
				/>

				<p className="auth-policy-hint">
					Password policy: at least 8 characters with uppercase, lowercase, a number, and a symbol.
				</p>

				{submitError && (
					<AuthAlert
						variant="error"
						role="alert"
						onDismiss={() => setSubmitError("")}
					>
						{submitError}
					</AuthAlert>
				)}

				<SubmitButton isSaving={isSaving} className="auth-submit" savingText="Saving...">
					{isSetup ? "Set your password" : "Reset password"}
				</SubmitButton>

				<p className="auth-links">
					<Link to="/login">Back to sign in</Link>
				</p>
			</form>
		</AuthLayout>
	);
}
