export type Period = "day" | "week" | "month" | "year";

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
}

export interface ConsumptionPointDto {
	label: string;
	valueKwh: number;
}

export interface DashboardData {
	userName: string;
	currentConsumption: number | null;
	currentBill: number | null;
	activeMeters: number | null;
	unreadAlerts: number | null;
	consumption: ConsumptionPointDto[];
}
