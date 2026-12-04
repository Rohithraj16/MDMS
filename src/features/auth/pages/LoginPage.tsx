import { useState } from "react";
import type { FormEvent } from "react";
import axios from "axios";
import { Link, useLocation, useNavigate } from "react-router-dom";
import { SubmitButton, useToast } from "../../../components/common";
import { useAuth } from "../../../context";
import { getErrorMessage } from "../../../services/http";
import type { AuthUser, UserRole } from "../../../types/auth";
import PasswordField from "../components/PasswordField";
import { validateEmail } from "../utils/validators";
import "./AuthPages.css";

const REMEMBER_KEY = "mdms_remembered_email";

function getRememberedEmail(): string {
	try {
		return localStorage.getItem(REMEMBER_KEY) ?? "";
	} catch {
		return "";
	}
}

const DASHBOARD_PATHS: Record<UserRole, string> = {
	EndUser: "/user/dashboard",
	ZoneAdmin: "/zone/dashboard",
	Enterprise: "/enterprise/dashboard",
};

function getRoleArea(pathname: string): UserRole | null {
	const firstSegment = pathname.split("/")[1];
	switch (firstSegment) {
		case "user":
			return "EndUser";
		case "zone":
			return "ZoneAdmin";
		case "enterprise":
			return "Enterprise";
		default:
			return null;
	}
}

function getReturnPath(state: unknown, role: UserRole): string | null {
	if (typeof state !== "object" || state === null || !("from" in state)) {
		return null;
	}

	const from = state.from;
	if (typeof from !== "object" || from === null || !("pathname" in from)) {
		return null;
	}

	const { pathname, search, hash } = from as {
		pathname: unknown;
		search?: unknown;
		hash?: unknown;
	};
	if (typeof pathname !== "string" || !pathname.startsWith("/") || pathname.startsWith("//")) {
		return null;
	}

	const destination = new URL(pathname, "https://mdms.invalid");
	if (destination.origin !== "https://mdms.invalid") {
		return null;
	}

	const safePath = destination.pathname;
	if (safePath !== "/profile" && getRoleArea(safePath) !== role) {
		return null;
	}

	return `${safePath}${typeof search === "string" ? search : ""}${typeof hash === "string" ? hash : ""}`;
}

function getLoginErrorMessage(error: unknown): string {
	if (axios.isAxiosError(error)) {
		const responseData: unknown = error.response?.data;
		if (typeof responseData === "object" && responseData !== null) {
			if ("errorCode" in responseData && typeof responseData.errorCode === "string") {
				switch (responseData.errorCode) {
					case "AUTH_UNKNOWN_EMAIL":
						return "No account was found with that email address.";
					case "AUTH_WRONG_PASSWORD":
						return "The password is incorrect. Please try again.";
					case "AUTH_ACCOUNT_DEACTIVATED":
						return "This account has been deactivated. Contact your administrator.";
				}
			}

			if ("message" in responseData && typeof responseData.message === "string") {
				return responseData.message;
			}
		}
	}

	return getErrorMessage(error);
}

export default function LoginPage() {
	const navigate = useNavigate();
	const location = useLocation();
	const { login } = useAuth();
	const toast = useToast();
	const [email, setEmail] = useState(getRememberedEmail);
	const [password, setPassword] = useState("");
	const [remember, setRemember] = useState(() => getRememberedEmail() !== "");
	const [errors, setErrors] = useState({ email: "", password: "" });
	const [submitError, setSubmitError] = useState("");
	const [isSaving, setIsSaving] = useState(false);

	const handleSubmit = async (e: FormEvent<HTMLFormElement>) => {
		e.preventDefault();
		if (isSaving) return;

		const next = {
			email: validateEmail(email),
			password: password.length > 0 ? "" : "Password is required.",
		};
		setErrors(next);
		if (next.email || next.password) return;

		// Only the email is remembered, never the password
		try {
			if (remember) localStorage.setItem(REMEMBER_KEY, email.trim());
			else localStorage.removeItem(REMEMBER_KEY);
		} catch {
			// storage unavailable, ignore
		}

		setSubmitError("");
		setIsSaving(true);
		try {
			const user: AuthUser = await login(email.trim(), password);
			const returnPath = getReturnPath(location.state, user.role);
			toast.success("Signed in successfully.");
			navigate(returnPath ?? DASHBOARD_PATHS[user.role], { replace: true });
		} catch (error) {
			const message = getLoginErrorMessage(error);
			setSubmitError(message);
			toast.error(message);
		} finally {
			setIsSaving(false);
		}
	};

	return (
		<div className="auth-page">
			<form className="auth-card" onSubmit={handleSubmit} noValidate>
				<h1>Sign in</h1>
				<p className="auth-card__subtitle">Meter Data Management System</p>

				<div className="auth-field">
					<label htmlFor="email">Email</label>
					<input
						id="email"
						type="email"
						value={email}
						onChange={(e) => {
							setEmail(e.target.value);
							setErrors((current) => ({ ...current, email: "" }));
							setSubmitError("");
						}}
						autoComplete="email"
						aria-invalid={!!errors.email}
					/>
					{errors.email && (
						<p className="auth-error" role="alert">
							{errors.email}
						</p>
					)}
				</div>

				<PasswordField
					id="password"
					label="Password"
					value={password}
					onChange={(value) => {
						setPassword(value);
						setErrors((current) => ({ ...current, password: "" }));
						setSubmitError("");
					}}
					error={errors.password}
					autoComplete="current-password"
				/>
				{submitError && (
					<p className="auth-error" role="alert">
						{submitError}
					</p>
				)}

				<div className="auth-row">
					<label>
						<input
							type="checkbox"
							checked={remember}
							onChange={(e) => setRemember(e.target.checked)}
						/>
						Remember me
					</label>
					<Link to="/forgot-password">Forgot password?</Link>
				</div>

				<SubmitButton type="submit" className="auth-submit" isSaving={isSaving}>
					Sign in
				</SubmitButton>
			</form>
		</div>
	);
}
