import axios from "axios";
import { downloadAuthenticatedFile } from "../../../services/download";
import {
	mapAlertSeverity,
	mapAlertStatus,
	mapAuditStatus,
	mapMeterStatus,
	mapTariffCategory,
	mapUserRole,
	mapUserStatus,
	mapZoneStatus,
	toAlertStatusApiValue,
	toMeterStatusApiValue,
	toTariffCategoryApiValue,
	toZoneStatusApiValue,
	type ApiEnum,
} from "../../../services/enumMappers";
import http, { getErrorMessage } from "../../../services/http";

export interface PagedResult<T> {
	items: T[];
	totalCount: number;
	page: number;
	pageSize: number;
	totalPages: number;
}

export interface EnterpriseDashboardDto {
	totalZones: number;
	totalMeters: number;
	criticalAlertCount: number;
	consumptionPerZone: { zoneId: string; zoneName: string; totalConsumptionKwh: number }[];
	recentCriticalAlerts: {
		id: string;
		createdAt: string;
		severity: ApiEnum<"Info" | "Warning" | "Critical">;
		status: ApiEnum<"Open" | "Acknowledged" | "Resolved">;
		zoneName: string;
		meterNumber: string;
	}[];
	totalConsumptionKwh: number;
	totalBills: number;
	outstandingAmount: number;
	successfulPaymentsAmount: number;
	paymentCount: number;
}

export interface EnterpriseMapZoneDto {
	zoneId: string;
	zoneName: string;
	latitude: number | null;
	longitude: number | null;
	customerCount: number;
	currentMonthConsumptionKwh: number;
	criticalAlertCount: number;
	recentCriticalAlerts: { id: string; createdAt: string; meterNumber: string; rule: number; details: string | null }[];
}

export interface EnterpriseComparisonReportDto {
	period: string;
	fromDate: string;
	toDate: string;
	totalConsumptionKwh: number;
	previousTotalConsumptionKwh: number;
	averageZoneConsumptionKwh: number;
	periodChangePercent: number | null;
	highestZoneName: string | null;
	highestZoneConsumptionKwh: number;
	zones: {
		zoneId: string;
		zoneName: string;
		currentConsumptionKwh: number;
		previousConsumptionKwh: number;
		changePercent: number | null;
	}[];
}

export interface EnterpriseAlertItem {
	id: string;
	title: string;
	severity: "Info" | "Warning" | "Critical";
	status: "Open" | "Acknowledged" | "Resolved";
	createdAt: string;
	meterNumber: string;
	zoneId: string;
	zoneName: string;
}

export interface AlertSummaryDto {
	pendingCount: number;
	criticalCount: number;
}

export interface AuditLogItem {
	id: string;
	timestamp: string;
	userName: string;
	action: string;
	resource: string;
	status: "Success" | "Failure";
}

export interface EnterpriseUserItem {
	id: string;
	name: string;
	email: string;
	role: "EndUser" | "ZoneAdmin" | "Enterprise";
	zoneName: string | null;
	status: "Active" | "Inactive";
}

export interface UserStatusSummaryDto {
	year: number;
	active: number;
	deactivated: number;
}

export interface EnterpriseSettingsState {
	currency: string;
	organizationName: string;
	supportEmail: string;
	dataRetentionDays: number;
	autoLogoutMinutes: number;
	auditLogRetentionDays: number;
	timeZone: string;
	defaultLanguage: string;
	dateFormat: string;
	emailNotificationsEnabled: boolean;
	criticalAlertsEnabled: boolean;
	weeklyReportsEnabled: boolean;
}

export async function getEnterpriseDashboard(
	range: "day" | "week" | "month" | "year" = "month",
	signal?: AbortSignal,
): Promise<EnterpriseDashboardDto> {
	const { data } = await http.get<EnterpriseDashboardDto>("/api/dashboard/enterprise", {
		params: { range },
		signal,
	});
	return data;
}

export async function getEnterpriseMap(signal?: AbortSignal): Promise<EnterpriseMapZoneDto[]> {
	const { data } = await http.get<EnterpriseMapZoneDto[]>("/api/dashboard/enterprise-map", {
		signal,
	});
	return data;
}

export async function getEnterpriseComparisonReport(
	period: "week" | "month" | "year",
	signal?: AbortSignal,
): Promise<EnterpriseComparisonReportDto> {
	const { data } = await http.get<EnterpriseComparisonReportDto>("/api/reports/enterprise-comparison", {
		params: { period },
		signal,
	});
	return data;
}

export async function exportEnterpriseComparisonCsv(period: "week" | "month" | "year"): Promise<string> {
	return downloadAuthenticatedFile(
		"/api/reports/enterprise-comparison/export",
		{ period },
		`enterprise-comparison-${period}.csv`,
	);
}

export async function exportEnterpriseComparisonPdf(period: "week" | "month" | "year"): Promise<string> {
	return downloadAuthenticatedFile(
		"/api/reports/enterprise-comparison/export-pdf",
		{ period },
		`enterprise-comparison-${period}.pdf`,
	);
}

export async function getEnterpriseZones(signal?: AbortSignal): Promise<{ id: string; name: string }[]> {
	const { data } = await http.get<PagedResult<{ id: string; name: string }>>("/api/zones", {
		params: { page: 1, pageSize: 100 },
		signal,
	});
	return data.items;
}

export async function getEnterpriseAlerts(
	params: { zoneId?: string; severity?: string; status?: string; search?: string; page?: number; pageSize?: number },
	signal?: AbortSignal,
): Promise<PagedResult<EnterpriseAlertItem>> {
	const { data } = await http.get<
		PagedResult<{
			id: string;
			title: string;
			severity: ApiEnum<"Info" | "Warning" | "Critical">;
			status: ApiEnum<"Open" | "Acknowledged" | "Resolved">;
			createdAt: string;
			meterNumber: string;
			zoneId: string;
			zoneName: string;
		}>
	>("/api/alerts", { params, signal });
	return {
		...data,
		items: data.items.map((a) => ({
			...a,
			severity: mapAlertSeverity(a.severity),
			status: mapAlertStatus(a.status),
		})),
	};
}

export async function getEnterpriseAlertSummary(
	zoneId?: string,
	signal?: AbortSignal,
): Promise<AlertSummaryDto> {
	const { data } = await http.get<AlertSummaryDto>("/api/alerts/summary", {
		params: zoneId ? { zoneId } : undefined,
		signal,
	});
	return data;
}

export async function updateEnterpriseAlertStatus(
	alertId: string,
	status: "Open" | "Acknowledged" | "Resolved",
): Promise<EnterpriseAlertItem> {
	const { data } = await http.patch<{
		id: string;
		title: string;
		severity: ApiEnum<"Info" | "Warning" | "Critical">;
		status: ApiEnum<"Open" | "Acknowledged" | "Resolved">;
		createdAt: string;
		meterNumber: string;
		zoneId: string;
		zoneName: string;
	}>(`/api/alerts/${encodeURIComponent(alertId)}/status`, {
		status: toAlertStatusApiValue(status),
	});
	return {
		...data,
		severity: mapAlertSeverity(data.severity),
		status: mapAlertStatus(data.status),
	};
}

export async function getAuditLogs(
	params: { status?: string; from?: string; to?: string; search?: string; page?: number; pageSize?: number },
	signal?: AbortSignal,
): Promise<PagedResult<AuditLogItem>> {
	const { data } = await http.get<
		PagedResult<{
			id: string;
			timestamp: string;
			userName: string;
			action: string;
			resource: string;
			status: ApiEnum<"Success" | "Failure">;
		}>
	>("/api/audit-logs", { params, signal });
	return {
		...data,
		items: data.items.map((l) => ({
			...l,
			status: mapAuditStatus(l.status),
		})),
	};
}

export async function exportAuditLogsCsv(params: {
	status?: string;
	from?: string;
	to?: string;
	search?: string;
}): Promise<string> {
	return downloadAuthenticatedFile("/api/audit-logs/export", params, "audit-logs.csv");
}

export async function exportAuditLogsPdf(params: {
	status?: string;
	from?: string;
	to?: string;
	search?: string;
}): Promise<string> {
	return downloadAuthenticatedFile("/api/audit-logs/export-pdf", params, "audit-logs.pdf");
}

export async function getUsers(
	params: { role?: string[]; status?: string; search?: string; page?: number; pageSize?: number },
	signal?: AbortSignal,
): Promise<PagedResult<EnterpriseUserItem>> {
	const queryParams = new URLSearchParams();
	if (params.role) {
		for (const r of params.role) {
			queryParams.append("role", r);
		}
	}
	if (params.status) queryParams.set("status", params.status);
	if (params.search) queryParams.set("search", params.search);
	if (params.page) queryParams.set("page", String(params.page));
	if (params.pageSize) queryParams.set("pageSize", String(params.pageSize));

	const { data } = await http.get<
		PagedResult<{
			id: string;
			name: string;
			email: string;
			role: ApiEnum<"EndUser" | "ZoneAdmin" | "Enterprise">;
			zoneName: string | null;
			status: ApiEnum<"Active" | "Inactive">;
		}>
	>("/api/users", { params: queryParams, signal });

	return {
		...data,
		items: data.items.map((u) => ({
			...u,
			role: mapUserRole(u.role),
			status: mapUserStatus(u.status),
		})),
	};
}

export async function getUserStatusSummary(
	year: number,
	signal?: AbortSignal,
): Promise<UserStatusSummaryDto> {
	const { data } = await http.get<UserStatusSummaryDto>("/api/users/status-summary", {
		params: { year },
		signal,
	});
	return data;
}

export async function getEnterpriseSettings(signal?: AbortSignal): Promise<EnterpriseSettingsState> {
	const { data } = await http.get<{
		currency: string | null;
		organizationName: string | null;
		supportEmail: string | null;
		dataRetentionDays: number | null;
		autoLogoutMinutes: number | null;
		auditLogRetentionDays: number | null;
		timeZone: string | null;
		defaultLanguage: string | null;
		emailNotificationsEnabled: boolean | null;
		criticalAlertsEnabled: boolean | null;
		weeklyReportsEnabled: boolean | null;
		dateFormat: string | null;
	}>("/api/settings/enterprise", { signal });

	return {
		currency: data.currency ?? "INR",
		organizationName: data.organizationName ?? "MDMS Demo Enterprise",
		supportEmail: data.supportEmail ?? "support@mdms.example.test",
		dataRetentionDays: data.dataRetentionDays ?? 365,
		autoLogoutMinutes: data.autoLogoutMinutes ?? 30,
		auditLogRetentionDays: data.auditLogRetentionDays ?? 365,
		timeZone: data.timeZone ?? "Asia/Kolkata",
		defaultLanguage: data.defaultLanguage ?? "en",
		emailNotificationsEnabled: data.emailNotificationsEnabled ?? true,
		criticalAlertsEnabled: data.criticalAlertsEnabled ?? true,
		weeklyReportsEnabled: data.weeklyReportsEnabled ?? false,
		dateFormat: data.dateFormat ?? "dd/MM/yyyy",
	};
}

export async function updateEnterpriseSettings(
	settings: EnterpriseSettingsState,
): Promise<EnterpriseSettingsState> {
	const { data } = await http.put<EnterpriseSettingsState>("/api/settings/enterprise", settings);
	return data;
}

export interface RetentionCleanupResult {
	meterReadingsRemoved: number;
	notificationsRemoved: number;
	notificationDeliveriesRemoved: number;
	auditEntriesRemoved: number;
	dataCutoffUtc: string;
	auditCutoffUtc: string;
}

export async function runRetentionCleanup(): Promise<RetentionCleanupResult> {
	const { data } = await http.post<RetentionCleanupResult>("/api/settings/enterprise/retention-cleanup");
	return data;
}

export type ZoneStatusValue = "Active" | "Inactive";
export type MeterStatusValue = "Active" | "Inactive" | "Faulty" | "Retired";
export type TariffCategoryValue = "Residential" | "Commercial" | "Industrial" | "Agricultural";

export interface EnterpriseZoneItem {
	id: string;
	name: string;
	location: string;
	pincode: string;
	description: string | null;
	adminName: string;
	adminUserId: string | null;
	totalMeters: number;
	status: ZoneStatusValue;
	latitude: number | null;
	longitude: number | null;
	version: number;
}

export interface ZoneSummaryDto {
	totalZones: number;
	activeZones: number;
	inactiveZones: number;
	totalMeters: number;
}

export interface ZoneAdminAssignmentPayload {
	fullName: string;
	email: string;
	phoneNumber?: string | null;
	password?: string | null;
}

export interface CreateZonePayload {
	name: string;
	location: string;
	pincode: string;
	latitude: number;
	longitude: number;
	description: string | null;
	admin?: ZoneAdminAssignmentPayload | null;
}

export interface UpdateZonePayload {
	name: string;
	location: string;
	pincode: string;
	latitude: number;
	longitude: number;
	description: string | null;
	version: number;
}

export interface ZoneStatusChangeDto {
	zone: EnterpriseZoneItem | null;
	activeMeterCount: number;
	confirmationRequired: boolean;
	statusChanged: boolean;
}

export interface EnterpriseMeterItem {
	id: string;
	meterNumber: string;
	ownerName: string;
	zoneId: string;
	zoneName: string;
	status: MeterStatusValue;
	lastReading: number;
	lastReadingAt: string | null;
}

export interface EnterpriseMeterDetails extends EnterpriseMeterItem {
	ownerUserId: string | null;
	tariffCategory: TariffCategoryValue;
	installedDate: string;
	address: string | null;
	deactivatedReason?: string | null;
	deactivatedAt?: string | null;
}

export interface EnterpriseMeterStatusHistoryItem {
	id: string;
	action: string;
	actorName: string;
	details: string;
	timestamp: string;
	status: number;
}

export interface MeterSummaryDto {
	total: number;
	active: number;
	inactive: number;
	faulty: number;
	retired: number;
}

export interface SaveMeterPayload {
	meterNumber: string;
	customerId: string;
	zoneId: string;
	tariffCategory: TariffCategoryValue;
	status: MeterStatusValue;
	lastReading?: number;
}

export interface CustomerOptionItem {
	id: string;
	name: string;
	email: string;
	zoneId: string | null;
	zoneName: string | null;
	meterCount?: number;
	status: "Active" | "Inactive";
}

export function extractApiValidation(error: unknown): {
	message: string;
	fieldErrors: Record<string, string>;
} {
	const fieldErrors: Record<string, string> = {};
	if (axios.isAxiosError(error)) {
		const data = error.response?.data;
		if (data && typeof data === "object") {
			const record = data as Record<string, unknown>;
			if (record.errors && typeof record.errors === "object") {
				for (const [key, value] of Object.entries(record.errors as Record<string, unknown>)) {
					if (Array.isArray(value) && typeof value[0] === "string" && value[0].trim()) {
						const camelKey = key.charAt(0).toLowerCase() + key.slice(1);
						fieldErrors[camelKey] = value[0];
					}
				}
			}
			if (typeof record.detail === "string" && record.detail.trim()) {
				return { message: record.detail, fieldErrors };
			}
		}
	}
	return { message: getErrorMessage(error), fieldErrors };
}

interface ZoneApiDto {
	id: string;
	name: string;
	location: string;
	pincode: string;
	description: string | null;
	adminName: string | null;
	adminUserId?: string | null;
	totalMeters: number;
	status: ApiEnum<ZoneStatusValue>;
	latitude?: number | null;
	longitude?: number | null;
	version?: number;
}

function mapZoneApiDto(item: ZoneApiDto): EnterpriseZoneItem {
	return {
		id: item.id,
		name: item.name,
		location: item.location,
		pincode: item.pincode,
		description: item.description ?? null,
		adminName: item.adminName ?? "Unassigned",
		adminUserId: item.adminUserId ?? null,
		totalMeters: item.totalMeters,
		status: mapZoneStatus(item.status),
		latitude: item.latitude ?? null,
		longitude: item.longitude ?? null,
		version: item.version ?? 0,
	};
}

export async function getZonesPaged(
	params: {
		search?: string;
		status?: string;
		sortBy?: string;
		sortDir?: "asc" | "desc";
		page?: number;
		pageSize?: number;
	},
	signal?: AbortSignal,
): Promise<PagedResult<EnterpriseZoneItem>> {
	const { data } = await http.get<PagedResult<ZoneApiDto>>("/api/zones", {
		params: {
			search: params.search || undefined,
			status: params.status && params.status !== "All" ? params.status : undefined,
			sortBy: params.sortBy || undefined,
			sortDir: params.sortDir || undefined,
			page: params.page ?? 1,
			pageSize: params.pageSize ?? 10,
		},
		signal,
	});
	return {
		...data,
		items: data.items.map(mapZoneApiDto),
	};
}

export async function getZoneSummary(signal?: AbortSignal): Promise<ZoneSummaryDto> {
	const { data } = await http.get<ZoneSummaryDto>("/api/zones/summary", { signal });
	return data;
}

export async function getZoneById(zoneId: string, signal?: AbortSignal): Promise<EnterpriseZoneItem> {
	const { data } = await http.get<ZoneApiDto>(`/api/zones/${encodeURIComponent(zoneId)}`, { signal });
	return mapZoneApiDto(data);
}

export async function createZone(payload: CreateZonePayload): Promise<EnterpriseZoneItem> {
	const { data } = await http.post<ZoneApiDto>("/api/zones", {
		name: payload.name,
		location: payload.location,
		pincode: payload.pincode,
		latitude: payload.latitude,
		longitude: payload.longitude,
		description: payload.description,
		admin: payload.admin ?? null,
	});
	return mapZoneApiDto(data);
}

export async function updateZone(zoneId: string, payload: UpdateZonePayload): Promise<EnterpriseZoneItem> {
	const { data } = await http.put<ZoneApiDto>(`/api/zones/${encodeURIComponent(zoneId)}`, {
		name: payload.name,
		location: payload.location,
		pincode: payload.pincode,
		latitude: payload.latitude,
		longitude: payload.longitude,
		description: payload.description,
		version: payload.version,
	});
	return mapZoneApiDto(data);
}

export async function changeZoneStatus(
	zoneId: string,
	payload: {
		status: ZoneStatusValue;
		version: number;
		confirmDeactivation?: boolean;
		expectedAffectedMeters?: number | null;
	},
): Promise<ZoneStatusChangeDto> {
	const { data } = await http.patch<{
		zone: ZoneApiDto | null;
		affectedMeters?: number;
		activeMeterCount?: number;
		confirmationRequired: boolean;
		changed?: boolean;
		statusChanged?: boolean;
	}>(`/api/zones/${encodeURIComponent(zoneId)}/status`, {
		status: toZoneStatusApiValue(payload.status),
		version: payload.version,
		confirmDeactivation: payload.confirmDeactivation ?? false,
		expectedAffectedMeters: payload.expectedAffectedMeters ?? null,
	});
	const rawMeterCount = data.affectedMeters ?? data.activeMeterCount;
	if (typeof rawMeterCount !== "number" || !Number.isFinite(rawMeterCount)) {
		throw new Error("Zone status response did not include a valid active meter count.");
	}
	const statusChanged =
		typeof data.changed === "boolean"
			? data.changed
			: Boolean(data.statusChanged);
	return {
		zone: data.zone ? mapZoneApiDto(data.zone) : null,
		activeMeterCount: rawMeterCount,
		confirmationRequired: Boolean(data.confirmationRequired),
		statusChanged,
	};
}

export async function getActiveZoneAdmins(signal?: AbortSignal): Promise<EnterpriseUserItem[]> {
	const res = await getUsers({ role: ["ZoneAdmin"], status: "Active", page: 1, pageSize: 100 }, signal);
	return res.items;
}

interface MeterListApiDto {
	id: string;
	meterNumber: string;
	ownerName: string;
	zoneId: string;
	zoneName: string;
	status: ApiEnum<MeterStatusValue>;
	lastReading: number;
	lastReadingAt: string | null;
}

interface MeterDetailsApiDto extends MeterListApiDto {
	ownerUserId?: string | null;
	tariffCategory: ApiEnum<TariffCategoryValue>;
	installedDate: string;
	address: string | null;
	deactivatedReason?: string | null;
	deactivatedAt?: string | null;
}

function mapMeterListItem(item: MeterListApiDto): EnterpriseMeterItem {
	return {
		...item,
		status: mapMeterStatus(item.status),
	};
}

function mapMeterDetailsItem(item: MeterDetailsApiDto): EnterpriseMeterDetails {
	return {
		...item,
		ownerUserId: item.ownerUserId ?? null,
		status: mapMeterStatus(item.status),
		tariffCategory: mapTariffCategory(item.tariffCategory),
		deactivatedReason: item.deactivatedReason ?? null,
		deactivatedAt: item.deactivatedAt ?? null,
	};
}

export async function getEnterpriseMeterStatusHistory(
	meterId: string,
	signal?: AbortSignal,
): Promise<EnterpriseMeterStatusHistoryItem[]> {
	const { data } = await http.get<EnterpriseMeterStatusHistoryItem[]>(
		`/api/meters/${encodeURIComponent(meterId)}/history`,
		{ signal },
	);
	return data;
}

export async function getMetersPaged(
	params: {
		zoneId?: string;
		status?: string;
		search?: string;
		sortBy?: string;
		sortDir?: "asc" | "desc";
		page?: number;
		pageSize?: number;
	},
	signal?: AbortSignal,
): Promise<PagedResult<EnterpriseMeterItem>> {
	const { data } = await http.get<PagedResult<MeterListApiDto>>("/api/meters", {
		params: {
			zoneId: params.zoneId && params.zoneId !== "All" ? params.zoneId : undefined,
			status: params.status && params.status !== "All" ? params.status : undefined,
			search: params.search || undefined,
			sortBy: params.sortBy || undefined,
			sortDir: params.sortDir || undefined,
			page: params.page ?? 1,
			pageSize: params.pageSize ?? 10,
		},
		signal,
	});
	return {
		...data,
		items: data.items.map(mapMeterListItem),
	};
}

export async function getMeterSummary(zoneId?: string, signal?: AbortSignal): Promise<MeterSummaryDto> {
	const { data } = await http.get<MeterSummaryDto>("/api/meters/summary", {
		params: zoneId && zoneId !== "All" ? { zoneId } : undefined,
		signal,
	});
	return data;
}

export async function getMeterById(meterId: string, signal?: AbortSignal): Promise<EnterpriseMeterDetails> {
	const { data } = await http.get<MeterDetailsApiDto>(`/api/meters/${encodeURIComponent(meterId)}`, { signal });
	return mapMeterDetailsItem(data);
}

export async function createMeter(payload: SaveMeterPayload): Promise<EnterpriseMeterDetails> {
	const { data } = await http.post<MeterDetailsApiDto>("/api/meters", {
		meterNumber: payload.meterNumber,
		customerId: payload.customerId,
		zoneId: payload.zoneId,
		tariffCategory: toTariffCategoryApiValue(payload.tariffCategory),
		status: toMeterStatusApiValue(payload.status),
		lastReading: payload.lastReading ?? 0,
	});
	return mapMeterDetailsItem(data);
}

export async function updateMeter(
	meterId: string,
	payload: SaveMeterPayload,
): Promise<EnterpriseMeterDetails> {
	const { data } = await http.put<MeterDetailsApiDto>(`/api/meters/${encodeURIComponent(meterId)}`, {
		meterNumber: payload.meterNumber,
		customerId: payload.customerId,
		zoneId: payload.zoneId,
		tariffCategory: toTariffCategoryApiValue(payload.tariffCategory),
		status: toMeterStatusApiValue(payload.status),
	});
	return mapMeterDetailsItem(data);
}

export async function updateMeterStatus(
	meterId: string,
	status: MeterStatusValue,
	reason?: string,
): Promise<EnterpriseMeterDetails> {
	const { data } = await http.patch<MeterDetailsApiDto>(
		`/api/meters/${encodeURIComponent(meterId)}/status`,
		{ status: toMeterStatusApiValue(status), reason: reason?.trim() || undefined },
	);
	return mapMeterDetailsItem(data);
}

export async function assignZoneAdmin(
	zoneId: string,
	payload: {
		version: number;
		existingAdminUserId?: string;
		newAdmin?: { fullName: string; email: string; phoneNumber?: string };
	},
): Promise<EnterpriseZoneItem> {
	const { data } = await http.put<EnterpriseZoneItem>(
		`/api/zones/${encodeURIComponent(zoneId)}/admin`,
		payload,
	);
	return data;
}

export async function exportEnterpriseMetersCsv(params: {
	zoneId?: string;
	status?: string;
	search?: string;
	sortBy?: string;
	sortDir?: "asc" | "desc";
}): Promise<string> {
	return downloadAuthenticatedFile(
		"/api/meters/export",
		{
			zoneId: params.zoneId && params.zoneId !== "All" ? params.zoneId : undefined,
			status: params.status && params.status !== "All" ? params.status : undefined,
			search: params.search || undefined,
			sortBy: params.sortBy || undefined,
			sortDir: params.sortDir || undefined,
		},
		"meters.csv",
	);
}

export interface EnterpriseZoneCustomerItem {
	id: string;
	name: string;
	email: string;
	phone: string;
	zoneId: string | null;
	zoneName: string | null;
	meterCount: number;
	status: "Active" | "Inactive";
}

export interface EnterpriseMeterReadingItem {
	timestamp: string;
	value: number;
	difference: number | null;
	notes: string | null;
}

export interface EnterpriseMeterReportDto {
	meterId: string;
	meterNumber: string;
	fromDate: string;
	toDate: string;
	totalConsumptionKwh: number;
	averageDailyKwh: number;
	peakDailyKwh: number;
}

const COORDINATE_NUMBER_REGEX = /^[+-]?(?:\d+\.?\d*|\.\d+)$/;

export function hasValidZoneCoordinates(
	latitude: number | null | undefined,
	longitude: number | null | undefined,
): boolean {
	return (
		typeof latitude === "number" &&
		Number.isFinite(latitude) &&
		latitude >= -90 &&
		latitude <= 90 &&
		typeof longitude === "number" &&
		Number.isFinite(longitude) &&
		longitude >= -180 &&
		longitude <= 180
	);
}

function formatCoordinateComponent(value: number): string {
	const rounded = Number(value.toFixed(6));
	const decimalPart = String(rounded).split(".")[1] ?? "";
	return rounded.toFixed(Math.max(4, decimalPart.length));
}

export function formatZoneCoordinates(
	latitude: number | null | undefined,
	longitude: number | null | undefined,
): string {
	if (
		typeof latitude !== "number" ||
		typeof longitude !== "number" ||
		!hasValidZoneCoordinates(latitude, longitude)
	) {
		return "Location not added";
	}
	return `${formatCoordinateComponent(latitude)}, ${formatCoordinateComponent(longitude)}`;
}

export function parseZoneCoordinates(
	latitudeRaw: string,
	longitudeRaw: string,
	required = true,
): { latitude: number | null; longitude: number | null; fieldErrors: Record<string, string> } {
	const latTrim = latitudeRaw.trim();
	const lngTrim = longitudeRaw.trim();
	const fieldErrors: Record<string, string> = {};

	if (!required && !latTrim && !lngTrim) {
		return { latitude: null, longitude: null, fieldErrors };
	}

	if (!latTrim) {
		fieldErrors.latitude = "Latitude is required (-90 to 90).";
	} else if (!COORDINATE_NUMBER_REGEX.test(latTrim)) {
		fieldErrors.latitude = "Latitude must be a valid decimal number.";
	} else {
		const latNum = Number(latTrim);
		if (!Number.isFinite(latNum) || latNum < -90 || latNum > 90) {
			fieldErrors.latitude = "Latitude must be between -90 and 90.";
		}
	}

	if (!lngTrim) {
		fieldErrors.longitude = "Longitude is required (-180 to 180).";
	} else if (!COORDINATE_NUMBER_REGEX.test(lngTrim)) {
		fieldErrors.longitude = "Longitude must be a valid decimal number.";
	} else {
		const lngNum = Number(lngTrim);
		if (!Number.isFinite(lngNum) || lngNum < -180 || lngNum > 180) {
			fieldErrors.longitude = "Longitude must be between -180 and 180.";
		}
	}

	if (Object.keys(fieldErrors).length > 0) {
		return { latitude: null, longitude: null, fieldErrors };
	}

	return {
		latitude: Number(latTrim),
		longitude: Number(lngTrim),
		fieldErrors,
	};
}

export async function getActiveCustomers(zoneId?: string, signal?: AbortSignal): Promise<CustomerOptionItem[]> {
	const { data } = await http.get<
		PagedResult<{
			id: string;
			name: string;
			email: string;
			zoneId: string | null;
			zoneName: string | null;
			meterCount?: number;
			status: ApiEnum<"Active" | "Inactive">;
		}>
	>("/api/customers", {
		params: {
			zoneId: zoneId || undefined,
			status: "Active",
			page: 1,
			pageSize: 100,
		},
		signal,
	});
	return data.items.map((c) => ({
		...c,
		status: mapUserStatus(c.status),
	}));
}

export async function getZoneCustomers(zoneId: string, signal?: AbortSignal): Promise<EnterpriseZoneCustomerItem[]> {
	const { data } = await http.get<
		PagedResult<{
			id: string;
			name: string;
			email: string;
			phone: string;
			zoneId: string | null;
			zoneName: string | null;
			meterCount: number;
			status: ApiEnum<"Active" | "Inactive">;
		}>
	>("/api/customers", {
		params: {
			zoneId,
			page: 1,
			pageSize: 100,
			sortBy: "name",
			sortDir: "asc",
		},
		signal,
	});
	return data.items.map((c) => ({
		...c,
		status: mapUserStatus(c.status),
	}));
}

export async function getEnterpriseMeterReadings(
	meterId: string,
	range: "day" | "week" | "month" | "year" = "month",
	page = 1,
	pageSize = 20,
	signal?: AbortSignal,
): Promise<PagedResult<EnterpriseMeterReadingItem>> {
	const { data } = await http.get<PagedResult<EnterpriseMeterReadingItem>>(
		`/api/meters/${encodeURIComponent(meterId)}/readings`,
		{ params: { range, page, pageSize }, signal },
	);
	return data;
}

export async function getEnterpriseMeterReport(
	meterId: string,
	from?: string,
	to?: string,
	signal?: AbortSignal,
): Promise<EnterpriseMeterReportDto> {
	const { data } = await http.get<EnterpriseMeterReportDto>("/api/reports/meter", {
		params: { meterId, from, to },
		signal,
	});
	return data;
}

export async function exportEnterpriseMeterReportCsv(meterId: string, from?: string, to?: string): Promise<string> {
	return downloadAuthenticatedFile(
		"/api/reports/meter/export",
		{ meterId, from, to },
		`meter-report-${meterId}.csv`,
	);
}

export async function exportEnterpriseMeterReportPdf(meterId: string, from?: string, to?: string): Promise<string> {
	return downloadAuthenticatedFile(
		"/api/reports/meter/export-pdf",
		{ meterId, from, to },
		`meter-report-${meterId}.pdf`,
	);
}

export async function getZoneUsers(zoneId: string, signal?: AbortSignal): Promise<EnterpriseUserItem[]> {
	const queryParams = new URLSearchParams();
	queryParams.set("zoneId", zoneId);
	queryParams.set("page", "1");
	queryParams.set("pageSize", "100");
	const { data } = await http.get<
		PagedResult<{
			id: string;
			name: string;
			email: string;
			role: ApiEnum<"EndUser" | "ZoneAdmin" | "Enterprise">;
			zoneName: string | null;
			status: ApiEnum<"Active" | "Inactive">;
		}>
	>("/api/users", { params: queryParams, signal });
	return data.items.map((u) => ({
		...u,
		role: mapUserRole(u.role),
		status: mapUserStatus(u.status),
	}));
}
