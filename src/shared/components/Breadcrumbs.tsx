import { Fragment } from "react";
import { Link, useLocation } from "react-router-dom";
import { useAuth } from "../../context";
import { useDevSession } from "../session/DevSession";
import { getActiveRole, ROLE_DASHBOARD_PATHS } from "../layout/menuConfig";

const SEGMENT_LABELS: Record<string, string> = {
	user: "Workspace",
	zone: "Zone Workspace",
	enterprise: "Enterprise Workspace",
	dashboard: "Dashboard",
	bills: "Bills & Payments",
	pay: "Pay Bill",
	payments: "Payment History",
	"meter-data": "Meter Data",
	alerts: "Alerts",
	support: "Help & Support",
	meters: "Meters",
	users: "Users & Customers",
	customers: "Customers",
	approvals: "Approvals",
	reports: "Reports",
	settings: "Settings",
	billing: "Billing",
	zones: "Zones",
	"audit-logs": "Audit Logs",
	profile: "Profile & Settings",
};

function formatSegment(segment: string, prevSegment?: string): string {
	if (SEGMENT_LABELS[segment]) {
		return SEGMENT_LABELS[segment];
	}
	if (prevSegment === "bills") return "Bill Details";
	if (prevSegment === "meters") return "Meter Details";
	if (prevSegment === "zones") return "Zone Details";
	if (prevSegment === "customers") return "Customer Details";
	return segment;
}

export default function Breadcrumbs() {
	const location = useLocation();
	const { user } = useAuth();
	const { session: devSession } = useDevSession();
	const role = getActiveRole(user?.role ?? null, devSession?.role ?? null);
	const homePath = role ? ROLE_DASHBOARD_PATHS[role] : "/login";

	const segments = location.pathname.split("/").filter(Boolean);
	if (segments.length === 0) return null;

	const crumbs: { label: string; to: string }[] = [{ label: "Home", to: homePath }];
	if (segments[0] === "profile") {
		crumbs.push({ label: "Profile & Settings", to: "/profile" });
	} else {
		const roleSegments = segments.slice(1);
		let currentPath = `/${segments[0]}`;
		roleSegments.forEach((seg, index) => {
			currentPath += `/${seg}`;
			const label = formatSegment(seg, roleSegments[index - 1]);
			if (index === 0 && seg === "dashboard") {
				crumbs.push({ label, to: currentPath });
			} else {
				crumbs.push({ label, to: currentPath });
			}
		});
	}

	return (
		<nav className="app-breadcrumbs" aria-label="Breadcrumb">
			<ol className="app-breadcrumbs__list">
				{crumbs.map((crumb, index) => {
					const isLast = index === crumbs.length - 1;
					return (
						<Fragment key={`${crumb.to}-${index}`}>
							{index > 0 && (
								<li className="app-breadcrumbs__sep" aria-hidden="true">
									/
								</li>
							)}
							<li className="app-breadcrumbs__item">
								{isLast ? (
									<span aria-current="page" className="app-breadcrumbs__current">
										{crumb.label}
									</span>
								) : (
									<Link to={crumb.to} className="app-breadcrumbs__link">
										{crumb.label}
									</Link>
								)}
							</li>
						</Fragment>
					);
				})}
			</ol>
		</nav>
	);
}
