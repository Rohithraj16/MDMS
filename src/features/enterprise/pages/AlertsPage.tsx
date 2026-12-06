import { useCallback, useEffect, useMemo, useState } from "react";
import { useToast } from "../../../components/common/ToastContext";
import { getErrorMessage } from "../../../services/http";
import DataTable, { type DataTableColumn } from "../../../shared/components/DataTable";
import PageHeader from "../../../shared/components/PageHeader";
import StatCard from "../../../shared/components/StatCard";
import StatusBadge from "../../../shared/components/StatusBadge";
import {
	getEnterpriseAlerts,
	getEnterpriseAlertSummary,
	getEnterpriseZones,
	updateEnterpriseAlertStatus,
	type AlertSummaryDto,
	type EnterpriseAlertItem,
} from "../services/enterpriseApi";
import "./AlertsPage.css";

const severityTone = {
	Critical: "danger",
	Warning: "warning",
	Info: "neutral",
} as const;

const statusTone = {
	Open: "warning",
	Acknowledged: "neutral",
	Resolved: "success",
} as const;

export default function AlertsPage() {
	const { error: toastError, success: toastSuccess } = useToast();
	const [severityFilter, setSeverityFilter] = useState("All");
	const [statusFilter, setStatusFilter] = useState("All");
	const [zoneFilter, setZoneFilter] = useState("All");
	const [zones, setZones] = useState<{ id: string; name: string }[]>([]);
	const [alerts, setAlerts] = useState<EnterpriseAlertItem[]>([]);
	const [totalCount, setTotalCount] = useState(0);
	const [summary, setSummary] = useState<AlertSummaryDto>({ pendingCount: 0, criticalCount: 0 });
	const [loading, setLoading] = useState(true);
	const [error, setError] = useState("");
	const [busyId, setBusyId] = useState<string | null>(null);
	const [refreshKey, setRefreshKey] = useState(0);

	useEffect(() => {
		const controller = new AbortController();
		getEnterpriseZones(controller.signal)
			.then((items) => {
				if (!controller.signal.aborted) setZones(items);
			})
			.catch(() => {
				// handled by main load error if needed
			});
		return () => controller.abort();
	}, []);

	useEffect(() => {
		const controller = new AbortController();
		setLoading(true);
		setError("");
		const zoneId = zoneFilter === "All" ? undefined : zoneFilter;
		Promise.all([
			getEnterpriseAlerts(
				{
					zoneId,
					severity: severityFilter === "All" ? undefined : severityFilter,
					status: statusFilter === "All" ? undefined : statusFilter,
					page: 1,
					pageSize: 100,
				},
				controller.signal,
			),
			getEnterpriseAlertSummary(zoneId, controller.signal),
		])
			.then(([alertsPage, summaryData]) => {
				if (!controller.signal.aborted) {
					setAlerts(alertsPage.items);
					setTotalCount(alertsPage.totalCount);
					setSummary(summaryData);
				}
			})
			.catch((err: unknown) => {
				if (!controller.signal.aborted) setError(getErrorMessage(err));
			})
			.finally(() => {
				if (!controller.signal.aborted) setLoading(false);
			});

		return () => controller.abort();
	}, [severityFilter, statusFilter, zoneFilter, refreshKey]);

	const handleStatusChange = useCallback(
		async (
			alert: EnterpriseAlertItem,
			nextStatus: "Open" | "Acknowledged" | "Resolved",
		) => {
			setBusyId(alert.id);
			try {
				await updateEnterpriseAlertStatus(alert.id, nextStatus);
				setRefreshKey((k) => k + 1);
				toastSuccess(`Alert marked as ${nextStatus}.`);
			} catch (err: unknown) {
				toastError(getErrorMessage(err));
			} finally {
				setBusyId(null);
			}
		},
		[toastError, toastSuccess],
	);

	const columns = useMemo<DataTableColumn<EnterpriseAlertItem>[]>(
		() => [
			{ key: "title", header: "Alert Type", sortable: true },
			{ key: "meterNumber", header: "Meter", sortable: true },
			{ key: "zoneName", header: "Zone", sortable: true },
			{
				key: "severity",
				header: "Severity",
				render: (row) => (
					<StatusBadge label={row.severity} tone={severityTone[row.severity]} />
				),
			},
			{
				key: "status",
				header: "Status",
				render: (row) => (
					<StatusBadge label={row.status} tone={statusTone[row.status]} />
				),
			},
			{
				key: "createdAt",
				header: "Reported At",
				sortable: true,
				render: (row) =>
					new Date(row.createdAt).toLocaleString("en-IN", {
						day: "numeric",
						month: "short",
						year: "numeric",
						hour: "2-digit",
						minute: "2-digit",
					}),
			},
			{
				key: "id",
				header: "Action",
				sortable: false,
				render: (row) => (
					<button
						type="button"
						className="alerts-reset-button"
						disabled={busyId === row.id}
						onClick={() =>
							void handleStatusChange(
								row,
								row.status === "Resolved" ? "Open" : "Resolved",
							)
						}
					>
						{busyId === row.id
							? "Saving…"
							: row.status === "Resolved"
								? "Reopen"
								: "Resolve"}
					</button>
				),
			},
		],
		[busyId, handleStatusChange],
	);

	return (
		<div className="alerts-page">
			<PageHeader
				title="Enterprise Alerts"
				subtitle="Monitor and review alerts reported across all enterprise zones."
			/>

			<section className="alerts-stats-grid">
				<StatCard
					label="Matching Alerts"
					value={totalCount}
					description="Filtered records"
					icon="🔔"
					accent="blue"
				/>
				<StatCard
					label="Critical Alerts"
					value={summary.criticalCount}
					description="Unresolved critical alerts"
					icon="🚨"
					accent="red"
				/>
				<StatCard
					label="Open Alerts"
					value={summary.pendingCount}
					description="Awaiting resolution"
					icon="⚠️"
					accent="orange"
				/>
			</section>

			<section className="alerts-content-card">
				<div className="alerts-content-header">
					<div>
						<h2>Alert Records</h2>
						<p>Review alerts, their severity and current resolution status.</p>
					</div>
					<span className="alerts-record-count">
						{alerts.length} of {totalCount} alerts
					</span>
				</div>

				<div className="alerts-filters">
					<div className="alerts-filter-field">
						<label htmlFor="alert-severity">Severity</label>
						<select
							id="alert-severity"
							value={severityFilter}
							onChange={(event) => setSeverityFilter(event.target.value)}
						>
							<option value="All">All Severities</option>
							<option value="Critical">Critical</option>
							<option value="Warning">Warning</option>
							<option value="Info">Info</option>
						</select>
					</div>

					<div className="alerts-filter-field">
						<label htmlFor="alert-status">Status</label>
						<select
							id="alert-status"
							value={statusFilter}
							onChange={(event) => setStatusFilter(event.target.value)}
						>
							<option value="All">All Statuses</option>
							<option value="Open">Open</option>
							<option value="Acknowledged">Acknowledged</option>
							<option value="Resolved">Resolved</option>
						</select>
					</div>

					<div className="alerts-filter-field">
						<label htmlFor="alert-zone">Zone</label>
						<select
							id="alert-zone"
							value={zoneFilter}
							onChange={(event) => setZoneFilter(event.target.value)}
						>
							<option value="All">All Zones</option>
							{zones.map((zone) => (
								<option key={zone.id} value={zone.id}>
									{zone.name}
								</option>
							))}
						</select>
					</div>

					<button
						type="button"
						className="alerts-reset-button"
						onClick={() => {
							setSeverityFilter("All");
							setStatusFilter("All");
							setZoneFilter("All");
						}}
					>
						Reset Filters
					</button>
				</div>

				{error && (
					<p role="alert" style={{ color: "var(--danger-text, #b91c1c)" }}>
						{error}
					</p>
				)}

				{loading ? (
					<p role="status">Loading alerts…</p>
				) : (
					<DataTable
						data={alerts}
						columns={columns}
						getRowKey={(row) => row.id}
						pageSize={10}
					/>
				)}
			</section>
		</div>
	);
}
