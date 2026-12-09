import type { ConsumptionPointDto, ConsumptionRange } from "../../../types/consumption";
import type { BillListItemDto } from "./billing";
import type { PaymentHistoryItemDto } from "../services/billingApi";

export type Period = ConsumptionRange;
export type { ConsumptionPointDto } from "../../../types/consumption";

export interface DashboardMeterStatusDto {
	id: string;
	meterNumber: string;
	zoneName: string;
	status: 0 | 1 | 2 | 3;
	tariffCategory: 0 | 1 | 2 | 3;
	lastReading: number;
	lastReadingAt: string | null;
	deactivatedReason: string | null;
}

export interface DashboardNotificationItemDto {
	id: string;
	type: 0 | 1 | 2;
	message: string;
	isRead: boolean;
	createdAt: string;
}

export interface DashboardAlertItemDto {
	id: string;
	meterNumber: string;
	type: number;
	severity: 0 | 1 | 2;
	status: 0 | 1 | 2;
	details: string | null;
	createdAt: string;
}

export interface EndUserDashboardDto {
	userName: string;
	zoneName: string | null;
	today: string;
	lastSyncedTime: string | null;
	dataSourceMeterNumber: string | null;
	currentConsumptionKwh: number | null;
	thisMonthBillAmount: number | null;
	thisMonthBillDueDate: string | null;
	outstandingBalance: number;
	lastPaymentAmount: number | null;
	lastPaymentPaidOn: string | null;
	activeMeterCount: number;
	unreadAlertCount: number;
	currentMonthConsumptionKwh: number | null;
	latestReadingValue?: number | null;
	openMeterAlertCount?: number;
	openSupportTicketCount?: number;
	meters?: DashboardMeterStatusDto[];
	recentBills?: BillListItemDto[];
	recentPayments?: PaymentHistoryItemDto[];
	recentNotifications?: DashboardNotificationItemDto[];
	recentAlerts?: DashboardAlertItemDto[];
}

export interface DashboardData {
	userName: string;
	zoneName: string | null;
	currentConsumption: number | null;
	currentMonthConsumption: number;
	currentBill: number | null;
	nextDueDate: string | null;
	activeMeters: number;
	unreadNotifications: number;
	openMeterAlerts: number;
	openSupportTickets: number;
	outstandingBalance: number;
	lastPaymentAmount: number | null;
	lastPaymentPaidOn: string | null;
	latestReadingValue: number | null;
	dataSourceMeterNumber: string | null;
	lastSyncedAt: string | null;
	meters: DashboardMeterStatusDto[];
	recentBills: BillListItemDto[];
	recentPayments: PaymentHistoryItemDto[];
	recentNotifications: DashboardNotificationItemDto[];
	recentAlerts: DashboardAlertItemDto[];
	consumption: ConsumptionPointDto[];
}
