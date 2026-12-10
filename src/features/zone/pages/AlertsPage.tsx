import { useCallback, useEffect, useMemo, useState } from "react";
import { useToast } from "../../../components/common/ToastContext";
import { getErrorMessage } from "../../../services/http";
import DataTable, { type DataTableColumn } from "../../../shared/components/DataTable";
import PageHeader from "../../../shared/components/PageHeader";
import StatusBadge from "../../../shared/components/StatusBadge";
import Tabs, { type TabItem } from "../../../shared/components/Tabs";
import { useActiveZoneId } from "../hooks/useActiveZoneId";
import { getZoneAlerts, updateZoneAlertStatus, type ZoneAlertSeverity } from "../services/zoneApi";
import type {
	AlertDto,
	AlertSeverity,
	AlertStatus,
	AlertStatusFilter,
} from "../types/Zone";
import "./AlertsPage.css";

type AlertFilter = "all" | AlertStatusFilter;
type SeverityFilter = "all" | ZoneAlertSeverity;

const alertTabs: TabItem<AlertFilter>[] = [
	{ value: "all", label: "All alerts" },
	{ value: "Open", label: "Open" },
	{ value: "Acknowledged", label: "Acknowledged" },
	{ value: "Resolved", label: "Resolved" },
];

const severityLabels: Record<AlertSeverity, string> = {
	0: "Info",
	1: "Warning",
	2: "Critical",
};

const statusLabels: Record<AlertStatus, string> = {
	0: "Open",
	1: "Acknowledged",
	2: "Resolved",
};

export default function AlertsPage() {
	const { error: toastError, success: toastSuccess } = useToast();
	const zoneId = useActiveZoneId();
	const [filter, setFilter] = useState<AlertFilter>("all");
	const [severityFilter, setSeverityFilter] = useState<SeverityFilter>("all");
	const [busyId, setBusyId] = useState<string | null>(null);
	const [notes, setNotes] = useState<Record<string, string>>({});
	const [refreshKey, setRefreshKey] = useState(0);
	const [alertsResult, setAlertsResult] = useState<{
		key: string;
		data?: AlertDto[];
		error?: string;
	}>({ key: "" });

	const requestKey = `${zoneId ?? ""}:${filter}:${severityFilter}:${refreshKey}`;
	const isCurrentRequest = alertsResult.key === requestKey;
	const alerts = isCurrentRequest ? (alertsResult.data ?? []) : [];
	const isLoading = Boolean(zoneId) && !isCurrentRequest;
	const error = zoneId
		? isCurrentRequest
			? (alertsResult.error ?? "")
			: ""
		: "A signed-in zone-admin account is required to load alerts.";

	useEffect(() => {
		if (!zoneId) return;
		const controller = new AbortController();
		getZoneAlerts(
			zoneId,
			filter === "all" ? undefined : filter,
			severityFilter === "all" ? undefined : severityFilter,
			controller.signal,
		)
			.then((result) => {
				if (!controller.signal.aborted) {
					setAlertsResult({ key: requestKey, data: result.items });
				}
			})
			.catch((requestError: unknown) => {
				if (!controller.signal.aborted) {
					setAlertsResult({
						key: requestKey,
						error: getErrorMessage(requestError),
					});
				}
			});
		return () => controller.abort();
	}, [filter, requestKey, severityFilter, zoneId]);

	const handleStatusChange = useCallback(
		async (alert: AlertDto, nextStatus: AlertStatusFilter) => {
			const note = notes[alert.id]?.trim() ?? "";
			if (!note) {
				toastError("Add a note before changing this alert status.");
				return;
			}
			setBusyId(alert.id);
			try {
				await updateZoneAlertStatus(alert.id, nextStatus, note);
				toastSuccess(`Alert for ${alert.meterNumber} marked as ${nextStatus}.`);
				setRefreshKey((k) => k + 1);
			} catch (err: unknown) {
				toastError(getErrorMessage(err));
			} finally {
				setBusyId(null);
			}
		},
		[notes, toastError, toastSuccess],
	);

	const columns = useMemo<DataTableColumn<AlertDto>[]>(
		() => [
			{ key: "title", header: "Alert" },
			{ key: "details", header: "Details", render: (alert) => alert.details || "—" },
			{ key: "meterNumber", header: "Meter" },
			{
				key: "severity",
				header: "Severity",
				render: (alert) => (
					<StatusBadge
						label={severityLabels[alert.severity]}
						tone={
							alert.severity === 2
								? "danger"
								: alert.severity === 1
									? "warning"
									: "neutral"
						}
					/>
				),
			},
			{
				key: "status",
				header: "Status",
				render: (alert) => (
					<StatusBadge
						label={statusLabels[alert.status]}
						tone={alert.status === 2 ? "success" : "warning"}
					/>
				),
			},
			{
				key: "createdAt",
				header: "Date",
				render: (alert) => new Date(alert.createdAt).toLocaleString("en-IN"),
			},
			{
				key: "id",
				header: "Action",
				sortable: false,
				render: (alert) => {
					const disabled = busyId === alert.id;
					return (
						<div style={{ display: "flex", gap: "6px", flexWrap: "wrap" }}>
							<div style={{ flexBasis: "100%" }}>
								<label htmlFor={`alert-note-${alert.id}`}>Action note</label>
								<textarea id={`alert-note-${alert.id}`} required maxLength={2000} value={notes[alert.id] ?? ""} onChange={(event) => setNotes((current) => ({ ...current, [alert.id]: event.target.value }))} />
							</div>
							{alert.status === 0 && (
								<button
									type="button"
									disabled={disabled}
									onClick={() => void handleStatusChange(alert, "Acknowledged")}
								>
									Acknowledge
								</button>
							)}
							{alert.status !== 2 && (
								<button
									type="button"
									disabled={disabled}
									onClick={() => void handleStatusChange(alert, "Resolved")}
								>
									Resolve
								</button>
							)}
						</div>
					);
				},
			},
		],
		[busyId, handleStatusChange, notes],
	);

	return (
		<section className="zone-alerts">
			<PageHeader
				title="Zone Alerts"
				subtitle="Review and manage alerts raised by meters in your assigned zone."
				actions={
					<label className="zone-alerts__zone-picker">
						<span>Severity</span>
						<select
							aria-label="Filter by severity"
							value={severityFilter}
							onChange={(event) =>
								setSeverityFilter(event.target.value as SeverityFilter)
							}
						>
							<option value="all">All Severities</option>
							<option value="Critical">Critical</option>
							<option value="Warning">Warning</option>
							<option value="Info">Info</option>
						</select>
					</label>
				}
			/>

			<Tabs
				items={alertTabs}
				value={filter}
				onChange={setFilter}
				ariaLabel="Filter alerts by status"
			/>

			{isLoading ? (
				<p role="status">Loading alerts…</p>
			) : error ? (
				<div role="alert">
					<span>{error}</span>{" "}
					{zoneId && (
						<button type="button" onClick={() => setRefreshKey((k) => k + 1)}>
							Try again
						</button>
					)}
				</div>
			) : (
				<DataTable
					data={alerts}
					columns={columns}
					getRowKey={(alert) => alert.id}
					pageSize={10}
				/>
			)}
		</section>
	);
}
