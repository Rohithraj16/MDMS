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

export async function getBills(
	customerId: string,
	page: number,
	pageSize: number,
	status?: BillStatusFilter,
	signal?: AbortSignal,
): Promise<PagedResultDto<BillListItemDto>> {
	const { data } = await http.get<PagedResultDto<BillListItemDto>>("/api/bills", {
		params: { customerId, page, pageSize, status },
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
