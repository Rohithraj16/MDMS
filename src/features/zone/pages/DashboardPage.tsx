import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { useAuth } from "../../../context";
import { useToast } from "../../../components/common/ToastContext";
import { getErrorMessage } from "../../../services/http";
import PageHeader from "../../../shared/components/PageHeader";
import StatCard from "../../../shared/components/StatCard";
import StatusBadge from "../../../shared/components/StatusBadge";
import AddCustomerDialog from "../../../shared/components/AddCustomerDialog";
import { AnalyticsBarChart, AnalyticsDoughnutChart } from "../../../shared/components/AnalyticsCharts";
import { useActiveZoneId } from "../hooks/useActiveZoneId";
import { formatDate, formatDateTime, formatMoney } from "../../../services/clientPolicy";
import AddMeterDialog from "../components/AddMeterDialog";
import {
	exportZoneReportCsv,
	getZoneConsumption,
	getZoneDashboard,
} from "../services/zoneApi";
import type { ConsumptionPointDto, ConsumptionRange } from "../../../types/consumption";
import type { DashboardPeriod, ZoneDashboardDto } from "../types/Zone";
import "./DashboardPage.css";

const DASHBOARD_SUMMARY_PERIOD: DashboardPeriod = "monthly";

const numberFormatter = new Intl.NumberFormat("en-IN", {
	maximumFractionDigits: 2,
});

function formatIsoDate(date: Date): string {
	const year = date.getUTCFullYear();
	const month = String(date.getUTCMonth() + 1).padStart(2, "0");
	const day = String(date.getUTCDate()).padStart(2, "0");
	return `${year}-${month}-${day}`;
}

function getGreeting(): string {
	const hour = new Date().getHours();
	if (hour < 12) return "Good morning";
	if (hour < 17) return "Good afternoon";
	return "Good evening";
}

export default function DashboardPage() {
	const { user } = useAuth();
	const { error: toastError, success: toastSuccess } = useToast();
	const zoneId = useActiveZoneId();
	const [range, setRange] = useState<ConsumptionRange>("week");
	const [dashboardAttempt, setDashboardAttempt] = useState(0);
	const [dashboard, setDashboard] = useState<ZoneDashboardDto | null>(null);
	const [loadError, setLoadError] = useState("");
	const [dashboardLoadedKey, setDashboardLoadedKey] = useState("");

	const [consumption, setConsumption] = useState<ConsumptionPointDto[]>([]);
	const [consumptionLoadedKey, setConsumptionLoadedKey] = useState("");
	const [consumptionError, setConsumptionError] = useState("");
	const [consumptionAttempt, setConsumptionAttempt] = useState(0);

	const [isAddMeterOpen, setIsAddMeterOpen] = useState(false);
	const [isAddCustomerOpen, setIsAddCustomerOpen] = useState(false);
	const [isExporting, setIsExporting] = useState(false);

	const activeDashboardKey = zoneId ?? "";
	const activeConsumptionKey = zoneId ? `${zoneId}:${range}` : "";

	useEffect(() => {
		if (!zoneId) return;
		const controller = new AbortController();
		getZoneDashboard(zoneId, DASHBOARD_SUMMARY_PERIOD, controller.signal)
			.then((data) => {
				if (!controller.signal.aborted) {
					setDashboard(data);
					setLoadError("");
					setDashboardLoadedKey(activeDashboardKey);
				}
			})
			.catch((err: unknown) => {
				if (!controller.signal.aborted) {
					setLoadError(getErrorMessage(err));
					setDashboardLoadedKey(activeDashboardKey);
				}
			});
		return () => controller.abort();
	}, [activeDashboardKey, dashboardAttempt, zoneId]);

	useEffect(() => {
		if (!zoneId) return;
		const controller = new AbortController();
		getZoneConsumption(zoneId, range, controller.signal)
			.then((data) => {
				if (!controller.signal.aborted) {
					setConsumption(data);
					setConsumptionError("");
					setConsumptionLoadedKey(activeConsumptionKey);
				}
			})
			.catch((err: unknown) => {
				if (!controller.signal.aborted) {
					setConsumptionError(getErrorMessage(err));
					setConsumptionLoadedKey(activeConsumptionKey);
				}
			});
		return () => controller.abort();
	}, [activeConsumptionKey, consumptionAttempt, range, zoneId]);

	const resolvedLoadError =
		zoneId === null
			? "A signed-in zone-admin account is required to load this dashboard."
			: loadError;
	const effectiveLoadingDashboard = Boolean(zoneId) && !dashboard && !resolvedLoadError && dashboardLoadedKey !== activeDashboardKey;
	const effectiveLoadingConsumption = Boolean(zoneId) && consumption.length === 0 && !consumptionError && consumptionLoadedKey !== activeConsumptionKey;

	useEffect(() => {
		if (!zoneId) return;
		const timer = window.setInterval(() => {
			setDashboardAttempt((value) => value + 1);
			setConsumptionAttempt((value) => value + 1);
		}, 10_000);
		return () => window.clearInterval(timer);
	}, [zoneId]);

	async function generateReport() {
		if (!dashboard) return;
		setIsExporting(true);
		try {
			const now = new Date();
			const to = formatIsoDate(now);
			const fromDate = new Date(now);
			if (range === "week") {
				fromDate.setUTCDate(fromDate.getUTCDate() - 6);
			} else if (range === "month") {
				fromDate.setUTCDate(1);
			} else if (range === "year") {
				fromDate.setUTCMonth(0, 1);
			}
			await exportZoneReportCsv(dashboard.zoneId, formatIsoDate(fromDate), to);
			toastSuccess("Zone consumption report CSV downloaded.");
		} catch (error: unknown) {
			toastError(getErrorMessage(error));
		} finally {
			setIsExporting(false);
		}
	}

	const statsLoading = effectiveLoadingDashboard;
	const statsUnavailable = Boolean(resolvedLoadError) && !dashboard;
	const adminDisplayName = dashboard?.adminName || user?.name || "Zone Admin";
	const inactiveCount = dashboard?.inactiveMeters ?? 0;
	const faultyCount = dashboard?.faultyOrRetiredMeters ?? 0;
	const totalMeters = dashboard?.totalMeters ?? dashboard?.activeMeters ?? 0;
	const utilizationPct =
		totalMeters > 0
			? Math.round(((dashboard?.activeMeters ?? 0) / totalMeters) * 100)
			: 0;

	return (
		<div className="zone-dashboard">
			<PageHeader
				title={`${getGreeting()}, ${adminDisplayName}!`}
				subtitle={
					dashboard
						? `${dashboard.zoneName} Zone · Last synced ${dashboard.lastSyncedAt ? formatDateTime(dashboard.lastSyncedAt) : "Awaiting readings"}`
						: "Monitor customers, meters, consumption, and alerts for your assigned zone."
				}
				actions={
					<div className="zone-dashboard__actions">
						<button
							className="zone-dashboard__button zone-dashboard__button--secondary"
							type="button"
							onClick={() => setIsAddCustomerOpen(true)}
							disabled={zoneId === null}
						>
							Add Customer
						</button>
						<button
							className="zone-dashboard__button zone-dashboard__button--secondary"
							type="button"
							onClick={() => setIsAddMeterOpen(true)}
							disabled={zoneId === null}
						>
							Add Meter
						</button>
						<button
							className="zone-dashboard__button zone-dashboard__button--primary"
							type="button"
							onClick={() => void generateReport()}
							disabled={!dashboard || statsLoading || isExporting}
						>
							{isExporting ? "Exporting…" : "Generate Report"}
						</button>
					</div>
				}
			/>

			{resolvedLoadError && <p className="zone-dashboard__error" role="alert">{resolvedLoadError}</p>}

			<section className="zone-dashboard__stats" aria-label="Zone primary metrics">
				<StatCard
					label="Total Customers"
					value={statsLoading ? "…" : statsUnavailable ? "—" : (dashboard?.totalCustomers ?? 0)}
					description="Registered end users in your zone"
					icon="👥"
					accent="blue"
					to="/zone/users"
				/>
				<StatCard
					label="Active Meters"
					value={statsLoading ? "…" : statsUnavailable ? "—" : (dashboard?.activeMeters ?? 0)}
					description={`Of ${totalMeters} total · ${utilizationPct}% meter utilization`}
					icon="⚡"
					accent="green"
					to="/zone/meters"
				/>
				<StatCard
					label="Inactive Meters"
					value={statsLoading ? "…" : statsUnavailable ? "—" : (inactiveCount + faultyCount)}
					description={`${inactiveCount} inactive · ${faultyCount} faulty/retired`}
					icon="⏸"
					accent="orange"
					to="/zone/meters"
				/>
				<StatCard
					label="Zone Consumption"
					value={statsLoading ? "…" : statsUnavailable ? "—" : `${numberFormatter.format(dashboard?.totalConsumptionKwh ?? 0)} kWh`}
					description={
						dashboard?.averageUsagePercent != null
							? `${dashboard.averageUsagePercent >= 0 ? "+" : ""}${dashboard.averageUsagePercent.toFixed(1)}% vs enterprise avg`
							: "Measured usage this month"
					}
					icon="📊"
					accent="green"
				/>
				<StatCard
					label="Outstanding Bills"
					value={statsLoading ? "…" : statsUnavailable ? "—" : formatMoney(dashboard?.outstandingAmount ?? 0)}
					description={`${dashboard?.totalBills ?? 0} bills · ${dashboard?.collectionRatePercent ?? 0}% collected (${formatMoney(dashboard?.collectedAmount ?? 0)})`}
					icon="₹"
					accent="orange"
				/>
				<StatCard
					label="Critical Alerts"
					value={statsLoading ? "…" : statsUnavailable ? "—" : (dashboard?.criticalAlerts ?? 0)}
					description={`${dashboard?.pendingAlerts ?? 0} open alerts needing review`}
					icon="⚠️"
					accent="red"
					to="/zone/alerts"
				/>
			</section>

			<div className="zone-dashboard__quick-links">
				<Link to="/zone/users" className="zone-dashboard__quick-link">Manage Customers →</Link>
				<Link to="/zone/meters" className="zone-dashboard__quick-link">Manage Meters →</Link>
				<Link to="/zone/alerts" className="zone-dashboard__quick-link">View Alerts →</Link>
				<Link to="/zone/support" className="zone-dashboard__quick-link">Support Tickets →</Link>
				<Link to="/zone/approvals" className="zone-dashboard__quick-link">Profile Approvals →</Link>
				<Link to="/zone/settings" className="zone-dashboard__quick-link">Zone Settings →</Link>
			</div>

			<div className="zone-dashboard__grid">
				<section className="zone-dashboard__panel">
					<div className="zone-dashboard__panel-header">
						<div>
							<h2>Consumption Trend</h2>
							<p>
								{dashboard?.zoneName ?? "Your assigned zone"}
								{dashboard?.lastSyncedAt ? ` · Last synced ${formatDateTime(dashboard.lastSyncedAt)}` : ""}
								{dashboard?.dataThrough
									? ` · Data through ${formatDate(dashboard.dataThrough)}`
									: ""}
							</p>
						</div>
						<label className="zone-dashboard__period-picker">
							<span className="zone-dashboard__sr-only">Consumption period</span>
							<select
								aria-label="Consumption period"
								value={range}
								onChange={(event) => setRange(event.target.value as ConsumptionRange)}
							>
								<option value="day">Day</option>
								<option value="week">Week</option>
								<option value="month">Month</option>
								<option value="year">Year</option>
							</select>
						</label>
					</div>

					{effectiveLoadingConsumption ? (
						<p className="zone-dashboard__status" role="status">Loading consumption…</p>
					) : consumptionError && consumption.length === 0 ? (
						<div className="zone-dashboard__error" role="alert">
							<span>{consumptionError}</span>
							<button type="button" onClick={() => setConsumptionAttempt((attempt) => attempt + 1)}>
								Try again
							</button>
						</div>
					) : consumption.length > 0 ? (
						<AnalyticsBarChart
							title={`${range[0].toUpperCase()}${range.slice(1)} consumption`}
							labels={consumption.map((point) => point.label)}
							datasets={[
								{
									label: "Consumption",
									values: consumption.map((point) => point.valueKwh),
								},
							]}
							unit="kWh"
						/>
					) : (
						<p className="zone-dashboard__status">No meter-reading history is available for this zone.</p>
					)}
				</section>

				<section className="zone-dashboard__panel">
					<div className="zone-dashboard__panel-header">
						<div>
							<h2>Meter Health Breakdown</h2>
							<p>{dashboard?.totalMeters ?? 0} total meters in zone</p>
						</div>
						<Link to="/zone/meters">Open meters →</Link>
					</div>
					{dashboard && (dashboard.totalMeters ?? 0) > 0 ? (
						<AnalyticsDoughnutChart
							title="Meters by status"
							labels={["Active", "Inactive", "Faulty / Retired"]}
							values={[
								dashboard.activeMeters,
								inactiveCount,
								faultyCount,
							]}
							colors={["#16a34a", "#64748b", "#dc2626"]}
						/>
					) : (
						<p className="zone-dashboard__status">No meters registered yet.</p>
					)}
				</section>
			</div>

			{dashboard && (
				<div className="zone-dashboard__grid">
					<section className="zone-dashboard__panel">
						<div className="zone-dashboard__panel-header">
							<div>
								<h2>Overdue Customers ({dashboard.overdueCustomerCount ?? 0})</h2>
								<p>Customers with overdue electricity bills in this zone</p>
							</div>
							<Link to="/zone/users">Customer directory →</Link>
						</div>
						{dashboard.overdueCustomers?.length ? (
							<ul className="zone-dashboard__list">
								{dashboard.overdueCustomers.map((cust) => (
									<li key={cust.customerId} className="zone-dashboard__list-item">
										<div>
											<Link to={`/zone/users/${cust.customerId}`}><strong>{cust.customerName}</strong></Link>
											<div>{cust.email} · {cust.overdueBillCount} overdue bill(s)</div>
										</div>
										<div style={{ textAlign: "right" }}>
											<strong>{formatMoney(cust.overdueAmount)}</strong>
											<div><small>Due {formatDate(cust.earliestDueDate)}</small></div>
										</div>
									</li>
								))}
							</ul>
						) : (
							<p className="zone-dashboard__status">No overdue customers in this zone.</p>
						)}
					</section>

					<section className="zone-dashboard__panel">
						<div className="zone-dashboard__panel-header">
							<div>
								<h2>Recent Zone Alerts & Activity</h2>
								<p>Latest unresolved alerts and administrative audit events</p>
							</div>
							<Link to="/zone/alerts">All alerts →</Link>
						</div>
						{dashboard.recentAlerts?.length || dashboard.recentActivity?.length ? (
							<ul className="zone-dashboard__list">
								{dashboard.recentAlerts?.slice(0, 3).map((alert) => (
									<li key={alert.id} className="zone-dashboard__list-item">
										<div>
											<strong>Meter {alert.meterNumber}</strong>
											<div>{formatDateTime(alert.createdAt)}</div>
										</div>
										<StatusBadge
											label={alert.severity === 2 ? "Critical" : alert.severity === 1 ? "Warning" : "Info"}
											tone={alert.severity === 2 ? "danger" : alert.severity === 1 ? "warning" : "neutral"}
										/>
									</li>
								))}
								{dashboard.recentActivity?.slice(0, 4).map((act) => (
									<li key={act.id} className="zone-dashboard__list-item">
										<div>
											<strong>{act.action}</strong> · {act.actorName}
											<div><small>{act.resource}</small></div>
										</div>
										<small>{formatDateTime(act.timestamp)}</small>
									</li>
								))}
							</ul>
						) : (
							<p className="zone-dashboard__status">No recent zone activity.</p>
						)}
					</section>
				</div>
			)}

			{isAddMeterOpen && zoneId && (
				<AddMeterDialog
					isOpen
					zoneId={zoneId}
					zoneName={dashboard?.zoneName}
					onClose={() => setIsAddMeterOpen(false)}
					onCreated={() => {
						setIsAddMeterOpen(false);
						setDashboardAttempt((a) => a + 1);
						setConsumptionAttempt((a) => a + 1);
					}}
				/>
			)}

			{isAddCustomerOpen && zoneId && (
				<AddCustomerDialog
					isOpen
					fixedZoneId={zoneId}
					fixedZoneName={dashboard?.zoneName}
					onClose={() => setIsAddCustomerOpen(false)}
					onCreated={() => {
						setIsAddCustomerOpen(false);
						setDashboardAttempt((a) => a + 1);
					}}
				/>
			)}
		</div>
	);
}
