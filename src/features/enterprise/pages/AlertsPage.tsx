import { useState } from "react";
import { useToast } from "../../../components/common/ToastContext";
import { getErrorMessage } from "../../../services/http";
import PageHeader from "../../../shared/components/PageHeader";
import StatCard from "../../../shared/components/StatCard";
import StatusBadge, {
  type StatusBadgeTone,
} from "../../../shared/components/StatusBadge";
import EnterpriseDataTable, {
  type EnterpriseDataTableColumn,
} from "../components/EnterpriseDataTable";
import { useApiRequest } from "../hooks/useApiRequest";
import { getAlerts, getAlertSummary } from "../services/alertsApi";
import { updateEnterpriseAlertStatus } from "../services/enterpriseApi";
import type {
  AlertDto,
  AlertSeverity,
  AlertSeverityFilter,
  AlertStatus,
  AlertStatusFilter,
} from "../types/Enterprise";
import "./AlertsPage.css";

const PAGE_SIZE = 10;

const severityLabel: Record<AlertSeverity, string> = {
  0: "Info",
  1: "Warning",
  2: "Critical",
};

const statusLabel: Record<AlertStatus, string> = {
  0: "Open",
  1: "Acknowledged",
  2: "Resolved",
};

const severityTone: Record<AlertSeverity, StatusBadgeTone> = {
  0: "neutral",
  1: "warning",
  2: "danger",
};

export default function AlertsPage() {
  const { error: toastError, success: toastSuccess } = useToast();
  const [severity, setSeverity] = useState<"" | AlertSeverityFilter>("");
  const [status, setStatus] = useState<"" | AlertStatusFilter>("");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [sortBy, setSortBy] = useState("createdAt");
  const [sortDir, setSortDir] = useState<"asc" | "desc">("desc");
  const [busyId, setBusyId] = useState<string | null>(null);

  const requestKey = JSON.stringify([
    severity,
    status,
    search,
    page,
    sortBy,
    sortDir,
  ]);
  const alertsRequest = useApiRequest(requestKey, (signal) =>
    getAlerts(
      {
        page,
        pageSize: PAGE_SIZE,
        severity: severity || undefined,
        status: status || undefined,
        search: search.trim() || undefined,
        sortBy,
        sortDir,
      },
      signal,
    ),
  );
  const summaryRequest = useApiRequest("alert-summary", (signal) =>
    getAlertSummary(undefined, signal),
  );

  async function handleStatusChange(
    alert: AlertDto,
    nextStatus: AlertStatusFilter,
  ) {
    setBusyId(alert.id);
    try {
      await updateEnterpriseAlertStatus(alert.id, nextStatus);
      toastSuccess(`Alert ${alert.meterNumber} marked as ${nextStatus}.`);
      alertsRequest.retry();
      summaryRequest.retry();
    } catch (err: unknown) {
      toastError(getErrorMessage(err));
    } finally {
      setBusyId(null);
    }
  }

  const columns: EnterpriseDataTableColumn<AlertDto>[] = [
    { key: "id", header: "Alert ID" },
    { key: "meterNumber", header: "Meter ID" },
    { key: "zoneName", header: "Zone", sortBy: "zoneName" },
    { key: "title", header: "Alert" },
    {
      key: "severity",
      header: "Severity",
      sortBy: "severity",
      render: (alert) => (
        <StatusBadge
          label={severityLabel[alert.severity]}
          tone={severityTone[alert.severity]}
        />
      ),
    },
    {
      key: "status",
      header: "Status",
      sortBy: "status",
      render: (alert) => (
        <StatusBadge
          label={statusLabel[alert.status]}
          tone={alert.status === 2 ? "success" : "warning"}
        />
      ),
    },
    {
      key: "createdAt",
      header: "Reported At",
      sortBy: "createdAt",
      render: (alert) => new Date(alert.createdAt).toLocaleString("en-IN"),
    },
    {
      key: "id",
      id: "actions",
      header: "Action",
      render: (alert) => {
        const disabled = busyId === alert.id;
        return (
          <div style={{ display: "flex", gap: "6px", flexWrap: "wrap" }}>
            {alert.status !== 1 && (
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
            {alert.status === 2 && (
              <button
                type="button"
                disabled={disabled}
                onClick={() => void handleStatusChange(alert, "Open")}
              >
                Reopen
              </button>
            )}
          </div>
        );
      },
    },
  ];

  return (
    <div className="alerts-page">
      <PageHeader
        title="Enterprise Alerts"
        subtitle="Monitor and update alerts reported across enterprise zones."
      />

      <section className="alerts-stats-grid">
        <StatCard
          label="Alerts matching filters"
          value={alertsRequest.data?.totalCount.toLocaleString("en-IN") ?? "…"}
          description="Server-filtered alert records"
          icon="🔔"
          accent="blue"
        />
        <StatCard
          label="Critical Alerts"
          value={summaryRequest.data?.criticalCount.toLocaleString("en-IN") ?? "…"}
          description="Unresolved critical alerts"
          icon="🚨"
          accent="red"
        />
        <StatCard
          label="Pending Alerts"
          value={summaryRequest.data?.pendingCount.toLocaleString("en-IN") ?? "…"}
          description="Open alerts"
          icon="⚠️"
          accent="orange"
        />
      </section>

      {summaryRequest.error && (
        <p role="alert">Alert summary could not be loaded: {summaryRequest.error}</p>
      )}

      <section className="alerts-content-card">
        <div className="alerts-content-header">
          <div>
            <h2>Alert Records</h2>
            <p>Filter severity and status; sorting and paging are server-side.</p>
          </div>
          {alertsRequest.data && (
            <span className="alerts-record-count">
              {alertsRequest.data.totalCount.toLocaleString("en-IN")} alerts
            </span>
          )}
        </div>

        <div className="alerts-filters">
          <div className="alerts-filter-field">
            <label htmlFor="alert-severity">Severity</label>
            <select
              id="alert-severity"
              value={severity}
              onChange={(event) => {
                setSeverity(event.target.value as "" | AlertSeverityFilter);
                setPage(1);
              }}
            >
              <option value="">All severities</option>
              <option value="Info">Info</option>
              <option value="Warning">Warning</option>
              <option value="Critical">Critical</option>
            </select>
          </div>
          <div className="alerts-filter-field">
            <label htmlFor="alert-status">Status</label>
            <select
              id="alert-status"
              value={status}
              onChange={(event) => {
                setStatus(event.target.value as "" | AlertStatusFilter);
                setPage(1);
              }}
            >
              <option value="">All statuses</option>
              <option value="Open">Open</option>
              <option value="Acknowledged">Acknowledged</option>
              <option value="Resolved">Resolved</option>
            </select>
          </div>
          <div className="alerts-filter-field">
            <label htmlFor="alert-search">Search</label>
            <input
              id="alert-search"
              type="search"
              value={search}
              onChange={(event) => {
                setSearch(event.target.value);
                setPage(1);
              }}
            />
          </div>
          <button
            type="button"
            className="alerts-reset-button"
            onClick={() => {
              setSeverity("");
              setStatus("");
              setSearch("");
              setPage(1);
            }}
          >
            Reset Filters
          </button>
        </div>

        {alertsRequest.isLoading ? (
          <p role="status">Loading alerts…</p>
        ) : alertsRequest.error ? (
          <div role="alert">
            <p>{alertsRequest.error}</p>
            <button type="button" onClick={alertsRequest.retry}>Try again</button>
          </div>
        ) : alertsRequest.data ? (
          <EnterpriseDataTable
            data={alertsRequest.data.items}
            columns={columns}
            getRowKey={(alert) => alert.id}
            page={page}
            pageSize={PAGE_SIZE}
            totalCount={alertsRequest.data.totalCount}
            sortBy={sortBy}
            sortDir={sortDir}
            isLoading={alertsRequest.isLoading}
            onPageChange={setPage}
            onSortChange={(nextSortBy, nextSortDir) => {
              setSortBy(nextSortBy);
              setSortDir(nextSortDir);
              setPage(1);
            }}
          />
        ) : (
          <p role="status">No alert data is available.</p>
        )}
      </section>
    </div>
  );
}
