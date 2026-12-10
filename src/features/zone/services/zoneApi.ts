import { downloadAuthenticatedFile } from "../../../services/download";
import { getScopedConsumption } from "../../../services/consumptionService";
import {
	mapAlertSeverity,
	mapAlertStatus,
	toAlertStatusApiValue,
	type ApiEnum,
} from "../../../services/enumMappers";
import http from "../../../services/http";
import type {
	ConsumptionPointDto,
	ConsumptionRange,
} from "../../../types/consumption";
import type { PagedResultDto } from "../types/common";
import type {
	AlertDto,
	AlertStatusFilter,
	CustomerDetailsDto,
	CustomerListItemDto,
	DashboardPeriod,
	ZoneDashboardDto,
	ZoneSettingsDto,
	ZoneTrendDto,
} from "../types/Zone";

export interface CustomerImportPreviewResponse {
	isValid: boolean;
	policy: string;
	totalRows: number;
	validCount: number;
	errorCount: number;
	fileErrors: string[];
	rows: {
		rowNumber: number;
		name: string;
		email: string;
		phone: string;
		resolvedZoneId: string | null;
		resolvedZoneName: string | null;
		errors: string[];
		isValid: boolean;
	}[];
}

export interface MeterImportPreviewResponse {
	isValid: boolean;
	policy: string;
	totalRows: number;
	validCount: number;
	errorCount: number;
	fileErrors: string[];
	rows: {
		rowNumber: number;
		meterNumber: string;
		customerEmail: string;
		tariffCategory: string | number | null;
		status: string | number | null;
		initialReading: number | null;
		installedDate: string | null;
		resolvedOwnerId: string | null;
		resolvedZoneId: string | null;
		resolvedZoneName: string | null;
		errors: string[];
		isValid: boolean;
	}[];
}

export interface CsvImportCommitResponse {
	succeeded: boolean;
	policy: string;
	importedCount: number;
	errors: string[];
}

export interface BulkDeactivateUsersResponse {
	totalRequested: number;
	deactivatedCount: number;
	alreadyDeactivatedCount: number;
	failedCount: number;
	results: {
		userId: string;
		email: string | null;
		outcome: string;
		succeeded: boolean;
		message: string;
	}[];
}

export type ZoneAlertStatus = "Open" | "Acknowledged" | "Resolved";
export type ZoneAlertSeverity = "Info" | "Warning" | "Critical";

export interface ZoneAlert {
	id: string;
	title: string;
	severity: ZoneAlertSeverity;
	status: ZoneAlertStatus;
	createdAt: string;
	meterNumber: string;
	zoneId: string;
	zoneName: string;
	details?: string | null;
	note?: string | null;
	lastChangedAt?: string | null;
}

export interface UpdateZoneSettingsPayload {
	zoneId: string;
	highConsumptionThresholdKwh: number;
	lowVoltageThresholdVolts: number;
	highVoltageThresholdVolts: number;
	emailNotificationsEnabled: boolean;
	smsNotificationsEnabled: boolean;
	inAppNotificationsEnabled: boolean;
	defaultTariffCategory?: number | null;
	lowConsumptionThresholdKwh: number;
	abnormalReadingFrequencyMinutes: number;
	inactiveMeterDays: number;
}

export async function getCustomers(
	zoneId: string,
	page = 1,
	pageSize = 100,
	signal?: AbortSignal,
): Promise<PagedResultDto<CustomerListItemDto>> {
	const { data } = await http.get<PagedResultDto<CustomerListItemDto>>(
		"/api/customers",
		{
			params: { zoneId, page, pageSize },
			signal,
		},
	);
	return data;
}

export async function getCustomerDetails(
	customerId: string,
	signal?: AbortSignal,
): Promise<CustomerDetailsDto> {
	const { data } = await http.get<CustomerDetailsDto>(
		`/api/customers/${encodeURIComponent(customerId)}`,
		{ signal },
	);
	return data;
}

export async function getZoneDashboard(
	zoneId: string,
	period: DashboardPeriod,
	signal?: AbortSignal,
): Promise<ZoneDashboardDto> {
	const { data } = await http.get<ZoneDashboardDto>(
		`/api/zones/${encodeURIComponent(zoneId)}/dashboard`,
		{ params: { period }, signal },
	);
	return data;
}

export async function getZoneTrend(
	zoneId: string,
	from: string,
	to: string,
	meterId?: string,
	signal?: AbortSignal,
): Promise<ZoneTrendDto> {
	const { data } = await http.get<ZoneTrendDto>("/api/reports/zone-trend", {
		params: { zoneId, from, to, meterId: meterId || undefined },
		signal,
	});
	return data;
}

export async function exportZoneReportCsv(
	zoneId: string,
	fromDate: string,
	toDate: string,
	meterId?: string,
): Promise<string> {
	return downloadAuthenticatedFile(
		"/api/reports/zone-consumption/export",
		{ zoneId, from: fromDate, to: toDate, meterId: meterId || undefined },
		"zone-consumption-report.csv",
	);
}

export async function exportZoneReportPdf(
	zoneId: string,
	fromDate: string,
	toDate: string,
	meterId?: string,
): Promise<string> {
	return downloadAuthenticatedFile(
		"/api/reports/zone-consumption/export-pdf",
		{ zoneId, from: fromDate, to: toDate, meterId: meterId || undefined },
		"zone-consumption-report.pdf",
	);
}

export async function exportMetersCsv(params: {
	zoneId?: string;
	status?: string;
	search?: string;
	sortBy?: string;
	sortDir?: string;
}): Promise<string> {
	return downloadAuthenticatedFile("/api/meters/export", params, "meters.csv");
}

export async function previewCustomerImport(file: File): Promise<CustomerImportPreviewResponse> {
	const formData = new FormData();
	formData.append("file", file);
	const { data } = await http.post<CustomerImportPreviewResponse>("/api/customers/import/preview", formData, {
		headers: { "Content-Type": "multipart/form-data" },
	});
	return data;
}

export async function confirmCustomerImport(
	preview: CustomerImportPreviewResponse,
): Promise<CsvImportCommitResponse> {
	const { data } = await http.post<CsvImportCommitResponse>("/api/customers/import/confirm", {
		rows: preview.rows.map((r) => ({
			rowNumber: r.rowNumber,
			name: r.name,
			email: r.email,
			phone: r.phone,
			zoneName: r.resolvedZoneName,
		})),
	});
	return data;
}

export async function previewMeterImport(file: File): Promise<MeterImportPreviewResponse> {
	const formData = new FormData();
	formData.append("file", file);
	const { data } = await http.post<MeterImportPreviewResponse>("/api/meters/import/preview", formData, {
		headers: { "Content-Type": "multipart/form-data" },
	});
	return data;
}

export async function confirmMeterImport(
	preview: MeterImportPreviewResponse,
): Promise<CsvImportCommitResponse> {
	const { data } = await http.post<CsvImportCommitResponse>("/api/meters/import/confirm", {
		rows: preview.rows.map((r) => ({
			rowNumber: r.rowNumber,
			meterNumber: r.meterNumber,
			customerEmail: r.customerEmail,
			tariffCategory: r.tariffCategory === null ? null : String(r.tariffCategory),
			status: r.status === null ? null : String(r.status),
			initialReading: r.initialReading === null ? null : String(r.initialReading),
			installedDate: r.installedDate,
			zoneName: r.resolvedZoneName,
		})),
	});
	return data;
}

export async function bulkDeactivateUsers(userIds: string[]): Promise<BulkDeactivateUsersResponse> {
	const { data } = await http.post<BulkDeactivateUsersResponse>("/api/users/bulk-deactivate", {
		userIds,
	});
	return data;
}

export async function bulkActivateUsers(userIds: string[]): Promise<BulkDeactivateUsersResponse> {
	const { data } = await http.post<BulkDeactivateUsersResponse>("/api/users/bulk-activate", {
		userIds,
	});
	return data;
}

export async function updateUserStatus(
	userId: string,
	status: "Active" | "Inactive",
): Promise<CustomerListItemDto> {
	const { data } = await http.patch<CustomerListItemDto>(
		`/api/users/${encodeURIComponent(userId)}/status`,
		{ status },
	);
	return data;
}

export async function getZoneAlerts(
	zoneId: string,
	status?: AlertStatusFilter,
	severity?: ZoneAlertSeverity,
	signal?: AbortSignal,
): Promise<PagedResultDto<AlertDto>> {
	const { data } = await http.get<PagedResultDto<AlertDto>>("/api/alerts", {
		params: { zoneId, page: 1, pageSize: 100, status, severity },
		signal,
	});
	return data;
}

export async function updateZoneAlertStatus(
	alertId: string,
	status: ZoneAlertStatus,
	note: string,
): Promise<ZoneAlert> {
	const { data } = await http.patch<{
		id: string;
		title: string;
		severity: ApiEnum<"Info" | "Warning" | "Critical">;
		status: ApiEnum<"Open" | "Acknowledged" | "Resolved">;
		createdAt: string;
		meterNumber: string;
		zoneId: string;
		zoneName: string;
		details: string | null;
		note: string | null;
		lastChangedAt: string | null;
	}>(`/api/alerts/${encodeURIComponent(alertId)}/status`, {
		status: toAlertStatusApiValue(status),
		note,
	});
	return {
		id: data.id,
		title: data.title,
		severity: mapAlertSeverity(data.severity),
		status: mapAlertStatus(data.status),
		createdAt: data.createdAt,
		meterNumber: data.meterNumber,
		zoneId: data.zoneId,
		zoneName: data.zoneName,
	};
}

export async function getZoneSettings(
	zoneId: string,
	signal?: AbortSignal,
): Promise<ZoneSettingsDto> {
	const { data } = await http.get<ZoneSettingsDto>("/api/settings/zone", {
		params: { zoneId },
		signal,
	});
	return data;
}

export async function updateZoneSettings(
	payload: UpdateZoneSettingsPayload,
	signal?: AbortSignal,
): Promise<ZoneSettingsDto> {
	const { data } = await http.put<ZoneSettingsDto>(
		"/api/settings/zone",
		payload,
		{ params: { zoneId: payload.zoneId }, signal },
	);
	return data;
}

export async function getZoneConsumption(
	zoneId: string,
	range: ConsumptionRange,
	signal?: AbortSignal,
): Promise<ConsumptionPointDto[]> {
	return getScopedConsumption("zone", zoneId, range, signal);
}
