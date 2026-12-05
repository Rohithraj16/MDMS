import { useEffect, useState } from "react";
import { getErrorMessage } from "../../../services/http";
import DataTable, { type DataTableColumn } from "../../../shared/components/DataTable";
import PageHeader from "../../../shared/components/PageHeader";
import StatusBadge from "../../../shared/components/StatusBadge";
import Tabs, { type TabItem } from "../../../shared/components/Tabs";
import { useActiveZoneId } from "../hooks/useActiveZoneId";
import { getZoneAlerts } from "../services/zoneApi";
import type {
	AlertDto,
	AlertSeverity,
	AlertStatus,
	AlertStatusFilter,
} from "../types/Zone";
import "./AlertsPage.css";

type AlertFilter = "all" | AlertStatusFilter;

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

const columns: DataTableColumn<AlertDto>[] = [
	{ key: "id", header: "Alert ID" },
	{ key: "title", header: "Alert" },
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
];

export default function AlertsPage() {
	const zoneId = useActiveZoneId();
	const [filter, setFilter] = useState<AlertFilter>("all");
	const [alertsResult, setAlertsResult] = useState<{
		key: string;
		data?: AlertDto[];
		error?: string;
	}>({ key: "" });
	const requestKey = `${zoneId ?? ""}:${filter}`;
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
	}, [filter, requestKey, zoneId]);

	return (
		<section className="zone-alerts">
			<PageHeader
				title="Zone Alerts"
				subtitle="Review alerts raised by meters in your assigned zone."
			/>
			<Tabs
				items={alertTabs}
				value={filter}
				onChange={setFilter}
				ariaLabel="Filter alerts by status"
			/>
			{isLoading ? (
				<p className="zone-alerts__state" role="status">Loading alerts…</p>
			) : error ? (
				<p className="zone-alerts__error" role="alert">{error}</p>
			) : alerts.length === 0 ? (
				<p className="zone-alerts__state">No alerts found for this status.</p>
			) : (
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
