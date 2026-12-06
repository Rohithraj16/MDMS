export type MeterStatus = "Active" | "Inactive" | "Maintenance";

export interface Meter {
  id: string;
  meterNumber?: string;
  ownerName?: string;
  zone: string;
  status: MeterStatus;
  readingKwh: number;
  lastUpdated: string;
}
