import { downloadAuthenticatedFile } from "../../../services/download";
import { mapBillStatus, type ApiEnum } from "../../../services/enumMappers";
import http from "../../../services/http";
import type { Bill, BillDay, BillDetails, DataSource, MeterData, MeterDataPeriod, MeterUsagePoint } from "../types/billing";

export interface ApiResult<T> {
	data: T;
	source: DataSource;
}

interface PagedResultDto<T> {
	items: T[];
	totalCount: number;
	page: number;
	pageSize: number;
}

interface BillListItemApiDto {
	id: string;
	billingMonth: string;
	unitsKwh: number;
	amount: number;
	dueDate: string;
	status: ApiEnum<"Pending" | "Paid" | "Overdue">;
	paidOn: string | null;
}

interface BillDayApiDto {
	date: string;
	reading: number;
	consumption: number;
	cost: number;
}

interface BillDetailsApiDto {
	id: string;
	billingMonth: string;
	unitsKwh: number;
	amount: number;
	dueDate: string;
	status: ApiEnum<"Pending" | "Paid" | "Overdue">;
	paidOn: string | null;
	days: BillDayApiDto[];
}

interface MeterListItemApiDto {
	id: string;
	meterNumber: string;
}

interface MeterReadingApiDto {
	timestamp: string;
	value: number;
	difference: number | null;
	notes: string | null;
}

interface ConsumptionPointApiDto {
	label: string;
	valueKwh: number;
}

export async function getBills(customerId: string, signal?: AbortSignal): Promise<ApiResult<Bill[]>> {
	const { data } = await http.get<PagedResultDto<BillListItemApiDto>>("/api/bills", {
		params: { customerId, page: 1, pageSize: 100 },
		signal,
	});
	const bills: Bill[] = data.items.map((item) => ({
		id: item.id,
		billingMonth: item.billingMonth,
		amount: item.amount,
		dueDate: item.dueDate,
		status: mapBillStatus(item.status),
		paidOn: item.paidOn,
	}));
	return { data: bills, source: "api" };
}

export async function getBillDetails(
	billId: string,
	signal?: AbortSignal,
): Promise<ApiResult<BillDetails>> {
	const { data } = await http.get<BillDetailsApiDto>(
		`/api/bills/${encodeURIComponent(billId)}`,
		{ signal },
	);
	const bill: Bill = {
		id: data.id,
		billingMonth: data.billingMonth,
		amount: data.amount,
		dueDate: data.dueDate,
		status: mapBillStatus(data.status),
		paidOn: data.paidOn,
	};
	const days: BillDay[] = data.days.map((day) => ({
		date: day.date,
		readingKwh: day.reading,
		consumptionKwh: day.consumption,
		cost: day.cost,
	}));
	return {
		data: {
			bill,
			meterNumber: `${data.unitsKwh.toLocaleString("en-IN", { maximumFractionDigits: 2 })} kWh billed`,
			days,
		},
		source: "api",
	};
}

export async function downloadBillPdf(billId: string): Promise<string> {
	return downloadAuthenticatedFile(`/api/bills/${encodeURIComponent(billId)}/pdf`, undefined, `bill-${billId}.pdf`);
}

export interface EndUserMeterDataResult {
	meterId: string | null;
	meterNumber: string;
	meters: { id: string; meterNumber: string }[];
	data: MeterData;
}

export async function getMeterData(
	userId: string,
	period: MeterDataPeriod,
	selectedMeterId?: string,
	signal?: AbortSignal,
): Promise<EndUserMeterDataResult> {
	const metersResp = await http.get<PagedResultDto<MeterListItemApiDto>>("/api/meters", {
		params: { page: 1, pageSize: 50 },
		signal,
	});
	const meters = metersResp.data.items.map((m) => ({ id: m.id, meterNumber: m.meterNumber }));
	const targetMeter =
		(selectedMeterId ? meters.find((m) => m.id === selectedMeterId) : undefined) ?? meters[0] ?? null;

	const consumptionResp = await http.get<ConsumptionPointApiDto[]>("/api/dashboard/consumption", {
		params: { scope: "user", id: userId, range: period },
		signal,
	});

	let readingRows: MeterUsagePoint[] = [];
	if (targetMeter) {
		const readingsResp = await http.get<PagedResultDto<MeterReadingApiDto>>(
			`/api/meters/${encodeURIComponent(targetMeter.id)}/readings`,
			{
				params: { range: period, page: 1, pageSize: 100 },
				signal,
			},
		);
		readingRows = readingsResp.data.items.map((r) => ({
			label: new Date(r.timestamp).toLocaleString("en-IN", {
				day: "2-digit",
				month: "short",
				hour: "2-digit",
				minute: "2-digit",
			}),
			date: r.timestamp.slice(0, 10),
			readingKwh: r.value,
			consumptionKwh: r.difference ?? 0,
			notes: r.notes ?? "Recorded",
		}));
	}

	const chartCurrent: MeterUsagePoint[] = consumptionResp.data.map((point) => ({
		label: point.label,
		date: point.label,
		readingKwh: 0,
		consumptionKwh: point.valueKwh,
		notes: "",
	}));

	return {
		meterId: targetMeter?.id ?? null,
		meterNumber: targetMeter?.meterNumber ?? "No meter assigned",
		meters,
		data: {
			meterNumber: targetMeter?.meterNumber ?? "No meter assigned",
			current: chartCurrent,
			previous: readingRows,
		},
	};
}

export async function downloadMeterReportCsv(meterId: string, from: string, to: string): Promise<string> {
	return downloadAuthenticatedFile("/api/reports/meter/export", { meterId, from, to }, "meter-report.csv");
}

export async function downloadMeterReportPdf(meterId: string, from: string, to: string): Promise<string> {
	return downloadAuthenticatedFile("/api/reports/meter/export-pdf", { meterId, from, to }, "meter-report.pdf");
}
