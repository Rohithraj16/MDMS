import { downloadAuthenticatedFile } from "../../../services/download";
import http from "../../../services/http";
import type {
	BillDetailsDto,
	BillListItemDto,
	BillStatusFilter,
	MeterListItemDto,
	MeterReadingDto,
	MeterReadingRange,
} from "../types/billing";
import type { PagedResultDto } from "../types/common";

export type PaymentMethod = "Upi" | "Card" | "NetBanking";
export type PaymentStatus = 0 | 1;
export type PaymentSimulationMode = "Default" | "Success" | "Failure";

export interface PaymentHistoryItemDto {
	id: string;
	billId: string;
	billingMonth: string;
	amount: number;
	method: number;
	status: PaymentStatus;
	transactionId: string;
	createdAt: string;
}

export interface PaymentOutcomeDto {
	succeeded: boolean;
	message: string;
	transactionId: string;
	payment: PaymentHistoryItemDto | null;
}

export async function payBill(
	billId: string,
	method: PaymentMethod,
	simulationMode?: PaymentSimulationMode,
): Promise<PaymentOutcomeDto> {
	const simulationMap: Record<PaymentSimulationMode, number> = { Default: 0, Success: 1, Failure: 2 };
	const { data } = await http.post<PaymentOutcomeDto>("/api/payments", {
		billId,
		method: { Upi: 0, Card: 1, NetBanking: 2 }[method],
		...(simulationMode ? { simulationMode: simulationMap[simulationMode] } : {}),
	});
	return data;
}

export async function getPaymentHistory(
	page = 1,
	pageSize = 20,
	signal?: AbortSignal,
	status?: PaymentStatus,
	method?: 0 | 1 | 2,
): Promise<PagedResultDto<PaymentHistoryItemDto>> {
	const { data } = await http.get<PagedResultDto<PaymentHistoryItemDto>>(
		"/api/payments/history", { params: { page, pageSize, status, method }, signal },
	);
	return data;
}

export async function downloadPaymentReceipt(paymentId: string): Promise<string> {
	return downloadAuthenticatedFile(
		`/api/payments/${encodeURIComponent(paymentId)}/receipt`,
		undefined,
		`receipt-${paymentId}.pdf`,
	);
}

export async function getBills(
	customerId: string,
	page: number,
	pageSize: number,
	status?: BillStatusFilter,
	signal?: AbortSignal,
	search?: string,
): Promise<PagedResultDto<BillListItemDto>> {
	const { data } = await http.get<PagedResultDto<BillListItemDto>>("/api/bills", {
		params: { customerId, page, pageSize, status, search: search?.trim() || undefined },
		signal,
	});
	return data;
}

export async function getBillDetails(
	billId: string,
	signal?: AbortSignal,
): Promise<BillDetailsDto> {
	const { data } = await http.get<BillDetailsDto>(
		`/api/bills/${encodeURIComponent(billId)}`,
		{ signal },
	);
	return data;
}

export async function downloadBillPdf(billId: string): Promise<string> {
	return downloadAuthenticatedFile(`/api/bills/${encodeURIComponent(billId)}/pdf`, undefined, `bill-${billId}.pdf`);
}

export async function getMeters(
	page: number,
	pageSize: number,
	signal?: AbortSignal,
): Promise<PagedResultDto<MeterListItemDto>> {
	const { data } = await http.get<PagedResultDto<MeterListItemDto>>("/api/meters", {
		params: { page, pageSize },
		signal,
	});
	return data;
}

export async function getMeterReadings(
	meterId: string,
	range: MeterReadingRange,
	signal?: AbortSignal,
): Promise<PagedResultDto<MeterReadingDto>> {
	const { data } = await http.get<PagedResultDto<MeterReadingDto>>(
		`/api/meters/${encodeURIComponent(meterId)}/readings`,
		{ params: { range, page: 1, pageSize: 100 }, signal },
	);
	return data;
}

export async function downloadMeterReportCsv(meterId: string, from: string, to: string): Promise<string> {
	return downloadAuthenticatedFile("/api/reports/meter/export", { meterId, from, to }, "meter-report.csv");
}

export async function downloadMeterReportPdf(meterId: string, from: string, to: string): Promise<string> {
	return downloadAuthenticatedFile("/api/reports/meter/export-pdf", { meterId, from, to }, "meter-report.pdf");
}
