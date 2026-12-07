export type ApiEnum<T extends string> = T | number;

export function mapBillStatus(value: ApiEnum<"Pending" | "Paid" | "Overdue">): "Pending" | "Paid" | "Overdue" {
	if (value === 1 || value === "Paid") return "Paid";
	if (value === 2 || value === "Overdue") return "Overdue";
	return "Pending";
}

export function mapMeterStatus(
	value: ApiEnum<"Active" | "Inactive" | "Faulty" | "Retired">,
): "Active" | "Inactive" | "Faulty" | "Retired" {
	if (value === 1 || value === "Inactive") return "Inactive";
	if (value === 2 || value === "Faulty") return "Faulty";
	if (value === 3 || value === "Retired") return "Retired";
	return "Active";
}

export function mapNotificationType(
	value: ApiEnum<"Billing" | "MeterAlert" | "System">,
): "Billing" | "MeterAlert" | "System" {
	if (value === 1 || value === "MeterAlert") return "MeterAlert";
	if (value === 2 || value === "System") return "System";
	return "Billing";
}

export function mapAlertSeverity(value: ApiEnum<"Info" | "Warning" | "Critical">): "Info" | "Warning" | "Critical" {
	if (value === 2 || value === "Critical") return "Critical";
	if (value === 1 || value === "Warning") return "Warning";
	return "Info";
}

export function mapAlertStatus(value: ApiEnum<"Open" | "Acknowledged" | "Resolved">): "Open" | "Acknowledged" | "Resolved" {
	if (value === 2 || value === "Resolved") return "Resolved";
	if (value === 1 || value === "Acknowledged") return "Acknowledged";
	return "Open";
}

export function mapAuditStatus(value: ApiEnum<"Success" | "Failure">): "Success" | "Failure" {
	if (value === 1 || value === "Failure") return "Failure";
	return "Success";
}

export function mapUserRole(value: ApiEnum<"EndUser" | "ZoneAdmin" | "Enterprise">): "EndUser" | "ZoneAdmin" | "Enterprise" {
	if (value === 1 || value === "ZoneAdmin") return "ZoneAdmin";
	if (value === 2 || value === "Enterprise") return "Enterprise";
	return "EndUser";
}

export function mapUserStatus(value: ApiEnum<"Active" | "Inactive">): "Active" | "Inactive" {
	if (value === 1 || value === "Inactive") return "Inactive";
	return "Active";
}

export function mapZoneStatus(value: ApiEnum<"Active" | "Inactive">): "Active" | "Inactive" {
	if (value === 1 || value === "Inactive") return "Inactive";
	return "Active";
}

export function mapTariffCategory(
	value: ApiEnum<"Residential" | "Commercial" | "Industrial" | "Agricultural">,
): "Residential" | "Commercial" | "Industrial" | "Agricultural" {
	if (value === 1 || value === "Commercial") return "Commercial";
	if (value === 2 || value === "Industrial") return "Industrial";
	if (value === 3 || value === "Agricultural") return "Agricultural";
	return "Residential";
}

export function toZoneStatusApiValue(status: "Active" | "Inactive"): number {
	return status === "Inactive" ? 1 : 0;
}

export function toMeterStatusApiValue(status: "Active" | "Inactive" | "Faulty" | "Retired"): number {
	if (status === "Inactive") return 1;
	if (status === "Faulty") return 2;
	if (status === "Retired") return 3;
	return 0;
}

export function toTariffCategoryApiValue(
	category: "Residential" | "Commercial" | "Industrial" | "Agricultural",
): number {
	if (category === "Commercial") return 1;
	if (category === "Industrial") return 2;
	if (category === "Agricultural") return 3;
	return 0;
}

export function toAlertStatusApiValue(status: "Open" | "Acknowledged" | "Resolved"): number {
	if (status === "Acknowledged") return 1;
	if (status === "Resolved") return 2;
	return 0;
}

export function toNotificationTypeApiValue(type: "Billing" | "MeterAlert" | "System" | number): number {
	if (typeof type === "number") return type;
	if (type === "MeterAlert") return 1;
	if (type === "System") return 2;
	return 0;
}
