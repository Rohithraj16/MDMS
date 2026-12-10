import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { AuthContext } from "../context/AuthContextValue";
import LoginPage from "../features/auth/pages/LoginPage";
import ForgotPasswordPage from "../features/auth/pages/ForgotPasswordPage";
import ResetPasswordPage from "../features/auth/pages/ResetPasswordPage";
import SetupAccountPage from "../features/auth/pages/SetupAccountPage";
import { DevSessionProvider } from "../shared/session/DevSession";
import type { AuthUser, UserRole } from "../types/auth";

const mocks = vi.hoisted(() => ({
	toastSuccess: vi.fn(),
	toastError: vi.fn(),
	login: vi.fn(),
	forgotPassword: vi.fn(),
	validateResetToken: vi.fn(),
	resetPassword: vi.fn(),
	setupAccount: vi.fn(),
	ensureCsrfToken: vi.fn(),
}));

vi.mock("../components/common/ToastContext", () => ({
	useToast: () => ({ success: mocks.toastSuccess, error: mocks.toastError }),
}));

vi.mock("../services/authService", async (importOriginal) => {
	const original = await importOriginal<typeof import("../services/authService")>();
	return {
		...original,
		forgotPassword: mocks.forgotPassword,
		validateResetToken: mocks.validateResetToken,
		resetPassword: mocks.resetPassword,
		setupAccount: mocks.setupAccount,
	};
});

vi.mock("../services/http", async (importOriginal) => {
	const original = await importOriginal<typeof import("../services/http")>();
	return {
		...original,
		ensureCsrfToken: mocks.ensureCsrfToken,
	};
});

function renderLogin(initialUser: AuthUser | null = null, state?: { notice?: string }) {
	return render(
		<AuthContext.Provider
			value={{
				user: initialUser,
				token: null,
				isAuthenticated: Boolean(initialUser),
				isLoading: false,
				login: mocks.login,
				logout: vi.fn(),
				updateUser: vi.fn(),
			}}
		>
			<DevSessionProvider>
				<MemoryRouter initialEntries={[{ pathname: "/login", state }]}>
					<Routes>
						<Route path="/login" element={<LoginPage />} />
						<Route path="/forgot-password" element={<p>Forgot password route</p>} />
						<Route path="/user/dashboard" element={<p>End User Dashboard</p>} />
						<Route path="/zone/dashboard" element={<p>Zone Admin Dashboard</p>} />
						<Route path="/enterprise/dashboard" element={<p>Enterprise Admin Dashboard</p>} />
					</Routes>
				</MemoryRouter>
			</DevSessionProvider>
		</AuthContext.Provider>,
	);
}

beforeEach(() => {
	vi.clearAllMocks();
	mocks.ensureCsrfToken.mockResolvedValue("csrf-token");
	mocks.forgotPassword.mockResolvedValue({
		message: "If an account exists for this email, a reset link has been sent.",
	});
	mocks.validateResetToken.mockResolvedValue(true);
	mocks.resetPassword.mockResolvedValue({ message: "Password reset successfully." });
	mocks.setupAccount.mockResolvedValue({ message: "Account setup completed successfully." });
});

describe("LoginPage", () => {
	it("starts with empty inputs, defaults to End User radiogroup, renders hero content, and hides dev shortcuts", () => {
		renderLogin();

		expect(screen.getByRole("heading", { name: /welcome back/i })).toBeInTheDocument();
		expect(screen.getByText(/smarter metering\. clearer insight\./i)).toBeInTheDocument();

		const emailInput = screen.getByLabelText(/^email$/i) as HTMLInputElement;
		const passwordInput = screen.getByLabelText(/^password$/i) as HTMLInputElement;
		expect(emailInput.value).toBe("");
		expect(passwordInput.value).toBe("");

		expect(screen.getByRole("radiogroup", { name: /account role/i })).toBeInTheDocument();
		expect(screen.getByRole("radio", { name: /end user/i })).toHaveAttribute("aria-checked", "true");
		expect(screen.getByRole("radio", { name: /zone admin/i })).toHaveAttribute("aria-checked", "false");
		expect(screen.getByRole("radio", { name: /enterprise admin/i })).toHaveAttribute("aria-checked", "false");
		expect(screen.queryByText(/temporary development access/i)).not.toBeInTheDocument();
		expect(screen.queryByText(/seeded end user/i)).not.toBeInTheDocument();
	});

	it("supports keyboard arrow navigation on the RoleSelector radiogroup", () => {
		renderLogin();

		const endUserRadio = screen.getByRole("radio", { name: /end user/i });
		const zoneAdminRadio = screen.getByRole("radio", { name: /zone admin/i });
		const enterpriseRadio = screen.getByRole("radio", { name: /enterprise admin/i });

		endUserRadio.focus();
		fireEvent.keyDown(endUserRadio, { key: "ArrowDown" });
		expect(zoneAdminRadio).toHaveAttribute("aria-checked", "true");
		expect(document.activeElement).toBe(zoneAdminRadio);

		fireEvent.keyDown(zoneAdminRadio, { key: "ArrowRight" });
		expect(enterpriseRadio).toHaveAttribute("aria-checked", "true");

		fireEvent.keyDown(enterpriseRadio, { key: "Home" });
		expect(endUserRadio).toHaveAttribute("aria-checked", "true");
	});

	it("validates email and password client-side with aria-describedby and toggles password visibility", async () => {
		renderLogin();

		const passwordInput = screen.getByLabelText(/^password$/i) as HTMLInputElement;
		expect(passwordInput.type).toBe("password");
		fireEvent.click(screen.getByRole("button", { name: /show password/i }));
		expect(passwordInput.type).toBe("text");

		const emailInput = screen.getByLabelText(/^email$/i);
		fireEvent.change(emailInput, { target: { value: "invalid-email" } });
		fireEvent.click(screen.getByRole("button", { name: /sign in/i }));

		expect(await screen.findByText(/enter a valid email address/i)).toBeInTheDocument();
		expect(emailInput).toHaveAttribute("aria-describedby", "email-error");
		expect(screen.getByText(/password is required/i)).toBeInTheDocument();
		expect(passwordInput).toHaveAttribute("aria-describedby", "password-error");
		expect(mocks.login).not.toHaveBeenCalled();
	});

	it.each<[string, UserRole, string, string]>([
		["End User", "EndUser", "End User Dashboard", "enduser@example.test"],
		["Zone Admin", "ZoneAdmin", "Zone Admin Dashboard", "zoneadmin@example.test"],
		["Enterprise Admin", "Enterprise", "Enterprise Admin Dashboard", "enterprise@example.test"],
	])(
		"submits selected role (%s), rememberMe, and redirects to its dashboard",
		async (tabLabel, roleValue, expectedDashboard, email) => {
			mocks.login.mockResolvedValue({
				id: "u-1",
				name: tabLabel,
				email,
				role: roleValue,
				zoneId: roleValue === "Enterprise" ? null : "zone-1",
			});
			renderLogin();

			fireEvent.click(screen.getByRole("radio", { name: new RegExp(tabLabel, "i") }));
			fireEvent.change(screen.getByLabelText(/^email$/i), { target: { value: email } });
			fireEvent.change(screen.getByLabelText(/^password$/i), { target: { value: "StrongPass1!" } });
			fireEvent.click(screen.getByLabelText(/remember me/i));
			fireEvent.click(screen.getByRole("button", { name: /sign in/i }));

			await waitFor(() => {
				expect(mocks.login).toHaveBeenCalledWith(email, "StrongPass1!", roleValue, true);
			});
			expect(await screen.findByText(expectedDashboard)).toBeInTheDocument();
		},
	);

	it("shows dismissible server error alert and post-reset success notice", async () => {
		mocks.login.mockRejectedValue(new Error("Invalid email, password or role"));
		renderLogin(null, { notice: "Your password has been reset. You can now sign in." });

		expect(screen.getByRole("status")).toHaveTextContent(
			"Your password has been reset. You can now sign in.",
		);

		fireEvent.change(screen.getByLabelText(/^email$/i), { target: { value: "user@example.test" } });
		fireEvent.change(screen.getByLabelText(/^password$/i), { target: { value: "WrongPass1!" } });
		fireEvent.click(screen.getByRole("button", { name: /sign in/i }));

		await waitFor(() => {
			expect(mocks.toastError).toHaveBeenCalled();
		});
		const alert = screen.getByRole("alert");
		expect(alert).toBeInTheDocument();

		fireEvent.click(screen.getByRole("button", { name: /dismiss message/i }));
		expect(screen.queryByRole("alert")).not.toBeInTheDocument();
	});
});

describe("ForgotPasswordPage", () => {
	it("validates email and shows generic confirmation message inside AuthLayout", async () => {
		render(
			<MemoryRouter initialEntries={["/forgot-password"]}>
				<Routes>
					<Route path="/forgot-password" element={<ForgotPasswordPage />} />
					<Route path="/login" element={<p>Login route</p>} />
				</Routes>
			</MemoryRouter>,
		);

		expect(screen.getByText(/smarter metering\. clearer insight\./i)).toBeInTheDocument();
		fireEvent.click(screen.getByRole("button", { name: /send reset link/i }));
		expect(await screen.findByText(/email is required/i)).toBeInTheDocument();
		expect(mocks.forgotPassword).not.toHaveBeenCalled();

		fireEvent.change(screen.getByLabelText(/^email$/i), { target: { value: "anyone@example.test" } });
		fireEvent.click(screen.getByRole("button", { name: /send reset link/i }));

		await waitFor(() => {
			expect(mocks.forgotPassword).toHaveBeenCalledWith("anyone@example.test");
		});
		expect(
			await screen.findByText("If an account exists for this email, a reset link has been sent."),
		).toBeInTheDocument();
	});
});

describe("ResetPasswordPage & SetupAccountPage", () => {
	it("shows invalid/expired state when token is missing or invalid", async () => {
		mocks.validateResetToken.mockResolvedValue(false);
		render(
			<MemoryRouter initialEntries={["/reset-password?token=expired-token"]}>
				<Routes>
					<Route path="/reset-password" element={<ResetPasswordPage />} />
					<Route path="/forgot-password" element={<p>Forgot password</p>} />
				</Routes>
			</MemoryRouter>,
		);

		expect(await screen.findByText(/reset link invalid or expired/i)).toBeInTheDocument();
		expect(mocks.validateResetToken).toHaveBeenCalledWith("expired-token");
	});

	it("validates password policy/confirmation and submits valid token reset", async () => {
		mocks.validateResetToken.mockResolvedValue(true);
		render(
			<MemoryRouter initialEntries={["/reset-password?token=valid-raw-token"]}>
				<Routes>
					<Route path="/reset-password" element={<ResetPasswordPage />} />
					<Route path="/login" element={<p>Login route</p>} />
				</Routes>
			</MemoryRouter>,
		);

		const newPasswordInput = await screen.findByLabelText(/^new password \*/i);
		const confirmInput = screen.getByLabelText(/^confirm password \*/i);
		expect(screen.getByText(/password policy:/i)).toBeInTheDocument();

		fireEvent.change(newPasswordInput, { target: { value: "NewStrong1!" } });
		fireEvent.change(confirmInput, { target: { value: "Different1!" } });
		fireEvent.click(screen.getByRole("button", { name: /reset password/i }));

		expect(await screen.findByText(/passwords do not match/i)).toBeInTheDocument();
		expect(mocks.resetPassword).not.toHaveBeenCalled();

		fireEvent.change(confirmInput, { target: { value: "NewStrong1!" } });
		fireEvent.click(screen.getByRole("button", { name: /reset password/i }));

		await waitFor(() => {
			expect(mocks.resetPassword).toHaveBeenCalledWith("valid-raw-token", "NewStrong1!");
		});
		expect(await screen.findByText(/your password has been reset/i)).toBeInTheDocument();
	});

	it("renders Set your password copy for invite/setup links", () => {
		render(
			<MemoryRouter initialEntries={["/setup-account?email=invitee@example.test&token=invite-tok"]}>
				<Routes>
					<Route path="/setup-account" element={<SetupAccountPage />} />
				</Routes>
			</MemoryRouter>,
		);

		expect(screen.getByRole("heading", { name: /set your password/i })).toBeInTheDocument();
		expect(screen.getByText("invitee@example.test")).toBeInTheDocument();
		expect(screen.getByRole("button", { name: /set your password/i })).toBeInTheDocument();
	});
});
