import { downloadAuthenticatedFile } from "../../../services/download";
import {
	mapAlertSeverity,
	mapAlertStatus,
	mapMeterStatus,
	mapTariffCategory,
	mapUserStatus,
	toAlertStatusApiValue,
	type ApiEnum,
} from "../../../services/enumMappers";
import http from "../../../services/http";
import type { Meter, MeterStatus } from "../types/Meter";

export type DashboardPeriod = "weekly" | "monthly";

export interface ZoneOption {
	id: string;
	name: string;
	totalMeters: number;
}

export interface ZoneCustomer {
	id: string;
	name: string;
	email: string;
	phone: string;
	zoneId: string | null;
	zoneName: string | null;
	meterCount: number;
	status: "Active" | "Inactive";
	accountNumber: string;
	fullName: string;
	zone: string;
}

export interface CustomerMeter {
	id: string;
	meterNumber: string;
	status: MeterStatus;
	readingKwh: number;
	lastUpdated: string;
}

export interface CustomerDetails {
	id: string;
	name: string;
	email: string;
	phone: string;
	zoneName: string | null;
	status: "Active" | "Inactive";
	meters: CustomerMeter[];
}

export interface MeterDetails {
	id: string;
	meterNumber: string;
	zone: string;
	status: MeterStatus;
	readingKwh: number;
	lastUpdated: string;
	customerName: string;
	tariffCategory: string;
	installedDate: string;
}

export interface ConsumptionBucket {
	label: string;
	usageKwh: number;
}

export interface ZoneDashboard {
	zoneId: string;
	zoneName: string;
	activeMeters: number;
	averageDailyUsageKwh: number | null;
	pendingAlerts: number;
	period: DashboardPeriod;
	dataThrough: string | null;
	consumption: ConsumptionBucket[];
}

export interface CreateMeterRequest {
	meterNumber: string;
	customerId: string;
}

export interface ZoneReport {
	zoneId: string;
	zoneName: string;
	fromDate: string;
	toDate: string;
	totalUsageKwh: number;
	averageDailyUsageKwh: number;
	meterCount: number;
	trend: { date: string; usageKwh: number }[];
	meters: MeterUsageSummary[];
}

export interface MeterUsageSummary {
	meterId: string;
	meterNumber: string;
	totalUsageKwh: number;
	averageDailyUsageKwh: number;
	peakDailyKwh: number;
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
}

export interface ZoneSettings {
	zoneId: string;
	highConsumptionThresholdKwh: number;
	lowVoltageThresholdVolts: number;
	highVoltageThresholdVolts: number;
	emailNotificationsEnabled: boolean;
	smsNotificationsEnabled: boolean;
	inAppNotificationsEnabled: boolean;
}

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

interface PagedResult<T> {
	items: T[];
	totalCount: number;
}

interface ZoneApiItem {
	id: string;
	name: string;
	totalMeters: number;
}

interface MeterApiItem {
	id: string;
	meterNumber: string;
	ownerName: string;
	zoneId: string;
	zoneName: string;
	status: ApiEnum<"Active" | "Inactive" | "Faulty" | "Retired">;
	lastReading: number;
	lastReadingAt: string | null;
}

interface MeterDetailsApiDto extends MeterApiItem {
	installedDate: string;
	tariffCategory: ApiEnum<"Residential" | "Commercial" | "Industrial" | "Agricultural">;
}

interface CustomerApiItem {
	id: string;
	name: string;
	email: string;
	phone: string;
	zoneId: string | null;
	zoneName: string | null;
	meterCount: number;
	status: ApiEnum<"Active" | "Inactive">;
}

interface CustomerDetailsApiDto extends CustomerApiItem {
	meters: MeterApiItem[];
}

interface ZoneReportApiDto {
	zoneId: string;
	zoneName: string;
	fromDate: string;
	toDate: string;
	totalUsageKwh: number;
	averageDailyUsageKwh: number;
	meterCount: number;
	dailyUsage: { date: string; consumptionKwh: number }[];
	meterSummaries: {
		meterId: string;
		meterNumber: string;
		totalKwh: number;
		averageDailyKwh: number;
		peakDailyKwh: number;
	}[];
}

interface AlertApiDto {
	id: string;
	title: string;
	severity: ApiEnum<"Info" | "Warning" | "Critical">;
	status: ApiEnum<"Open" | "Acknowledged" | "Resolved">;
	createdAt: string;
	meterNumber: string;
	zoneId: string;
	zoneName: string;
}

interface ZoneSettingsApiDto {
	zoneId: string | null;
	highConsumption: number | null;
	lowVoltageThresholdVolts: number | null;
	highVoltageThresholdVolts: number | null;
	emailNotificationsEnabled: boolean | null;
	smsNotificationsEnabled: boolean | null;
	inAppNotificationsEnabled: boolean | null;
	alertNotificationsEnabled: boolean | null;
}

function toUiMeterStatus(status: ApiEnum<"Active" | "Inactive" | "Faulty" | "Retired">): MeterStatus {
	const mapped = mapMeterStatus(status);
	return mapped === "Faulty" || mapped === "Retired" ? "Maintenance" : mapped;
}

export async function getZones(signal?: AbortSignal): Promise<ZoneOption[]> {
	const response = await http.get<PagedResult<ZoneApiItem>>("/api/zones", {
		params: { page: 1, pageSize: 100 },
		signal,
	});
	if (!Array.isArray(response.data.items)) {
		throw new Error("The API returned an invalid paged zones response.");
	}
	return response.data.items.map((zone) => ({
		id: zone.id,
		name: zone.name,
		totalMeters: zone.totalMeters,
	}));
}

export async function getZoneMeters(zoneId: string, signal?: AbortSignal): Promise<Meter[]> {
	const response = await http.get<PagedResult<MeterApiItem>>("/api/meters", {
		params: { zoneId, page: 1, pageSize: 100 },
		signal,
	});
	return response.data.items.map((item) => ({
		id: item.id,
		meterNumber: item.meterNumber,
		ownerName: item.ownerName,
		zone: item.zoneName,
		status: toUiMeterStatus(item.status),
		readingKwh: item.lastReading,
		lastUpdated: item.lastReadingAt ? new Date(item.lastReadingAt).toLocaleString("en-IN") : "—",
	}));
}

export async function getCustomers(zoneId?: string, signal?: AbortSignal): Promise<ZoneCustomer[]> {
	const response = await http.get<PagedResult<CustomerApiItem>>("/api/customers", {
		params: { zoneId, page: 1, pageSize: 100 },
		signal,
	});
	return response.data.items.map((c) => ({
		id: c.id,
		name: c.name,
		email: c.email,
		phone: c.phone,
		zoneId: c.zoneId,
		zoneName: c.zoneName,
		meterCount: c.meterCount,
		status: mapUserStatus(c.status),
		accountNumber: c.email,
		fullName: c.name,
		zone: c.zoneName ?? "",
	}));
}

export async function getCustomerDetails(
	customerId: string,
	signal?: AbortSignal,
): Promise<CustomerDetails> {
	const { data } = await http.get<CustomerDetailsApiDto>(
		`/api/customers/${encodeURIComponent(customerId)}`,
		{ signal },
	);
	return {
		id: data.id,
		name: data.name,
		email: data.email,
		phone: data.phone,
		zoneName: data.zoneName,
		status: mapUserStatus(data.status),
		meters: data.meters.map((m) => ({
			id: m.id,
			meterNumber: m.meterNumber,
			status: toUiMeterStatus(m.status),
			readingKwh: m.lastReading,
			lastUpdated: m.lastReadingAt ? new Date(m.lastReadingAt).toLocaleString("en-IN") : "—",
		})),
	};
}

export async function getMeterDetails(meterId: string, signal?: AbortSignal): Promise<MeterDetails> {
	const { data } = await http.get<MeterDetailsApiDto>(
		`/api/meters/${encodeURIComponent(meterId)}`,
		{ signal },
	);
	return {
		id: data.id,
		meterNumber: data.meterNumber,
		zone: data.zoneName,
		status: toUiMeterStatus(data.status),
		readingKwh: data.lastReading,
		lastUpdated: data.lastReadingAt ? new Date(data.lastReadingAt).toLocaleString("en-IN") : "—",
		customerName: data.ownerName,
		tariffCategory: mapTariffCategory(data.tariffCategory as ApiEnum<"Residential" | "Commercial" | "Industrial" | "Agricultural">),
		installedDate: new Date(data.installedDate).toLocaleDateString("en-IN"),
	};
}

export async function getZoneDashboard(
	zoneId: string,
	period: DashboardPeriod,
	signal?: AbortSignal,
): Promise<ZoneDashboard> {
	const response = await http.get<ZoneDashboard>(`/api/zones/${zoneId}/dashboard`, {
		params: { period },
		signal,
	});
	return response.data;
}

export async function createMeter(request: CreateMeterRequest, signal?: AbortSignal): Promise<void> {
	await http.post("/api/meters", request, { signal });
}

export async function getZoneReport(
	zoneId: string,
	fromDate: string,
	toDate: string,
	meterId?: string,
	signal?: AbortSignal,
): Promise<ZoneReport> {
	const { data } = await http.get<ZoneReportApiDto>("/api/reports/zone-consumption", {
		params: { zoneId, from: fromDate, to: toDate, meterId: meterId || undefined },
		signal,
	});
	return {
		zoneId: data.zoneId,
		zoneName: data.zoneName,
		fromDate: data.fromDate,
		toDate: data.toDate,
		totalUsageKwh: data.totalUsageKwh,
		averageDailyUsageKwh: data.averageDailyUsageKwh,
		meterCount: data.meterCount,
		trend: data.dailyUsage.map((d) => ({ date: d.date, usageKwh: d.consumptionKwh })),
		meters: data.meterSummaries.map((m) => ({
			meterId: m.meterId,
			meterNumber: m.meterNumber,
			totalUsageKwh: m.totalKwh,
			averageDailyUsageKwh: m.averageDailyKwh,
			peakDailyKwh: m.peakDailyKwh,
		})),
	};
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

export async function getZoneAlerts(
	zoneId: string,
	status?: ZoneAlertStatus,
	severity?: ZoneAlertSeverity,
	signal?: AbortSignal,
): Promise<ZoneAlert[]> {
	const { data } = await http.get<PagedResult<AlertApiDto>>("/api/alerts", {
		params: { zoneId, status, severity, page: 1, pageSize: 100 },
		signal,
	});
	return data.items.map((a) => ({
		id: a.id,
		title: a.title,
		severity: mapAlertSeverity(a.severity),
		status: mapAlertStatus(a.status),
		createdAt: a.createdAt,
		meterNumber: a.meterNumber,
		zoneId: a.zoneId,
		zoneName: a.zoneName,
	}));
}

export async function updateZoneAlertStatus(
	alertId: string,
	status: ZoneAlertStatus,
): Promise<ZoneAlert> {
	const { data } = await http.patch<AlertApiDto>(
		`/api/alerts/${encodeURIComponent(alertId)}/status`,
		{ status: toAlertStatusApiValue(status) },
	);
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

export async function getZoneSettings(zoneId: string, signal?: AbortSignal): Promise<ZoneSettings> {
	const { data } = await http.get<ZoneSettingsApiDto>("/api/settings/zone", {
		params: { zoneId },
		signal,
	});
	return {
		zoneId: data.zoneId ?? zoneId,
		highConsumptionThresholdKwh: data.highConsumption ?? 100,
		lowVoltageThresholdVolts: data.lowVoltageThresholdVolts ?? 200,
		highVoltageThresholdVolts: data.highVoltageThresholdVolts ?? 250,
		emailNotificationsEnabled: data.emailNotificationsEnabled ?? data.alertNotificationsEnabled ?? true,
		smsNotificationsEnabled: data.smsNotificationsEnabled ?? false,
		inAppNotificationsEnabled: data.inAppNotificationsEnabled ?? data.alertNotificationsEnabled ?? true,
	};
}

export async function updateZoneSettings(
	settings: ZoneSettings,
	signal?: AbortSignal,
): Promise<ZoneSettings> {
	const { data } = await http.put<ZoneSettingsApiDto>(
		"/api/settings/zone",
		{
			zoneId: settings.zoneId,
			highConsumptionThresholdKwh: settings.highConsumptionThresholdKwh,
			lowVoltageThresholdVolts: settings.lowVoltageThresholdVolts,
			highVoltageThresholdVolts: settings.highVoltageThresholdVolts,
			emailNotificationsEnabled: settings.emailNotificationsEnabled,
			smsNotificationsEnabled: settings.smsNotificationsEnabled,
			inAppNotificationsEnabled: settings.inAppNotificationsEnabled,
		},
		{ params: { zoneId: settings.zoneId }, signal },
	);
	return {
		zoneId: data.zoneId ?? settings.zoneId,
		highConsumptionThresholdKwh: data.highConsumption ?? settings.highConsumptionThresholdKwh,
		lowVoltageThresholdVolts: data.lowVoltageThresholdVolts ?? settings.lowVoltageThresholdVolts,
		highVoltageThresholdVolts: data.highVoltageThresholdVolts ?? settings.highVoltageThresholdVolts,
		emailNotificationsEnabled: data.emailNotificationsEnabled ?? settings.emailNotificationsEnabled,
		smsNotificationsEnabled: data.smsNotificationsEnabled ?? settings.smsNotificationsEnabled,
		inAppNotificationsEnabled: data.inAppNotificationsEnabled ?? settings.inAppNotificationsEnabled,
	};
}
