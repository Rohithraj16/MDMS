import { useEffect, useState } from "react";
import type { FormEvent } from "react";
import axios from "axios";
import { Link, useLocation, useNavigate } from "react-router-dom";
import { SubmitButton, useToast } from "../../../components/common";
import { useAuth } from "../../../context";
import { useDevSession } from "../../../shared/session/DevSession";
import { rotateNavEpoch } from "../../../shared/session/navHistory";
import { getErrorMessage } from "../../../services/http";
import { createDevSession } from "../../../services/devSessionService";
import type { AuthUser, UserRole } from "../../../types/auth";
import type { DevRole } from "../../../shared/session/DevSession";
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
	const [email, setEmail] = useState(getRememberedEmail);
	const [password, setPassword] = useState("");
	const [remember, setRemember] = useState(() => getRememberedEmail() !== "");
	const [errors, setErrors] = useState({ email: "", password: "" });
	const [submitError, setSubmitError] = useState("");
	const [isSaving, setIsSaving] = useState(false);
	const [switchingRole, setSwitchingRole] = useState<DevRole | null>(null);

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
			clearDevSession();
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

	const switchToDevRole = async (role: DevRole) => {
		if (isSaving || switchingRole) return;

		setSubmitError("");
		setSwitchingRole(role);
		try {
			const session = await createDevSession(role);
			logout();
			setDevSession(session);
			rotateNavEpoch();
			toast.success(`Continuing as ${DEV_ROLE_LABELS[role]}.`);
			navigate(DEV_DASHBOARD_PATHS[role], { replace: true });
		} catch (error) {
			const message = error instanceof Error ? error.message : getErrorMessage(error);
			setSubmitError(message);
			toast.error(message);
		} finally {
			setSwitchingRole(null);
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
				{import.meta.env.DEV && (
					<div className="auth-links" aria-label="Development role switcher">
						<p>Temporary development access</p>
						{(["end-user", "zone", "enterprise"] as const).map((role, index) => (
							<span key={role}>
								{index > 0 && " · "}
								<Link
									to={DEV_DASHBOARD_PATHS[role]}
									aria-disabled={Boolean(switchingRole) || isSaving}
									onClick={(event) => {
										event.preventDefault();
										void switchToDevRole(role);
									}}
								>
									{switchingRole === role ? "Loading..." : DEV_ROLE_LABELS[role]}
								</Link>
							</span>
						))}
					</div>
				)}
			</form>
		</div>
	);
}
