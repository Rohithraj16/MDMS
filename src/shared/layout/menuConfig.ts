import type { UserRole } from "../../types/auth";
import type { DevRole } from "../session/DevSession";

export type Role = UserRole;

export interface MenuItem {
	label: string;
	path: string;
}

export const ROLE_LABELS: Record<Role, string> = {
	EndUser: "End user",
	ZoneAdmin: "Zone admin",
	Enterprise: "Enterprise admin",
};

export const ROLE_DASHBOARD_PATHS: Record<Role, string> = {
	EndUser: "/user/dashboard",
	ZoneAdmin: "/zone/dashboard",
	Enterprise: "/enterprise/dashboard",
};

export const DEV_ROLE_TO_ROLE: Record<DevRole, Role> = {
	"end-user": "EndUser",
	zone: "ZoneAdmin",
	enterprise: "Enterprise",
};

export function getActiveRole(
	userRole: Role | null,
	devRole: DevRole | null,
): Role | null {
	return devRole ? DEV_ROLE_TO_ROLE[devRole] : userRole;
}

export const MENUS: Record<Role, MenuItem[]> = {
	EndUser: [
		{ label: "Dashboard", path: "/user/dashboard" },
		{ label: "Bills and payments", path: "/user/bills" },
		{ label: "Payment history", path: "/user/payments" },
		{ label: "Meter data", path: "/user/meter-data" },
		{ label: "Alerts", path: "/user/alerts" },
		{ label: "Help & support", path: "/user/support" },
		{ label: "Profile and settings", path: "/profile" },
	],
	ZoneAdmin: [
		{ label: "Dashboard", path: "/zone/dashboard" },
		{ label: "Meters", path: "/zone/meters" },
		{ label: "Users", path: "/zone/users" },
		{ label: "Approvals", path: "/zone/approvals" },
		{ label: "Support tickets", path: "/zone/support" },
		{ label: "Reports", path: "/zone/reports" },
		{ label: "Alerts", path: "/zone/alerts" },
		{ label: "Settings", path: "/zone/settings" },
		{ label: "Profile and settings", path: "/profile" },
	],
	Enterprise: [
		{ label: "Dashboard", path: "/enterprise/dashboard" },
		{ label: "Billing", path: "/enterprise/billing" },
		{ label: "Approval center", path: "/enterprise/approvals" },
		{ label: "Zones", path: "/enterprise/zones" },
		{ label: "Meters", path: "/enterprise/meters" },
		{ label: "Users and roles", path: "/enterprise/users" },
		{ label: "Support tickets", path: "/enterprise/support" },
		{ label: "Reports", path: "/enterprise/reports" },
		{ label: "Alerts", path: "/enterprise/alerts" },
		{ label: "Audit logs", path: "/enterprise/audit-logs" },
		{ label: "Settings", path: "/enterprise/settings" },
		{ label: "Profile and settings", path: "/profile" },
	],
};
