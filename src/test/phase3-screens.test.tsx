import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";
import BillDetailsPage from "../features/end-user/pages/BillDetailsPage";
import PaymentPage from "../features/end-user/pages/PaymentPage";
import ZoneAlertsPage from "../features/zone/pages/AlertsPage";

const mocks = vi.hoisted(() => ({
	toastSuccess: vi.fn(), toastError: vi.fn(),
	getBillDetails: vi.fn(), payBill: vi.fn(), downloadBillPdf: vi.fn(), downloadPaymentReceipt: vi.fn(),
	getZoneAlerts: vi.fn(), updateZoneAlertStatus: vi.fn(),
}));

vi.mock("../components/common/ToastContext", () => ({ useToast: () => ({ success: mocks.toastSuccess, error: mocks.toastError }) }));
vi.mock("../features/end-user/hooks/useActiveCustomerId", () => ({ useActiveCustomerId: () => "customer-1" }));
vi.mock("../features/zone/hooks/useActiveZoneId", () => ({ useActiveZoneId: () => "zone-1" }));
vi.mock("../features/end-user/services/billingApi", () => ({
	getBillDetails: mocks.getBillDetails,
	payBill: mocks.payBill,
	downloadBillPdf: mocks.downloadBillPdf,
	downloadPaymentReceipt: mocks.downloadPaymentReceipt,
}));
vi.mock("../features/zone/services/zoneApi", async (importOriginal) => ({
	...(await importOriginal<typeof import("../features/zone/services/zoneApi")>()),
	getZoneAlerts: mocks.getZoneAlerts,
	updateZoneAlertStatus: mocks.updateZoneAlertStatus,
}));

const bill = {
	id: "bill-1", billingMonth: "2026-11-01", unitsKwh: 100, amount: 417.38,
	dueDate: "2026-12-12", status: 0 as const, paidOn: null,
	days: [{ date: "2026-11-02", reading: 100, consumption: 10, cost: 41.74 }],
	meterId: "meter-1", meterNumber: "MTR-1", energyCharge: 350, fixedCharge: 50, tax: 17.5, lateFee: 0,
};

function renderPayment() {
	return render(<MemoryRouter initialEntries={["/user/bills/bill-1/pay"]}><Routes><Route path="/user/bills/:billId/pay" element={<PaymentPage />} /></Routes></MemoryRouter>);
}

function renderBillDetails() {
	return render(<MemoryRouter initialEntries={["/user/bills/bill-1"]}><Routes><Route path="/user/bills/:billId" element={<BillDetailsPage />} /></Routes></MemoryRouter>);
}

function renderAlerts() { return render(<MemoryRouter><ZoneAlertsPage /></MemoryRouter>); }

beforeEach(() => {
	vi.clearAllMocks();
	mocks.getBillDetails.mockResolvedValue(bill);
	mocks.downloadBillPdf.mockResolvedValue(undefined);
	mocks.downloadPaymentReceipt.mockResolvedValue(undefined);
	mocks.getZoneAlerts.mockResolvedValue({ items: [{ id: "alert-1", title: "High consumption", severity: 2, status: 0, createdAt: "2026-12-08T00:00:00Z", meterNumber: "MTR-1", zoneId: "zone-1", zoneName: "Zone 1", details: "Threshold exceeded" }] });
	mocks.updateZoneAlertStatus.mockResolvedValue({});
});

describe("bill and payment pages", () => {
	it("renders charge breakdown and daily bill costs", async () => {
		renderBillDetails();
		expect(await screen.findByText("Charge breakdown")).toBeInTheDocument();
		expect(screen.getByText("Energy charge")).toBeInTheDocument();
		expect(screen.getByText("MTR-1")).toBeInTheDocument();
	});

	it("shows bill loading state before the detail request resolves", () => {
		mocks.getBillDetails.mockReturnValue(new Promise(() => undefined));
		renderBillDetails();
		expect(screen.getByRole("status")).toHaveTextContent("Loading bill details");
	});

	it("shows failed payment feedback and leaves the retry action available", async () => {
		mocks.payBill.mockResolvedValue({ succeeded: false, message: "Payment was declined. Try again.", transactionId: "tx-fail", payment: null });
		renderPayment();
		fireEvent.click(await screen.findByRole("button", { name: /Pay/ }));
		expect(await screen.findByText("Payment was declined. Try again.")).toBeInTheDocument();
		expect(screen.getByRole("button", { name: /Pay/ })).toBeEnabled();
		expect(mocks.toastSuccess).not.toHaveBeenCalled();
	});

	it("shows successful payment and receipt action", async () => {
		mocks.payBill.mockResolvedValue({ succeeded: true, message: "Payment completed.", transactionId: "tx-ok", payment: { id: "payment-1" } });
		renderPayment();
		fireEvent.click(await screen.findByRole("button", { name: /Pay/ }));
		expect(await screen.findByText("Payment successful")).toBeInTheDocument();
		expect(await screen.findByRole("button", { name: "Download receipt PDF" })).toBeInTheDocument();
	});

	it("keeps the payment method options available", async () => {
		renderPayment();
		expect(await screen.findByText("Choose a payment method")).toBeInTheDocument();
		expect(screen.getByLabelText("UPI")).toBeInTheDocument();
		expect(screen.getByLabelText("Debit or credit card")).toBeInTheDocument();
		expect(screen.getByLabelText("Net banking")).toBeInTheDocument();
	});
});

describe("zone alert lifecycle UI", () => {
	it("requires an action note before making a status change", async () => {
		renderAlerts();
		fireEvent.click(await screen.findByRole("button", { name: "Acknowledge" }));
		expect(mocks.toastError).toHaveBeenCalledWith("Add a note before changing this alert status.");
		expect(mocks.updateZoneAlertStatus).not.toHaveBeenCalled();
	});

	it("submits the note with an acknowledge action", async () => {
		renderAlerts();
		fireEvent.change(await screen.findByLabelText("Action note"), { target: { value: "Inspected meter remotely." } });
		fireEvent.click(screen.getByRole("button", { name: "Acknowledge" }));
		await waitFor(() => expect(mocks.updateZoneAlertStatus).toHaveBeenCalledWith("alert-1", "Acknowledged", "Inspected meter remotely."));
	});

	it("shows the resolved alert state without lifecycle actions", async () => {
		mocks.getZoneAlerts.mockResolvedValue({ items: [{ id: "alert-2", title: "Resolved spike", severity: 1, status: 2, createdAt: "2026-12-08T00:00:00Z", meterNumber: "MTR-2", zoneId: "zone-1", zoneName: "Zone 1" }] });
		renderAlerts();
		expect(await screen.findByText("Resolved spike")).toBeInTheDocument();
		expect(screen.queryByRole("button", { name: "Resolve" })).not.toBeInTheDocument();
	});
});

