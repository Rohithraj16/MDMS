export type MeterStatus = 0 | 1 | 2 | 3;
export type MeterStatusFilter = "Active" | "Inactive" | "Faulty" | "Retired";
export type TariffCategory = 0 | 1 | 2 | 3;

export interface MeterListItemDto {
	id: string;
	meterNumber: string;
	ownerName: string;
	zoneId: string;
	zoneName: string;
	status: MeterStatus;
	lastReading: number;
	lastReadingAt: string | null;
	deactivatedReason?: string | null;
	deactivatedAt?: string | null;
}

export interface MeterDetailsDto extends MeterListItemDto {
	address: string | null;
	installedDate: string;
	tariffCategory: TariffCategory;
	ownerUserId?: string | null;
}

export interface MeterStatusHistoryItemDto {
	id: string;
	action: string;
	details: string;
	actorName: string;
	timestamp: string;
}
