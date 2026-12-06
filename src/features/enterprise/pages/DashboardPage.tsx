import { useEffect, useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { mapAlertSeverity } from "../../../services/enumMappers";
import { getErrorMessage } from "../../../services/http";
import PageHeader from "../../../shared/components/PageHeader";
import StatCard from "../../../shared/components/StatCard";
import EnterpriseZoneMap from "../components/EnterpriseZoneMap";
import {
	getEnterpriseDashboard,
	getEnterpriseMap,
	type EnterpriseDashboardDto,
	type EnterpriseMapZoneDto,
} from "../services/enterpriseApi";
import "./DashboardPage.css";

type DashboardRange = "day" | "week" | "month" | "year";
const BAR_COLORS = ["blue", "green", "purple", "orange"] as const;

export default function DashboardPage() {
	const navigate = useNavigate();
	const [range, setRange] = useState<DashboardRange>("month");
	const [dashboard, setDashboard] = useState<EnterpriseDashboardDto | null>(null);
	const [mapZones, setMapZones] = useState<EnterpriseMapZoneDto[]>([]);
	const [loading, setLoading] = useState(true);
	const [error, setError] = useState("");
	const [attempt, setAttempt] = useState(0);

	useEffect(() => {
		const controller = new AbortController();
		setLoading(true);
		setError("");
		Promise.all([
			getEnterpriseDashboard(range, controller.signal),
			getEnterpriseMap(controller.signal),
		])
			.then(([dashData, mapData]) => {
				if (!controller.signal.aborted) {
					setDashboard(dashData);
					setMapZones(mapData);
				}
			})
			.catch((err: unknown) => {
				if (!controller.signal.aborted) {
					setError(getErrorMessage(err));
				}
			})
			.finally(() => {
				if (!controller.signal.aborted) {
					setLoading(false);
				}
			});
		return () => controller.abort();
	}, [range, attempt]);

	const zoneConsumption = dashboard?.consumptionPerZone ?? [];
	const maxConsumption = Math.max(1, ...zoneConsumption.map((z) => z.totalConsumptionKwh));

	return (
		<div className="enterprise-dashboard">
			<PageHeader
				title="Enterprise Dashboard"
				subtitle="Monitor your organization's overall meter performance and activity."
				actions={
					<span className="dashboard-updated">
						<span className="dashboard-live-dot" />
						Live Overview
					</span>
				}
			/>

			{error && (
				<div className="zone-dashboard__error" role="alert">
					<span>{error}</span>{" "}
					<button type="button" onClick={() => setAttempt((v) => v + 1)}>
						Try again
					</button>
				</div>
			)}

			<section className="dashboard-stats" aria-busy={loading}>
				<StatCard
					label="Total Zones"
					value={loading ? "…" : (dashboard?.totalZones ?? 0)}
					description="Registered operational zones"
					icon="🌐"
					accent="blue"
					to="/enterprise/zones"
				/>

				<StatCard
					label="Total Meters"
					value={loading ? "…" : (dashboard?.totalMeters.toLocaleString("en-IN") ?? 0)}
					description="Meters across all zones"
					icon="⚡"
					accent="green"
					to="/enterprise/meters"
				/>

				<StatCard
					label="Critical Alerts"
					value={loading ? "…" : (dashboard?.criticalAlertCount ?? 0)}
					description="Require immediate attention"
					icon="⚠️"
					accent="red"
					to="/enterprise/alerts"
				/>
			</section>

			<section className="dashboard-panel consumption-panel">
				<div className="dashboard-panel__header">
					<div>
						<h2>Consumption by Zone</h2>
						<p>Compare energy consumption across operational zones</p>
					</div>

					<select
						className="dashboard-period-select"
						value={range}
						onChange={(event) => setRange(event.target.value as DashboardRange)}
						aria-label="Select consumption period"
					>
						<option value="day">Day</option>
						<option value="week">Week</option>
						<option value="month">Month</option>
						<option value="year">Year</option>
					</select>
				</div>

				{loading ? (
					<p role="status">Loading zone consumption…</p>
				) : zoneConsumption.length === 0 ? (
					<p>No zones found.</p>
				) : (
					<div className="consumption-chart">
						{zoneConsumption.map((zone, index) => (
							<div className="consumption-row" key={zone.zoneId}>
								<span className="consumption-zone">{zone.zoneName}</span>

								<div className="consumption-track">
									<div
										className={`consumption-bar consumption-bar--${BAR_COLORS[index % BAR_COLORS.length]}`}
										style={{
											width: `${(zone.totalConsumptionKwh / maxConsumption) * 100}%`,
										}}
									/>
								</div>

								<span className="consumption-value">
									{zone.totalConsumptionKwh.toLocaleString("en-IN", { maximumFractionDigits: 2 })} kWh
								</span>
							</div>
						))}
					</div>
				)}

				<div className="chart-footnote">
					Measured consumption · {range} view · PostgreSQL data
				</div>
			</section>

			<section className="dashboard-panel">
				<div className="dashboard-panel__header">
					<div>
						<h2>Zone Map Telemetry</h2>
						<p>
							Interactive OpenStreetMap view with API-persisted zone coordinates, customer counts, monthly consumption and critical alerts.
						</p>
					</div>
				</div>
				{loading ? (
					<p role="status">Loading zone coordinates…</p>
				) : mapZones.length === 0 ? (
					<p>No zones available.</p>
				) : (
					<>
						<EnterpriseZoneMap
							zones={mapZones}
							onSelectZone={(zoneId) => navigate(`/enterprise/zones/${encodeURIComponent(zoneId)}`)}
						/>
						<div style={{ overflowX: "auto", marginTop: "14px" }}>
						<table style={{ width: "100%", borderCollapse: "collapse", fontSize: "0.9rem" }}>
							<thead>
								<tr>
									<th style={{ textAlign: "left", padding: "8px" }}>Zone</th>
									<th style={{ textAlign: "left", padding: "8px" }}>Coordinates</th>
									<th style={{ textAlign: "right", padding: "8px" }}>Customers</th>
									<th style={{ textAlign: "right", padding: "8px" }}>Month Usage (kWh)</th>
									<th style={{ textAlign: "right", padding: "8px" }}>Critical Alerts</th>
								</tr>
							</thead>
							<tbody>
								{mapZones.map((mz) => (
									<tr key={mz.zoneId} style={{ borderTop: "1px solid var(--border-color, #e5e7eb)" }}>
										<td style={{ padding: "8px" }}>{mz.zoneName}</td>
										<td style={{ padding: "8px" }}>
											{mz.latitude !== null && mz.longitude !== null
												? `${mz.latitude.toFixed(4)}, ${mz.longitude.toFixed(4)}`
												: "No coordinates"}
										</td>
										<td style={{ textAlign: "right", padding: "8px" }}>{mz.customerCount}</td>
										<td style={{ textAlign: "right", padding: "8px" }}>
											{mz.currentMonthConsumptionKwh.toLocaleString("en-IN", { maximumFractionDigits: 2 })}
										</td>
										<td style={{ textAlign: "right", padding: "8px" }}>{mz.criticalAlertCount}</td>
									</tr>
								))}
							</tbody>
						</table>
					</div>
					</>
				)}
			</section>

			<section className="dashboard-panel alerts-panel">
				<div className="dashboard-panel__header">
					<div>
						<h2>Recent Critical Alerts</h2>
						<p>Important events that need your attention</p>
					</div>

					<Link to="/enterprise/alerts" className="dashboard-view-all">
						View all alerts →
					</Link>
				</div>

				{loading ? (
					<p role="status">Loading alerts…</p>
				) : !dashboard || dashboard.recentCriticalAlerts.length === 0 ? (
					<p>No active critical alerts.</p>
				) : (
					<div className="dashboard-alert-list">
						{dashboard.recentCriticalAlerts.map((alert) => {
							const severity = mapAlertSeverity(alert.severity);
							return (
								<div className="dashboard-alert" key={alert.id}>
									<div className="dashboard-alert__icon">!</div>

									<div className="dashboard-alert__content">
										<h3>Meter {alert.meterNumber}</h3>
										<p>
											{alert.zoneName} Zone
										</p>
									</div>

									<div className="dashboard-alert__meta">
										<span className={`alert-severity alert-severity--${severity.toLowerCase()}`}>
											{severity}
										</span>
										<span className="alert-time">
											{new Date(alert.createdAt).toLocaleString("en-IN", {
												day: "numeric",
												month: "short",
												hour: "2-digit",
												minute: "2-digit",
											})}
										</span>
									</div>
								</div>
							);
						})}
					</div>
				)}
			</section>
		</div>
	);
}
