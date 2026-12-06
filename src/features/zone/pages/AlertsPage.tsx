import { useEffect, useState } from "react";
import { useToast } from "../../../components/common/ToastContext";
import { getErrorMessage } from "../../../services/http";
import DataTable, { type DataTableColumn } from "../../../shared/components/DataTable";
import PageHeader from "../../../shared/components/PageHeader";
import StatusBadge from "../../../shared/components/StatusBadge";
import Tabs, { type TabItem } from "../../../shared/components/Tabs";
import {
	getZoneAlerts,
	getZones,
	updateZoneAlertStatus,
	type ZoneAlert,
	type ZoneAlertSeverity,
	type ZoneAlertStatus,
	type ZoneOption,
} from "../services/zoneApi";
import "./AlertsPage.css";

type AlertStatusFilter = "all" | ZoneAlertStatus;
type AlertSeverityFilter = "all" | ZoneAlertSeverity;

const alertTabs: TabItem<AlertStatusFilter>[] = [
	{ value: "all", label: "All alerts" },
	{ value: "Open", label: "Open" },
	{ value: "Acknowledged", label: "Acknowledged" },
	{ value: "Resolved", label: "Resolved" },
];

function formatAlertDate(value: string): string {
	return new Date(value).toLocaleString("en-IN", {
		day: "numeric",
		month: "short",
		year: "numeric",
	});
}

export default function AlertsPage() {
	const { error: toastError, success: toastSuccess } = useToast();
	const [zones, setZones] = useState<ZoneOption[]>([]);
	const [zonesError, setZonesError] = useState("");
	const [isLoadingZones, setIsLoadingZones] = useState(true);
	const [selectedZoneId, setSelectedZoneId] = useState<string | null>(null);
	const [statusFilter, setStatusFilter] = useState<AlertStatusFilter>("all");
	const [severityFilter, setSeverityFilter] = useState<AlertSeverityFilter>("all");
	const [refreshKey, setRefreshKey] = useState(0);
	const [alertsResult, setAlertsResult] = useState<{
		key: string;
		data?: ZoneAlert[];
		error?: string;
	}>({ key: "" });
	const [actionError, setActionError] = useState("");
	const [busyAlert, setBusyAlert] = useState("");

	useEffect(() => {
		const controller = new AbortController();
		getZones(controller.signal)
			.then((items) => setZones(items))
			.catch((error: unknown) => {
				if (!controller.signal.aborted) {
					setZonesError(getErrorMessage(error));
				}
			})
			.finally(() => {
				if (!controller.signal.aborted) {
					setIsLoadingZones(false);
				}
			});
		return () => controller.abort();
	}, []);

	const zoneId = selectedZoneId ?? zones[0]?.id ?? null;
	const requestKey = zoneId === null
		? ""
		: `${zoneId}-${statusFilter}-${severityFilter}-${refreshKey}`;
	const alerts =
		alertsResult.key === requestKey ? (alertsResult.data ?? []) : [];
	const alertsError =
		alertsResult.key === requestKey ? (alertsResult.error ?? "") : "";
	const isLoadingAlerts = Boolean(requestKey) && alertsResult.key !== requestKey;

	useEffect(() => {
		if (!requestKey || zoneId === null) return;
		const controller = new AbortController();
		getZoneAlerts(
			zoneId,
			statusFilter === "all" ? undefined : statusFilter,
			severityFilter === "all" ? undefined : severityFilter,
			controller.signal,
		)
			.then((data) => {
				if (!controller.signal.aborted) {
					setAlertsResult({ key: requestKey, data });
				}
			})
			.catch((error: unknown) => {
				if (!controller.signal.aborted) {
					setAlertsResult({ key: requestKey, error: getErrorMessage(error) });
				}
			});
		return () => controller.abort();
	}, [requestKey, severityFilter, statusFilter, zoneId]);

	async function changeAlertStatus(
		alert: ZoneAlert,
		status: ZoneAlertStatus,
	): Promise<void> {
		setBusyAlert(alert.id);
		setActionError("");
		try {
			await updateZoneAlertStatus(alert.id, status);
			setRefreshKey((current) => current + 1);
			toastSuccess(`Alert updated to ${status}.`);
		} catch (error) {
			const msg = getErrorMessage(error);
			setActionError(msg);
			toastError(msg);
		} finally {
			setBusyAlert("");
		}
	}

	const columns: DataTableColumn<ZoneAlert>[] = [
		{ key: "title", header: "Alert" },
		{ key: "meterNumber", header: "Meter" },
		{ key: "zoneName", header: "Zone" },
		{
			key: "severity",
			header: "Severity",
			render: (alert) => (
				<StatusBadge
					label={alert.severity}
					tone={
						alert.severity === "Critical"
							? "danger"
							: alert.severity === "Warning"
								? "warning"
								: "neutral"
					}
				/>
			),
		},
		{
			key: "createdAt",
			header: "Date",
			render: (alert) => formatAlertDate(alert.createdAt),
		},
		{
			key: "status",
			header: "Status",
			render: (alert) => (
				<div className="zone-alerts__summary">
					<StatusBadge
						label={alert.status}
						tone={alert.status === "Resolved" ? "success" : "warning"}
					/>
					<button
						type="button"
						className="zone-alerts__action"
						onClick={() =>
							void changeAlertStatus(
								alert,
								alert.status === "Resolved" ? "Open" : "Resolved",
							)
						}
						disabled={busyAlert === alert.id}
					>
						{busyAlert === alert.id
							? "Saving…"
							: alert.status === "Resolved"
								? "Reopen"
								: "Resolve"}
					</button>
				</div>
			),
		},
	];

	return (
		<section className="zone-alerts">
			<PageHeader
				title="Zone Alerts"
				subtitle="Review and manage alerts raised by meters in your zone."
				actions={
					<div style={{ display: "flex", gap: "10px", flexWrap: "wrap", alignItems: "center" }}>
						<label className="zone-alerts__zone-picker">
							<span>Severity</span>
							<select
								aria-label="Filter by severity"
								value={severityFilter}
								onChange={(event) => setSeverityFilter(event.target.value as AlertSeverityFilter)}
							>
								<option value="all">All Severities</option>
								<option value="Critical">Critical</option>
								<option value="Warning">Warning</option>
								<option value="Info">Info</option>
							</select>
						</label>
						<label className="zone-alerts__zone-picker">
							<span>Zone</span>
							<select
								aria-label="Select alert zone"
								value={zoneId ?? ""}
								onChange={(event) => setSelectedZoneId(event.target.value || null)}
								disabled={isLoadingZones || zones.length === 0}
							>
								{zones.map((zone) => (
									<option key={zone.id} value={zone.id}>{zone.name}</option>
								))}
							</select>
						</label>
					</div>
				}
			/>

			{zonesError && <p className="zone-alerts__error" role="alert">{zonesError}</p>}
			<Tabs
				items={alertTabs}
				value={statusFilter}
				onChange={setStatusFilter}
				ariaLabel="Filter alerts by status"
			/>
			{actionError && <p className="zone-alerts__error" role="alert">{actionError}</p>}
			{alertsError && <p className="zone-alerts__error" role="alert">{alertsError}</p>}
			{isLoadingZones || isLoadingAlerts ? (
				<p className="zone-alerts__state" role="status">Loading alerts…</p>
			) : alertsError || zonesError ? null : (
				<div className="zone-alerts__table">
					<DataTable
						data={alerts}
						columns={columns}
						getRowKey={(alert) => alert.id}
						pageSize={10}
					/>
				</div>
			)}
		</section>
	);
}
