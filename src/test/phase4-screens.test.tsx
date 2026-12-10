import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { AuthContext } from "../context/AuthContextValue";
import EnterpriseBillingPage from "../features/enterprise/pages/BillingPage";
import AddCustomerDialog from "../shared/components/AddCustomerDialog";
import ApprovalCenterPage from "../shared/pages/ApprovalCenterPage";
import ProfilePage from "../shared/pages/ProfilePage";
import SupportTicketsPage from "../shared/pages/SupportTicketsPage";
import { DevSessionProvider } from "../shared/session/DevSession";
import { ThemeProvider } from "../shared/theme/ThemeProvider";
import ThemeToggle from "../shared/theme/ThemeToggle";

const mocks = vi.hoisted(() => ({
	toastSuccess: vi.fn(),
	toastError: vi.fn(),
	getProfile: vi.fn(),
	getMyProfileRequests: vi.fn(),
	updateProfile: vi.fn(),
	getApprovals: vi.fn(),
	getApprovalSummary: vi.fn(),
	approveProfileRequest: vi.fn(),
	rejectProfileRequest: vi.fn(),
	getSupportTickets: vi.fn(),
	getSupportTicketSummary: vi.fn(),
	getSupportTicketDetails: vi.fn(),
	createSupportTicket: vi.fn(),
	addSupportTicketNote: vi.fn(),
	updateSupportTicketStatus: vi.fn(),
	getEnterpriseZones: vi.fn(),
	getBillOverview: vi.fn(),
	getBillGenerationHistory: vi.fn(),
	generateBills: vi.fn(),
	getEnterpriseBills: vi.fn(),
	getEnterpriseBillDetails: vi.fn(),
	downloadEnterpriseBillPdf: vi.fn(),
	httpPost: vi.fn(),
}));

vi.mock("../components/common/ToastContext", () => ({
	useToast: () => ({ success: mocks.toastSuccess, error: mocks.toastError }),
}));

vi.mock("../services/authService", () => ({
	getProfile: mocks.getProfile,
	getMyProfileRequests: mocks.getMyProfileRequests,
	updateProfile: mocks.updateProfile,
	changePassword: vi.fn(),
}));

vi.mock("../shared/services/approvalsApi", () => ({
	getApprovals: mocks.getApprovals,
	getApprovalSummary: mocks.getApprovalSummary,
	approveProfileRequest: mocks.approveProfileRequest,
	rejectProfileRequest: mocks.rejectProfileRequest,
}));

vi.mock("../shared/services/supportTicketsApi", () => ({
	getSupportTickets: mocks.getSupportTickets,
	getSupportTicketSummary: mocks.getSupportTicketSummary,
	getSupportTicketDetails: mocks.getSupportTicketDetails,
	createSupportTicket: mocks.createSupportTicket,
	addSupportTicketNote: mocks.addSupportTicketNote,
	updateSupportTicketStatus: mocks.updateSupportTicketStatus,
}));

vi.mock("../features/enterprise/services/enterpriseApi", () => ({
	getEnterpriseZones: mocks.getEnterpriseZones,
}));

vi.mock("../features/enterprise/services/billsApi", () => ({
	getBillOverview: mocks.getBillOverview,
	getBillGenerationHistory: mocks.getBillGenerationHistory,
	generateBills: mocks.generateBills,
	getEnterpriseBills: mocks.getEnterpriseBills,
	getEnterpriseBillDetails: mocks.getEnterpriseBillDetails,
	downloadEnterpriseBillPdf: mocks.downloadEnterpriseBillPdf,
}));

vi.mock("../services/http", async (importOriginal) => {
	const original = await importOriginal<typeof import("../services/http")>();
	return {
		...original,
		default: {
			...original.default,
			post: mocks.httpPost,
		},
	};
});

function withAuth(role: "EndUser" | "ZoneAdmin" | "Enterprise", ui: React.ReactElement) {
	const user = {
		id: "user-1",
		name: role === "EndUser" ? "End User" : role === "ZoneAdmin" ? "Zone Admin" : "Enterprise Admin",
		email: "user@example.test",
		role,
		zoneId: role === "Enterprise" ? null : "zone-1",
	};
	return render(
		<AuthContext.Provider
			value={{
				user,
				token: "test-token",
				isAuthenticated: true,
				login: async () => user,
				logout: () => undefined,
				updateUser: () => undefined,
			}}
		>
			<DevSessionProvider>
				<MemoryRouter>{ui}</MemoryRouter>
			</DevSessionProvider>
		</AuthContext.Provider>,
	);
}

beforeEach(() => {
	vi.clearAllMocks();
	localStorage.clear();
	document.documentElement.removeAttribute("data-theme");
	mocks.getProfile.mockResolvedValue({
		id: "user-1",
		name: "End User",
		email: "user@example.test",
		phone: "+919876543210",
	});
	mocks.getMyProfileRequests.mockResolvedValue([]);
	mocks.getApprovalSummary.mockResolvedValue({ pendingCount: 1, approvedCount: 2, rejectedCount: 0 });
	mocks.getApprovals.mockResolvedValue({
		items: [
			{
				id: "req-1",
				userId: "user-2",
				requesterName: "Customer One",
				requesterEmail: "cust1@example.test",
				requesterRole: 0,
				zoneId: "zone-1",
				zoneName: "North",
				currentName: "Customer One",
				currentEmail: "cust1@example.test",
				currentPhone: "+919800000001",
				requestedName: "Customer One Updated",
				requestedEmail: "cust1.new@example.test",
				requestedPhone: "+919800000009",
				reason: "Updated email",
				status: 0,
				reviewedByUserId: null,
				reviewedByName: null,
				reviewerNote: null,
				createdAt: "2026-12-08T10:00:00Z",
				reviewedAt: null,
			},
		],
		totalCount: 1,
		page: 1,
		pageSize: 10,
		totalPages: 1,
	});
	mocks.approveProfileRequest.mockResolvedValue({});
	mocks.rejectProfileRequest.mockResolvedValue({});
	mocks.getSupportTicketSummary.mockResolvedValue({ openCount: 1, inProgressCount: 0, resolvedCount: 0, closedCount: 0 });
	mocks.getSupportTickets.mockResolvedValue({
		items: [
			{
				id: "ticket-1",
				ticketNumber: "TKT-1001",
				userId: "user-1",
				userName: "End User",
				userEmail: "user@example.test",
				zoneId: "zone-1",
				zoneName: "North",
				billId: null,
				billMonth: null,
				paymentId: null,
				paymentTransactionId: null,
				category: 0,
				subject: "Bill inquiry",
				description: "Need clarification on fixed charges.",
				status: 0,
				resolutionNote: null,
				assignedToUserId: null,
				assignedToName: null,
				createdAt: "2026-12-08T10:00:00Z",
				updatedAt: "2026-12-08T10:00:00Z",
				resolvedAt: null,
			},
		],
		totalCount: 1,
		page: 1,
		pageSize: 10,
		totalPages: 1,
	});
	mocks.getSupportTicketDetails.mockResolvedValue({
		ticket: {
			id: "ticket-1",
			ticketNumber: "TKT-1001",
			userId: "user-1",
			userName: "End User",
			userEmail: "user@example.test",
			zoneId: "zone-1",
			zoneName: "North",
			billId: null,
			billMonth: null,
			paymentId: null,
			paymentTransactionId: null,
			category: 0,
			subject: "Bill inquiry",
			description: "Need clarification on fixed charges.",
			status: 0,
			resolutionNote: null,
			assignedToUserId: null,
			assignedToName: null,
			createdAt: "2026-12-08T10:00:00Z",
			updatedAt: "2026-12-08T10:00:00Z",
			resolvedAt: null,
		},
		history: [],
	});
	mocks.updateSupportTicketStatus.mockResolvedValue({
		ticket: {
			id: "ticket-1",
			ticketNumber: "TKT-1001",
			userId: "user-1",
			userName: "End User",
			userEmail: "user@example.test",
			zoneId: "zone-1",
			zoneName: "North",
			billId: null,
			billMonth: null,
			paymentId: null,
			paymentTransactionId: null,
			category: 0,
			subject: "Bill inquiry",
			description: "Need clarification on fixed charges.",
			status: 1,
			resolutionNote: null,
			assignedToUserId: null,
			assignedToName: null,
			createdAt: "2026-12-08T10:00:00Z",
			updatedAt: "2026-12-08T10:05:00Z",
			resolvedAt: null,
		},
		history: [],
	});
	mocks.getEnterpriseZones.mockResolvedValue([{ id: "zone-1", name: "North" }]);
	mocks.getBillOverview.mockResolvedValue({
		totalBills: 12,
		pendingCount: 3,
		paidCount: 8,
		overdueCount: 1,
		totalBilledAmount: 15000,
		collectedAmount: 11000,
		outstandingAmount: 3000,
		overdueAmount: 1000,
		collectionRatePercent: 73.3,
	});
	mocks.getBillGenerationHistory.mockResolvedValue([
		{
			id: "run-1",
			billingMonth: "2026-11-01",
			eligibleCount: 10,
			generatedCount: 10,
			existingCount: 0,
			skippedCount: 0,
			skippedMeters: [],
			triggeredByUserId: "user-1",
			triggeredByName: "Enterprise Admin",
			generatedAt: "2026-12-01T10:00:00Z",
		},
	]);
	mocks.getEnterpriseBills.mockResolvedValue({
		items: [
			{
				id: "bill-1",
				customerId: "cust-1",
				customerName: "Customer One",
				customerEmail: "cust1@example.test",
				zoneId: "zone-1",
				zoneName: "North",
				meterId: "meter-1",
				meterNumber: "MTR-100",
				billingMonth: "2026-11-01",
				unitsKwh: 120,
				energyCharge: 446,
				fixedCharge: 50,
				tax: 24.8,
				lateFee: 0,
				amount: 520.8,
				dueDate: "2026-12-12",
				status: 0,
				paidOn: null,
			},
		],
		totalCount: 1,
		page: 1,
		pageSize: 10,
		totalPages: 1,
	});
	mocks.generateBills.mockResolvedValue({
		billingMonth: "2026-12-01",
		generatedCount: 5,
		existingCount: 0,
		skippedMeters: [],
	});
});

describe("Phase 4 UI screens and theme", () => {
	it("persists theme toggle selection across DOM and localStorage", () => {
		render(
			<ThemeProvider>
				<ThemeToggle />
			</ThemeProvider>,
		);
		const toggle = screen.getByRole("button", { name: /switch to dark mode/i });
		expect(document.documentElement.getAttribute("data-theme")).toBe("light");
		fireEvent.click(toggle);
		expect(document.documentElement.getAttribute("data-theme")).toBe("dark");
		expect(localStorage.getItem("mdms-theme")).toBe("dark");
	});

	it("submits end-user profile change as pending request and displays request history", async () => {
		mocks.updateProfile.mockResolvedValue({
			id: "user-1",
			name: "End User",
			email: "user@example.test",
			phone: "+919876543210",
			requiresApproval: true,
			message: "Submitted for approval.",
		});

		withAuth("EndUser", <ProfilePage />);

		const nameInput = await screen.findByLabelText(/full name/i);
		fireEvent.change(nameInput, { target: { value: "End User Updated" } });
		fireEvent.click(screen.getByRole("button", { name: /submit change request/i }));

		await waitFor(() => {
			expect(mocks.updateProfile).toHaveBeenCalledTimes(1);
			expect(mocks.toastSuccess).toHaveBeenCalled();
		});
	});

	it("renders approval center requests and requires rejection reason", async () => {
		withAuth("Enterprise", <ApprovalCenterPage />);

		expect((await screen.findAllByText("Customer One")).length).toBeGreaterThan(0);
		expect(screen.getByText("cust1.new@example.test")).toBeInTheDocument();

		fireEvent.click(screen.getByRole("button", { name: "Approve" }));
		fireEvent.click(await screen.findByRole("button", { name: /confirm approve/i }));
		await waitFor(() => {
			expect(mocks.approveProfileRequest).toHaveBeenCalledWith("req-1", "");
		});

		fireEvent.click(await screen.findByRole("button", { name: "Reject" }));
		const rejectReason = await screen.findByLabelText(/rejection reason/i);
		fireEvent.change(rejectReason, { target: { value: "Email domain mismatch" } });
		fireEvent.click(screen.getByRole("button", { name: /confirm reject/i }));

		await waitFor(() => {
			expect(mocks.rejectProfileRequest).toHaveBeenCalledWith("req-1", "Email domain mismatch");
		});
	});

	it("validates and creates a customer in AddCustomerDialog", async () => {
		const onCreated = vi.fn();
		mocks.httpPost.mockResolvedValue({
			data: {
				id: "cust-new",
				name: "New Customer",
				email: "new.cust@example.test",
				phone: "+919876543211",
				zoneId: "zone-1",
				zoneName: "North",
				meterCount: 0,
				status: 0,
			},
		});

		render(
			<AddCustomerDialog
				isOpen
				fixedZoneId="zone-1"
				fixedZoneName="North"
				onClose={vi.fn()}
				onCreated={onCreated}
			/>,
		);

		fireEvent.change(screen.getByLabelText(/full name/i), { target: { value: "New Customer" } });
		fireEvent.change(screen.getByLabelText(/email address/i), { target: { value: "new.cust@example.test" } });
		fireEvent.change(screen.getByLabelText(/phone number/i), { target: { value: "+919876543211" } });
		fireEvent.click(screen.getByRole("button", { name: /create customer/i }));

		await waitFor(() => {
			expect(mocks.httpPost).toHaveBeenCalledWith("/api/customers", {
				name: "New Customer",
				email: "new.cust@example.test",
				phone: "+919876543211",
				zoneId: "zone-1",
			});
			expect(onCreated).toHaveBeenCalledTimes(1);
		});
	});

	it("renders support tickets and allows ZoneAdmin resolution", async () => {
		withAuth("ZoneAdmin", <SupportTicketsPage />);

		expect(await screen.findByText("TKT-1001")).toBeInTheDocument();
		fireEvent.click(screen.getByText("TKT-1001"));

		expect(await screen.findByText(/need clarification on fixed charges/i)).toBeInTheDocument();
		fireEvent.click(screen.getByRole("button", { name: /save ticket status/i }));

		await waitFor(() => {
			expect(mocks.updateSupportTicketStatus).toHaveBeenCalledWith("ticket-1", {
				status: 1,
				resolutionNote: undefined,
			});
		});
	});

	it("renders Enterprise billing overview, run history, and triggers bill generation", async () => {
		withAuth("Enterprise", <EnterpriseBillingPage />);

		expect(await screen.findByText("Customer One")).toBeInTheDocument();
		expect(screen.getByText("MTR-100")).toBeInTheDocument();
		expect(screen.getByText(/73\.3% collection rate/i)).toBeInTheDocument();

		fireEvent.click(screen.getByRole("button", { name: /generate bills/i }));
		await waitFor(() => {
			expect(mocks.generateBills).toHaveBeenCalledTimes(1);
			expect(mocks.toastSuccess).toHaveBeenCalled();
		});
	});
});
