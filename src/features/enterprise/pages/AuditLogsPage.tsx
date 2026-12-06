import { useState } from "react";
import { useToast } from "../../../components/common/ToastContext";
import { getErrorMessage } from "../../../services/http";
import PageHeader from "../../../shared/components/PageHeader";
import StatCard from "../../../shared/components/StatCard";
import StatusBadge from "../../../shared/components/StatusBadge";
import EnterpriseDataTable, {
  type EnterpriseDataTableColumn,
} from "../components/EnterpriseDataTable";
import { useApiRequest } from "../hooks/useApiRequest";
import { getAuditLogs } from "../services/auditLogsApi";
import { exportAuditLogsCsv, exportAuditLogsPdf } from "../services/enterpriseApi";
import { getUsers } from "../services/usersApi";
import type {
  AuditLogDto,
  AuditLogStatus,
  AuditLogStatusFilter,
  UserListItemDto,
} from "../types/Enterprise";
import "./AuditLogsPage.css";

const PAGE_SIZE = 10;

const statusLabel: Record<AuditLogStatus, string> = {
  0: "Success",
  1: "Failure",
};

const columns: EnterpriseDataTableColumn<AuditLogDto>[] = [
  { key: "id", header: "Log ID" },
  {
    key: "timestamp",
    header: "Timestamp",
    sortBy: "timestamp",
    render: (log) =>
      new Date(log.timestamp).toLocaleString("en-IN", {
        day: "2-digit",
        month: "short",
        year: "numeric",
        hour: "2-digit",
        minute: "2-digit",
      }),
  },
  { key: "userName", header: "User", sortBy: "userName" },
  { key: "action", header: "Action", sortBy: "action" },
  { key: "resource", header: "Resource" },
  {
    key: "status",
    header: "Status",
    sortBy: "status",
    render: (log) => (
      <StatusBadge
        label={statusLabel[log.status]}
        tone={log.status === 0 ? "success" : "danger"}
      />
    ),
  },
];

export default function AuditLogsPage() {
  const { error: toastError, success: toastSuccess } = useToast();
  const [userId, setUserId] = useState("");
  const [status, setStatus] = useState<"" | AuditLogStatusFilter>("");
  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [sortBy, setSortBy] = useState("timestamp");
  const [sortDir, setSortDir] = useState<"asc" | "desc">("desc");
  const [exporting, setExporting] = useState(false);

  const usersRequest = useApiRequest("audit-log-user-options", (signal) =>
    getUsers(
      { page: 1, pageSize: 100, sortBy: "name", sortDir: "asc" },
      signal,
    ),
  );
  const requestKey = JSON.stringify([
    userId,
    status,
    from,
    to,
    search,
    page,
    sortBy,
    sortDir,
  ]);
  const logsRequest = useApiRequest(requestKey, (signal) =>
    getAuditLogs(
      {
        page,
        pageSize: PAGE_SIZE,
        userId: userId || undefined,
        status: status || undefined,
        from: from || undefined,
        to: to || undefined,
        search: search.trim() || undefined,
        sortBy,
        sortDir,
      },
      signal,
    ),
  );

  async function handleExport(kind: "csv" | "pdf") {
    setExporting(true);
    try {
      const params = {
        userId: userId || undefined,
        status: status || undefined,
        from: from || undefined,
        to: to || undefined,
        search: search.trim() || undefined,
      };
      if (kind === "csv") {
        await exportAuditLogsCsv(params);
        toastSuccess("Audit logs CSV exported.");
      } else {
        await exportAuditLogsPdf(params);
        toastSuccess("Audit logs PDF exported.");
      }
    } catch (err: unknown) {
      toastError(getErrorMessage(err));
    } finally {
      setExporting(false);
    }
  }

  return (
    <div className="audit-page">
      <PageHeader
        title="Audit Logs"
        subtitle="Track user activity and important actions across the MDMS platform."
        actions={
          <div style={{ display: "flex", gap: "8px", flexWrap: "wrap" }}>
            <button
              type="button"
              disabled={exporting}
              onClick={() => void handleExport("csv")}
            >
              Export CSV
            </button>
            <button
              type="button"
              disabled={exporting}
              onClick={() => void handleExport("pdf")}
            >
              Export PDF
            </button>
          </div>
        }
      />

      <section className="audit-stats-grid">
        <StatCard
          label="Matching Activities"
          value={logsRequest.data?.totalCount.toLocaleString("en-IN") ?? "…"}
          description="Server-filtered audit records"
          icon="📋"
          accent="blue"
        />
      </section>

      <section className="audit-content-card">
        <div className="audit-content-header">
          <div>
            <h2>Activity History</h2>
            <p>Filter and page through audit records from the API.</p>
          </div>
          {logsRequest.data && (
            <span className="audit-record-count">
              {logsRequest.data.totalCount.toLocaleString("en-IN")} records
            </span>
          )}
        </div>

        <div className="audit-filters">
          <div className="audit-filter-field">
            <label htmlFor="audit-user">User</label>
            <select
              id="audit-user"
              value={userId}
              onChange={(event) => {
                setUserId(event.target.value);
                setPage(1);
              }}
            >
              <option value="">All users</option>
              {(usersRequest.data?.items ?? []).map((user: UserListItemDto) => (
                <option key={user.id} value={user.id}>
                  {user.name} ({user.email})
                </option>
              ))}
            </select>
          </div>
          <div className="audit-filter-field">
            <label htmlFor="audit-status">Status</label>
            <select
              id="audit-status"
              value={status}
              onChange={(event) => {
                setStatus(event.target.value as "" | AuditLogStatusFilter);
                setPage(1);
              }}
            >
              <option value="">All statuses</option>
              <option value="Success">Success</option>
              <option value="Failure">Failure</option>
            </select>
          </div>
          <div className="audit-filter-field">
            <label htmlFor="audit-from">From</label>
            <input
              id="audit-from"
              type="date"
              value={from}
              max={to || undefined}
              onChange={(event) => {
                setFrom(event.target.value);
                setPage(1);
              }}
            />
          </div>
          <div className="audit-filter-field">
            <label htmlFor="audit-to">To</label>
            <input
              id="audit-to"
              type="date"
              value={to}
              min={from || undefined}
              onChange={(event) => {
                setTo(event.target.value);
                setPage(1);
              }}
            />
          </div>
          <div className="audit-filter-field">
            <label htmlFor="audit-search">Search</label>
            <input
              id="audit-search"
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
            className="audit-reset-button"
            onClick={() => {
              setUserId("");
              setStatus("");
              setFrom("");
              setTo("");
              setSearch("");
              setPage(1);
            }}
          >
            Reset Filters
          </button>
        </div>

        {usersRequest.error && (
          <p role="alert">User filter options could not be loaded: {usersRequest.error}</p>
        )}
        {logsRequest.isLoading ? (
          <p role="status">Loading audit logs…</p>
        ) : logsRequest.error ? (
          <div role="alert">
            <p>{logsRequest.error}</p>
            <button type="button" onClick={logsRequest.retry}>Try again</button>
          </div>
        ) : logsRequest.data ? (
          <EnterpriseDataTable
            data={logsRequest.data.items}
            columns={columns}
            getRowKey={(log) => log.id}
            page={page}
            pageSize={PAGE_SIZE}
            totalCount={logsRequest.data.totalCount}
            sortBy={sortBy}
            sortDir={sortDir}
            isLoading={logsRequest.isLoading}
            onPageChange={setPage}
            onSortChange={(nextSortBy, nextSortDir) => {
              setSortBy(nextSortBy);
              setSortDir(nextSortDir);
              setPage(1);
            }}
          />
        ) : (
          <p role="status">No audit-log data is available.</p>
        )}
      </section>

      <p className="audit-note">
        Audit records are read-only and cannot be edited or deleted from this screen.
      </p>
    </div>
  );
}
