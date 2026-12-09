import http from "../../../services/http";
import { downloadAuthenticatedFile } from "../../../services/download";
import type { BillDetailsDto, BillStatusFilter } from "../../end-user/types/billing";
import type { PagedResultDto } from "../types/common";

export interface SkippedMeterDto {
	meterId: string;
	meterNumber: string;
	reason: string;
}

export interface BillGenerationResult {
	billingMonth: string;
	generatedCount: number;
	existingCount: number;
	skippedMeters: SkippedMeterDto[];
	eligibleCount?: number;
	generatedAt?: string | null;
}

export interface BillGenerationRunDto {
	id: string;
	billingMonth: string;
	eligibleCount: number;
	generatedCount: number;
	existingCount: number;
	skippedCount: number;
	skippedMeters: SkippedMeterDto[];
	triggeredByUserId: string | null;
	triggeredByName: string | null;
	generatedAt: string;
}

export interface BillOverviewDto {
	totalBills: number;
	pendingCount: number;
	paidCount: number;
	overdueCount: number;
	totalBilledAmount: number;
	collectedAmount: number;
	outstandingAmount: number;
	overdueAmount: number;
	collectionRatePercent: number;
}

export interface EnterpriseBillListItemDto {
	id: string;
	customerId: string;
	customerName: string;
	customerEmail: string;
	zoneId: string | null;
	zoneName: string | null;
	meterId: string | null;
	meterNumber: string | null;
	billingMonth: string;
	unitsKwh: number;
	energyCharge: number;
	fixedCharge: number;
	tax: number;
	lateFee: number;
	amount: number;
	dueDate: string;
	status: 0 | 1 | 2;
	paidOn: string | null;
}

export async function generateBills(billingMonth: string): Promise<BillGenerationResult> {
	const { data } = await http.post<BillGenerationResult>("/api/bills/generate", {
		billingMonth: `${billingMonth}-01`,
	});
	return data;
}

export async function getBillOverview(
	params?: { zoneId?: string; billingMonth?: string },
	signal?: AbortSignal,
): Promise<BillOverviewDto> {
	const { data } = await http.get<BillOverviewDto>("/api/bills/overview", {
		params: {
			zoneId: params?.zoneId || undefined,
			billingMonth: params?.billingMonth ? `${params.billingMonth}-01` : undefined,
		},
		signal,
	});
	return data;
}

export async function getBillGenerationHistory(
	count = 15,
	signal?: AbortSignal,
): Promise<BillGenerationRunDto[]> {
	const { data } = await http.get<BillGenerationRunDto[]>("/api/bills/generation-history", {
		params: { count },
		signal,
	});
	return data;
}

export async function getEnterpriseBills(
	params: {
		page: number;
		pageSize: number;
		zoneId?: string;
		billingMonth?: string;
		status?: BillStatusFilter;
		search?: string;
		sortBy?: string;
		sortDir?: "asc" | "desc";
	},
	signal?: AbortSignal,
): Promise<PagedResultDto<EnterpriseBillListItemDto>> {
	const { data } = await http.get<PagedResultDto<EnterpriseBillListItemDto>>("/api/bills", {
		params: {
			page: params.page,
			pageSize: params.pageSize,
			zoneId: params.zoneId || undefined,
			billingMonth: params.billingMonth ? `${params.billingMonth}-01` : undefined,
			status: params.status,
			search: params.search?.trim() || undefined,
			sortBy: params.sortBy,
			sortDir: params.sortDir,
		},
		signal,
	});
	return data;
}

export async function getEnterpriseBillDetails(
	billId: string,
	signal?: AbortSignal,
): Promise<BillDetailsDto> {
	const { data } = await http.get<BillDetailsDto>(`/api/bills/${encodeURIComponent(billId)}`, { signal });
	return data;
}

export async function downloadEnterpriseBillPdf(billId: string): Promise<string> {
	return downloadAuthenticatedFile(`/api/bills/${encodeURIComponent(billId)}/pdf`, undefined, `bill-${billId}.pdf`);
}
