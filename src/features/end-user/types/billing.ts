export type BillStatus = 0 | 1 | 2;
export type BillStatusFilter = "Pending" | "Paid" | "Overdue";
export type MeterStatus = 0 | 1 | 2 | 3;
export type MeterReadingRange = "day" | "week" | "month" | "year";

export interface BillListItemDto {
	id: string;
	billingMonth: string;
	unitsKwh: number;
	amount: number;
	dueDate: string;
	status: BillStatus;
	paidOn: string | null;
	meterId: string | null;
	meterNumber: string | null;
	energyCharge: number;
	fixedCharge: number;
	tax: number;
	lateFee: number;
}

export interface BillDayDto {
	date: string;
	reading: number;
	consumption: number;
	cost: number;
}

export interface BillDetailsDto {
	id: string;
	billingMonth: string;
	unitsKwh: number;
	amount: number;
	dueDate: string;
	status: BillStatus;
	paidOn: string | null;
	days: BillDayDto[];
	meterId: string | null;
	meterNumber: string | null;
	energyCharge: number;
	fixedCharge: number;
	tax: number;
	lateFee: number;
}

export interface MeterListItemDto {
	id: string;
	meterNumber: string;
	ownerName: string;
	zoneId: string;
	zoneName: string;
	status: MeterStatus;
	lastReading: number;
	lastReadingAt: string | null;
}

export interface MeterReadingDto {
	timestamp: string;
	value: number;
	difference: number | null;
	notes: string | null;
}
