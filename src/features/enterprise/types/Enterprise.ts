export type ZoneStatus = 0 | 1;
export type MeterStatus = 0 | 1 | 2 | 3;
export type UserRole = 0 | 1 | 2;
export type UserStatus = 0 | 1;
export type AlertSeverity = 0 | 1 | 2;
export type AlertStatus = 0 | 1 | 2;
export type AuditLogStatus = 0 | 1;
export type ZoneComparisonPeriod = "Week" | "Month" | "Year";

export interface ZoneDto {
  id: string;
  name: string;
  location: string;
  pincode: string;
  latitude: number | null;
  longitude: number | null;
  description: string | null;
  adminName: string | null;
  totalMeters: number;
  status: ZoneStatus;
  version: number;
}

export interface MeterListItemDto {
  id: string;
  meterNumber: string;
  ownerName: string;
  zoneId: string;
  zoneName: string;
  details?: string | null;
  note?: string | null;
  lastChangedAt?: string | null;
  status: MeterStatus;
  lastReading: number;
  lastReadingAt: string | null;
}

export interface UserListItemDto {
  id: string;
  name: string;
  email: string;
  role: UserRole;
  zoneName: string | null;
  status: UserStatus;
}

export interface UserStatusSummaryDto {
  year: number;
  active: number;
  deactivated: number;
}

export interface ZoneConsumptionDto {
  zoneId: string;
  zoneName: string;
  totalConsumptionKwh: number;
}

export interface CriticalAlertDto {
  id: string;
  createdAt: string;
  severity: AlertSeverity;
  status: AlertStatus;
  zoneName: string;
  meterNumber: string;
}

export interface EnterpriseZonePerformanceDto {
  zoneId: string;
  zoneName: string;
  customerCount: number;
  meterCount: number;
  activeMeterCount: number;
  consumptionKwh: number;
  billedAmount: number;
  collectedAmount: number;
  outstandingAmount: number;
  collectionRatePercent: number;
  criticalAlertCount: number;
}

export interface EnterpriseOverdueCustomerDto {
  customerId: string;
  customerName: string;
  email: string;
  overdueBillCount: number;
  overdueAmount: number;
  earliestDueDate: string;
}

export interface EnterpriseActivityItemDto {
  id: string;
  action: string;
  actorName: string;
  resource: string;
  status: AuditLogStatus;
  timestamp: string;
}

export interface EnterpriseDashboardDto {
  totalZones: number;
  totalMeters: number;
  criticalAlertCount: number;
  consumptionPerZone: ZoneConsumptionDto[];
  recentCriticalAlerts: CriticalAlertDto[];
  totalConsumptionKwh: number;
  totalBills: number;
  outstandingAmount: number;
  successfulPaymentsAmount: number;
  paymentCount: number;
  adminName?: string | null;
  totalCustomers?: number;
  activeMeters?: number;
  pendingApprovalCount?: number;
  openSupportTicketCount?: number;
  overdueCustomerCount?: number;
  collectionRatePercent?: number;
  lastSyncedAt?: string | null;
  zonePerformance?: EnterpriseZonePerformanceDto[];
  overdueCustomers?: EnterpriseOverdueCustomerDto[];
  recentActivity?: EnterpriseActivityItemDto[];
}

export interface ZoneComparisonDto {
  zoneId: string;
  zoneName: string;
  totalConsumptionKwh: number;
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
}

export interface AlertSummaryDto {
  pendingCount: number;
  criticalCount: number;
}

export interface AuditLogDto {
  id: string;
  timestamp: string;
  userName: string;
  action: string;
  resource: string;
  status: AuditLogStatus;
}

export interface EnterpriseSettingsDto {
  currency: string | null;
  unsupportedFields: string[];
}

export type ZoneStatusFilter = "Active" | "Inactive";
export type MeterStatusFilter = "Active" | "Inactive" | "Faulty" | "Retired";
export type UserRoleFilter = "EndUser" | "ZoneAdmin" | "Enterprise";
export type UserStatusFilter = "Active" | "Inactive";
export type AlertSeverityFilter = "Info" | "Warning" | "Critical";
export type AlertStatusFilter = "Open" | "Acknowledged" | "Resolved";
export type AuditLogStatusFilter = "Success" | "Failure";
