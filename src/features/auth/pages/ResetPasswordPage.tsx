import { useEffect, useState } from "react";
import type { FormEvent } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { SubmitButton } from "../../../components/common/SubmitButton";
import { useToast } from "../../../components/common/ToastContext";
import { resetPassword, validateResetToken } from "../../../services/authService";
import { getErrorMessage } from "../../../services/http";
import type { ResetTokenStatus } from "../../../types/auth";
import PasswordField from "../components/PasswordField";
import { validateConfirm, validatePassword } from "../utils/validators";
import "./AuthPages.css";

type TokenState = "checking" | "unavailable" | ResetTokenStatus;

const tokenMessages: Record<Exclude<TokenState, "checking" | "valid">, string> = {
	unavailable: "We could not verify this reset link. Request a new one to continue.",
	expired: "This password reset link has expired. Request a new link to continue.",
	used: "This password reset link has already been used. Request a new link if needed.",
	invalid: "This password reset link is invalid. Request a new link to continue.",
};

export default function ResetPasswordPage() {
	const { token } = useParams();
	const navigate = useNavigate();
	const toast = useToast();
	const [tokenValidation, setTokenValidation] = useState<{
		token: string;
		state: TokenState;
	} | null>(null);
	const [password, setPassword] = useState("");
	const [confirm, setConfirm] = useState("");
	const [errors, setErrors] = useState({ password: "", confirm: "" });
	const [submitError, setSubmitError] = useState("");
	const [isSaving, setIsSaving] = useState(false);

	useEffect(() => {
		let isActive = true;
		if (!token) {
			return () => {
				isActive = false;
			};
		}

		void validateResetToken(token)
			.then((result) => {
				if (isActive) {
					setTokenValidation({
						token,
						state: result.isValid ? "valid" : result.status,
					});
				}
			})
			.catch(() => {
				if (isActive) {
					setTokenValidation({ token, state: "unavailable" });
				}
			});

		return () => {
			isActive = false;
		};
	}, [token]);
	const currentTokenState: TokenState = !token
		? "invalid"
		: tokenValidation?.token === token
			? tokenValidation.state
			: "checking";

	const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
		event.preventDefault();
		setSubmitError("");
		const nextErrors = {
			password: validatePassword(password),
			confirm: validateConfirm(password, confirm),
		};
		setErrors(nextErrors);
		if (nextErrors.password || nextErrors.confirm || !token) {
			return;
		}

		setIsSaving(true);
		try {
			await resetPassword(token, password);
			toast.success("Your password has been reset. You can now sign in.");
			navigate("/login", { replace: true });
		} catch (error) {
			const message = getErrorMessage(error);
			setSubmitError(message);
			toast.error(message);
		} finally {
			setIsSaving(false);
		}
	};

	if (currentTokenState === "checking") {
		return (
			<div className="auth-page">
				<section className="auth-card" aria-live="polite">
					<h1>Checking reset link</h1>
					<p className="auth-card__subtitle">Please wait while we verify your link.</p>
				</section>
			</div>
		);
	}

	if (currentTokenState !== "valid") {
		return (
			<div className="auth-page">
				<section className="auth-card">
					<h1>Reset link unavailable</h1>
					<p className="auth-error" role="alert">
						{tokenMessages[currentTokenState]}
					</p>
					<p className="auth-links">
						<Link to="/forgot-password">Request another reset link</Link>
					</p>
				</section>
			</div>
		);
	}

	return (
		<div className="auth-page">
			<form className="auth-card" onSubmit={handleSubmit} noValidate>
				<h1>Reset password</h1>
				<p className="auth-card__subtitle">Choose a new password with at least 8 characters.</p>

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
				<SubmitButton isSaving={isSaving} className="auth-submit" savingText="Resetting...">
					Reset password
				</SubmitButton>

				<p className="auth-links">
					<Link to="/forgot-password">Back to Forgot password</Link>
				</p>
			</form>
		</div>
	);
}
