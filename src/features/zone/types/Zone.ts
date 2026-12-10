import type { MeterListItemDto, TariffCategory } from "./Meter";

export type DashboardPeriod = "weekly" | "monthly";
export type UserStatus = 0 | 1;
export type AlertSeverity = 0 | 1 | 2;
export type AlertStatus = 0 | 1 | 2;
export type AlertStatusFilter = "Open" | "Acknowledged" | "Resolved";

export interface ZoneOverdueCustomerDto {
	customerId: string;
	customerName: string;
	email: string;
	overdueBillCount: number;
	overdueAmount: number;
	earliestDueDate: string;
}

export interface ZoneActivityItemDto {
	id: string;
	action: string;
	actorName: string;
	resource: string;
	status: 0 | 1;
	timestamp: string;
}

export interface ZoneDashboardDto {
	zoneId: string;
	zoneName: string;
	activeMeters: number;
	averageDailyUsageKwh: number | null;
	pendingAlerts: number;
	period: DashboardPeriod;
	dataThrough: string | null;
	consumption: ZoneDashboardConsumptionPointDto[];
	totalCustomers: number;
	totalBills: number;
	totalConsumptionKwh: number;
	outstandingAmount: number;
	criticalAlerts: number;
	adminName?: string | null;
	totalMeters?: number;
	inactiveMeters?: number;
	faultyOrRetiredMeters?: number;
	averageUsagePercent?: number | null;
	collectedAmount?: number;
	collectionRatePercent?: number;
	overdueCustomerCount?: number;
	lastSyncedAt?: string | null;
	overdueCustomers?: ZoneOverdueCustomerDto[];
	recentAlerts?: AlertDto[];
	recentActivity?: ZoneActivityItemDto[];
}

export interface ZoneDashboardConsumptionPointDto {
	label: string;
	usageKwh: number;
}

export interface CustomerListItemDto {
	id: string;
	name: string;
	email: string;
	phone: string;
	zoneId: string | null;
	zoneName: string | null;
	meterCount: number;
	status: UserStatus;
}

export interface CustomerDetailsDto extends CustomerListItemDto {
	meters: MeterListItemDto[];
}

export interface DailyUsageDto {
	date: string;
	consumptionKwh: number;
}

export interface MeterUsageSummaryDto {
	meterId: string;
	meterNumber: string;
	totalKwh: number;
	averageDailyKwh: number;
	peakDailyKwh: number;
}

export interface ZoneTrendDto {
	dailyUsage: DailyUsageDto[];
	meterSummaries: MeterUsageSummaryDto[];
}

export interface AlertDto {
	id: string;
	title: string;
	severity: AlertSeverity;
	status: AlertStatus;
	createdAt: string;
	meterNumber: string;
	zoneId: string;
	zoneName: string;
	details?: string | null;
	note?: string | null;
	lastChangedAt?: string | null;
}

export interface ZoneSettingsDto {
	highConsumption: number | null;
	lowVoltageThresholdVolts?: number | null;
	highVoltageThresholdVolts?: number | null;
	emailNotificationsEnabled?: boolean | null;
	smsNotificationsEnabled?: boolean | null;
	inAppNotificationsEnabled?: boolean | null;
	lowConsumptionThresholdKwh?: number | null;
	abnormalReadingFrequencyMinutes?: number | null;
	inactiveMeterDays?: number | null;
	alertNotificationsEnabled: boolean | null;
	defaultTariffCategory: TariffCategory | null;
	unsupportedFields: string[];
}
