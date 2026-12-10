import { useEffect, useState } from "react";
import type { FormEvent } from "react";
import axios from "axios";
import { Link, useLocation, useNavigate } from "react-router-dom";
import { SubmitButton, useToast } from "../../../components/common";
import { useAuth } from "../../../context";
import { useDevSession } from "../../../shared/session/DevSession";
import { rotateNavEpoch } from "../../../shared/session/navHistory";
import { ensureCsrfToken, getErrorMessage } from "../../../services/http";
import { createDevSession } from "../../../services/devSessionService";
import type { AuthUser, UserRole } from "../../../types/auth";
import type { DevRole } from "../../../shared/session/DevSession";
import AuthAlert from "../components/AuthAlert";
import AuthLayout from "../components/AuthLayout";
import PasswordInput from "../components/PasswordInput";
import RoleSelector from "../components/RoleSelector";
import { validateEmail } from "../utils/validators";
import "./AuthPages.css";

const DASHBOARD_PATHS: Record<UserRole, string> = {
	EndUser: "/user/dashboard",
	ZoneAdmin: "/zone/dashboard",
	Enterprise: "/enterprise/dashboard",
};

const DEV_DASHBOARD_PATHS: Record<DevRole, string> = {
	"end-user": "/user/dashboard",
	zone: "/zone/dashboard",
	enterprise: "/enterprise/dashboard",
};

const DEV_ROLE_LABELS: Record<DevRole, string> = {
	"end-user": "seeded end user",
	zone: "seeded zone admin",
	enterprise: "seeded enterprise admin",
};

const ENABLE_DEV_LOGIN =
	import.meta.env.DEV && import.meta.env.VITE_ENABLE_DEV_LOGIN === "true";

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

function getNoticeMessage(state: unknown): string {
	if (typeof state === "object" && state !== null && "notice" in state && typeof state.notice === "string") {
		return state.notice;
	}
	return "";
}

function getLoginErrorMessage(error: unknown): string {
	if (axios.isAxiosError(error)) {
		const responseData: unknown = error.response?.data;
		if (typeof responseData === "object" && responseData !== null) {
			if ("detail" in responseData && typeof responseData.detail === "string") {
				return responseData.detail;
			}
			if ("title" in responseData && typeof responseData.title === "string") {
				return responseData.title;
			}
		}
	}

	return getErrorMessage(error);
}

export default function LoginPage() {
	const navigate = useNavigate();
	const location = useLocation();
	const { user: currentUser, login, logout } = useAuth();
	const { session: devSession, setSession: setDevSession, clearSession: clearDevSession } = useDevSession();
	const toast = useToast();
	const [role, setRole] = useState<UserRole>("EndUser");
	const [email, setEmail] = useState("");
	const [password, setPassword] = useState("");
	const [remember, setRemember] = useState(false);
	const [errors, setErrors] = useState({ email: "", password: "" });
	const [submitError, setSubmitError] = useState("");
	const [isSaving, setIsSaving] = useState(false);
	const [switchingRole, setSwitchingRole] = useState<DevRole | null>(null);

	const noticeMessage = getNoticeMessage(location.state);

	useEffect(() => {
		try {
			window.localStorage.removeItem("mdms_remembered_email");
		} catch {
			// storage unavailable, ignore
		}
		void ensureCsrfToken();
	}, []);

	useEffect(() => {
		const activeRole = devSession
			? DEV_DASHBOARD_PATHS[devSession.role]
			: currentUser
				? DASHBOARD_PATHS[currentUser.role]
				: null;
		if (activeRole) {
			navigate(activeRole, { replace: true });
		}
	}, [currentUser, devSession, navigate]);

	const handleSubmit = async (e: FormEvent<HTMLFormElement>) => {
		e.preventDefault();
		if (isSaving) return;

		const next = {
			email: validateEmail(email),
			password: password.length > 0 ? "" : "Password is required.",
		};
		setErrors(next);
		if (next.email || next.password) return;

		setSubmitError("");
		setIsSaving(true);
		try {
			clearDevSession();
			const user: AuthUser = await login(email.trim(), password, role, remember);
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

	const switchToDevRole = async (devRole: DevRole) => {
		if (isSaving || switchingRole) return;

		setSubmitError("");
		setSwitchingRole(devRole);
		try {
			const session = await createDevSession(devRole);
			logout();
			setDevSession(session);
			rotateNavEpoch();
			toast.success(`Continuing as ${DEV_ROLE_LABELS[devRole]}.`);
			navigate(DEV_DASHBOARD_PATHS[devRole], { replace: true });
		} catch (error) {
			const message = error instanceof Error ? error.message : getErrorMessage(error);
			setSubmitError(message);
			toast.error(message);
		} finally {
			setSwitchingRole(null);
		}
	};

	return (
		<AuthLayout>
			<form className="auth-card" onSubmit={handleSubmit} noValidate>
				<header className="auth-card__header">
					<h1>Welcome back</h1>
					<p className="auth-card__subtitle">Sign in to your MDMS account</p>
				</header>

				{noticeMessage && (
					<AuthAlert variant="success" role="status">
						{noticeMessage}
					</AuthAlert>
				)}

				<RoleSelector
					value={role}
					onChange={(nextRole) => {
						setRole(nextRole);
						setSubmitError("");
					}}
					disabled={isSaving || Boolean(switchingRole)}
				/>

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
								setErrors((current) => ({ ...current, email: "" }));
								setSubmitError("");
							}}
							autoComplete="email"
							aria-invalid={Boolean(errors.email)}
							aria-describedby={errors.email ? "email-error" : undefined}
						/>
					</div>
					{errors.email && (
						<p id="email-error" className="auth-error" role="alert">
							{errors.email}
						</p>
					)}
				</div>

				<PasswordInput
					id="password"
					label="Password"
					value={password}
					placeholder="Enter your password"
					onChange={(value) => {
						setPassword(value);
						setErrors((current) => ({ ...current, password: "" }));
						setSubmitError("");
					}}
					error={errors.password}
					autoComplete="current-password"
				/>

				<div className="auth-row">
					<label className="auth-checkbox">
						<input
							type="checkbox"
							checked={remember}
							onChange={(e) => setRemember(e.target.checked)}
						/>
						<span>Remember me</span>
					</label>
					<Link to="/forgot-password">Forgot password?</Link>
				</div>

				{submitError && (
					<AuthAlert
						variant="error"
						role="alert"
						onDismiss={() => setSubmitError("")}
					>
						{submitError}
					</AuthAlert>
				)}

				<SubmitButton
					type="submit"
					className="auth-submit"
					isSaving={isSaving}
					savingText="Signing in..."
				>
					Sign in
				</SubmitButton>

				{ENABLE_DEV_LOGIN && (
					<div className="auth-links auth-dev-links" aria-label="Development role switcher">
						<p className="auth-dev-links__label">Temporary development access</p>
						<div className="auth-dev-links__list">
							{(["end-user", "zone", "enterprise"] as const).map((devRole, index) => (
								<span key={devRole}>
									{index > 0 && " · "}
									<Link
										to={DEV_DASHBOARD_PATHS[devRole]}
										aria-disabled={Boolean(switchingRole) || isSaving}
										onClick={(event) => {
											event.preventDefault();
											void switchToDevRole(devRole);
										}}
									>
										{switchingRole === devRole ? "Loading..." : DEV_ROLE_LABELS[devRole]}
									</Link>
								</span>
							))}
						</div>
					</div>
				)}
			</form>
		</AuthLayout>
	);
}
