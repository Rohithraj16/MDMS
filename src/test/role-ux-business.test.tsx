import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { AuthContext } from "../context/AuthContextValue";
import { RoleRoute } from "../components/common/RoleRoute";
import EndUserDashboardPage from "../features/end-user/pages/DashboardPage";
import AddAdminDialog from "../features/enterprise/components/AddAdminDialog";
import AddMeterDialog from "../features/zone/components/AddMeterDialog";
import DataTable from "../shared/components/DataTable";
import { DevSessionProvider } from "../shared/session/DevSession";
import { getNavEpoch, rotateNavEpoch, stampCurrentHistoryEpoch } from "../shared/session/navHistory";

const testMocks = vi.hoisted(() => ({
	toastSuccess: vi.fn(),
	toastError: vi.fn(),
	getCustomers: vi.fn(),
	getZones: vi.fn(),
	createAdminUser: vi.fn(),
	getDashboard: vi.fn(),
	httpPost: vi.fn(),
	navType: "PUSH" as "POP" | "PUSH" | "REPLACE",
}));

vi.mock("react-router-dom", async (importOriginal) => {
	const actual = await importOriginal<typeof import("react-router-dom")>();
	return {
		...actual,
		useNavigationType: () => testMocks.navType,
	};
});

vi.mock("../components/common/ToastContext", () => ({
	useToast: () => ({ success: testMocks.toastSuccess, error: testMocks.toastError }),
}));

vi.mock("../features/zone/services/zoneApi", async (importOriginal) => {
	const original = await importOriginal<typeof import("../features/zone/services/zoneApi")>();
	return {
		...original,
		getCustomers: testMocks.getCustomers,
	};
});

vi.mock("../features/enterprise/services/zonesApi", () => ({
	getZones: testMocks.getZones,
}));

vi.mock("../features/enterprise/services/usersApi", async (importOriginal) => {
	const original = await importOriginal<typeof import("../features/enterprise/services/usersApi")>();
	return {
		...original,
		createAdminUser: testMocks.createAdminUser,
	};
});

vi.mock("../features/end-user/hooks/useDashboard", () => ({
	useDashboard: () => testMocks.getDashboard(),
}));

vi.mock("../services/http", async (importOriginal) => {
	const original = await importOriginal<typeof import("../services/http")>();
	return {
		...original,
		default: {
			...original.default,
			post: testMocks.httpPost,
		},
	};
});

beforeEach(() => {
	vi.clearAllMocks();
	testMocks.getCustomers.mockResolvedValue({
		items: [
			{
				id: "cust-1",
				name: "One Meter Customer",
				email: "one@example.test",
				phone: "+919876543210",
				zoneId: "zone-1",
				zoneName: "North",
				meterCount: 1,
				status: 0,
			},
			{
				id: "cust-2",
				name: "Two Meter Customer",
				email: "two@example.test",
				phone: "+919876543211",
				zoneId: "zone-1",
				zoneName: "North",
				meterCount: 2,
				status: 0,
			},
		],
		totalCount: 2,
		page: 1,
		pageSize: 100,
		totalPages: 1,
	});
	testMocks.getZones.mockResolvedValue({
		items: [
			{
				id: "zone-1",
				name: "North",
				location: "Bengaluru",
				pincode: "560001",
				description: null,
				adminName: null,
				totalMeters: 0,
				status: 0,
				latitude: 12.97,
				longitude: 77.59,
				version: 1,
			},
		],
		totalCount: 1,
		page: 1,
		pageSize: 100,
		totalPages: 1,
	});
	testMocks.createAdminUser.mockResolvedValue({
		id: "admin-1",
		name: "Meera Rao",
		email: "meera@mdms.local",
		role: 1,
		zoneName: "North",
		status: 0,
	});
	testMocks.getDashboard.mockReturnValue({
		data: {
			userName: "Anjum",
			zoneName: "North",
			currentBill: 1200,
			outstandingBalance: 1200,
			nextDueDate: "2026-12-20",
			currentMonthConsumption: 140,
			latestReadingValue: 540,
			lastPaymentAmount: null,
			lastPaymentPaidOn: null,
			lastSyncedAt: "2026-12-09T10:00:00Z",
			dataSourceMeterNumber: "MTR-A1",
			consumption: [],
			meters: [
				{
					id: "m-1",
					meterNumber: "MTR-A1",
					status: 0,
					lastReading: 540,
					lastReadingAt: "2026-12-09T10:00:00Z",
					deactivatedReason: null,
				},
				{
					id: "m-2",
					meterNumber: "MTR-A2",
					status: 0,
					lastReading: 220,
					lastReadingAt: "2026-12-09T09:00:00Z",
					deactivatedReason: null,
				},
			],
			recentBills: [],
			recentPayments: [],
			recentAlerts: [],
			recentNotifications: [],
			unreadNotifications: 0,
			openMeterAlerts: 0,
			openSupportTickets: 0,
		},
		loading: false,
		error: "",
		retry: vi.fn(),
	});
});

describe("Role-based UX, business rules, and navigation", () => {
	it("enforces two-meter customer limit and shows quota indicator in AddMeterDialog", async () => {
		render(
			<AddMeterDialog isOpen zoneId="zone-1" zoneName="North" onClose={vi.fn()} />,
		);

		expect(await screen.findByText(/customer quota: 1 of 2 meters assigned/i)).toBeInTheDocument();
		const select = screen.getByLabelText(/customer/i);
		expect(screen.getByRole("button", { name: /create meter/i })).not.toBeDisabled();

		fireEvent.change(select, { target: { value: "cust-2" } });
		expect(screen.getByText(/meter limit reached: 2 of 2 meters assigned/i)).toBeInTheDocument();
		expect(screen.getByRole("button", { name: /create meter/i })).toBeDisabled();
	});

	it("validates password policy, show/hide toggle, and creates admin in AddAdminDialog", async () => {
		const onCreated = vi.fn();
		render(<AddAdminDialog isOpen onClose={vi.fn()} onCreated={onCreated} />);

		await waitFor(() => {
			expect(testMocks.getZones).toHaveBeenCalled();
		});

		const passwordInput = screen.getByLabelText(/^password \*/i) as HTMLInputElement;
		expect(passwordInput.type).toBe("password");
		fireEvent.click(screen.getByRole("button", { name: /show password/i }));
		expect(passwordInput.type).toBe("text");

		fireEvent.change(screen.getByLabelText(/full name/i), { target: { value: "Meera Rao" } });
		fireEvent.change(screen.getByLabelText(/email address/i), { target: { value: "meera@mdms.local" } });
		fireEvent.change(screen.getByLabelText(/phone number/i), { target: { value: "+919876543210" } });
		fireEvent.change(passwordInput, { target: { value: "StrongPass1!" } });
		fireEvent.change(screen.getByLabelText(/confirm password \*/i), { target: { value: "Mismatch1!" } });

		fireEvent.click(screen.getByRole("button", { name: /create administrator/i }));
		expect(await screen.findByText(/passwords do not match/i)).toBeInTheDocument();
		expect(testMocks.createAdminUser).not.toHaveBeenCalled();

		fireEvent.change(screen.getByLabelText(/confirm password \*/i), { target: { value: "StrongPass1!" } });
		fireEvent.click(screen.getByRole("button", { name: /create administrator/i }));

		await waitFor(() => {
			expect(testMocks.createAdminUser).toHaveBeenCalledWith({
				name: "Meera Rao",
				email: "meera@mdms.local",
				phone: "+919876543210",
				role: "ZoneAdmin",
				zoneId: "zone-1",
				password: "StrongPass1!",
			});
			expect(onCreated).toHaveBeenCalledTimes(1);
		});
	});

	it("redirects stale cross-session POP navigation to user dashboard instead of Access Denied", () => {
		rotateNavEpoch();
		stampCurrentHistoryEpoch();
		// Rotate epoch to simulate logging out and signing into ZoneAdmin in the same tab
		rotateNavEpoch();
		expect(getNavEpoch()).toBeTruthy();

		testMocks.navType = "POP";

		const zoneUser = {
			id: "za-1",
			name: "Zone Admin",
			email: "za@mdms.local",
			role: "ZoneAdmin" as const,
			zoneId: "zone-1",
		};

		try {
			render(
				<AuthContext.Provider
					value={{
						user: zoneUser,
						token: "tok",
						isAuthenticated: true,
						login: async () => zoneUser,
						logout: () => undefined,
						updateUser: () => undefined,
					}}
				>
					<DevSessionProvider>
						<MemoryRouter initialEntries={["/enterprise/zones"]}>
							<Routes>
								<Route path="/enterprise/zones" element={<RoleRoute role="Enterprise" />}>
									<Route index element={<p>Enterprise zones</p>} />
								</Route>
								<Route path="/zone/dashboard" element={<p>Zone Admin Dashboard</p>} />
								<Route path="/access-denied" element={<p>Access denied</p>} />
							</Routes>
						</MemoryRouter>
					</DevSessionProvider>
				</AuthContext.Provider>,
			);

			expect(screen.getByText("Zone Admin Dashboard")).toBeInTheDocument();
			expect(screen.queryByText("Access denied")).not.toBeInTheDocument();
		} finally {
			testMocks.navType = "PUSH";
		}
	});

	it("renders meter selector and 2-of-2 count on End User Dashboard", () => {
		const endUser = {
			id: "eu-1",
			name: "Anjum",
			email: "anjum@example.test",
			role: "EndUser" as const,
			zoneId: "zone-1",
		};

		render(
			<AuthContext.Provider
				value={{
					user: endUser,
					token: "tok",
					isAuthenticated: true,
					login: async () => endUser,
					logout: () => undefined,
					updateUser: () => undefined,
				}}
			>
				<DevSessionProvider>
					<MemoryRouter>
						<EndUserDashboardPage />
					</MemoryRouter>
				</DevSessionProvider>
			</AuthContext.Provider>,
		);

		expect(screen.getByText(/my meters \(2 of 2 assigned\)/i)).toBeInTheDocument();
		const selector = screen.getByLabelText(/select assigned meter/i) as HTMLSelectElement;
		fireEvent.change(selector, { target: { value: "m-2" } });
		expect(selector.value).toBe("m-2");
	});

	it("renders DataTable inside responsive wrapper with column widths and cell tooltips", () => {
		const rows = [{ id: "1", label: "North Zone Consumer One" }];
		const { container } = render(
			<DataTable
				data={rows}
				columns={[{ key: "label", header: "Customer", width: "220px" }]}
				getRowKey={(r) => r.id}
			/>,
		);

		expect(container.querySelector(".data-table__wrap")).toBeTruthy();
		const cell = screen.getByText("North Zone Consumer One");
		expect(cell).toHaveAttribute("title", "North Zone Consumer One");
		expect(cell).toHaveStyle({ width: "220px" });
	});
});
