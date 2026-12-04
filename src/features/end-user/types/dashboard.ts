export type Period = "day" | "week" | "month" | "year";

export interface ConsumptionPoint {
	label: string;
	value: number; // kWh
}

export interface DashboardData {
	userName: string;
	currentConsumption: number | null;
	currentBill: number | null;
	activeMeters: number | null;
	unreadAlerts: number | null;
	consumption: ConsumptionPoint[];
}
