import { useState } from "react";
import PageHeader from "../../../shared/components/PageHeader";
import StatCard from "../../../shared/components/StatCard";
import StatusBadge from "../../../shared/components/StatusBadge";
import Tabs from "../../../shared/components/Tabs";
import EnterpriseDataTable, {
  type EnterpriseDataTableColumn,
} from "../components/EnterpriseDataTable";
import { useApiRequest } from "../hooks/useApiRequest";
import { getUsers, getUserStatusSummary } from "../services/usersApi";
import type {
  UserListItemDto,
  UserRole,
  UserStatus,
  UserStatusFilter,
} from "../types/Enterprise";
import "./UsersPage.css";

const PAGE_SIZE = 10;
const currentYear = new Date().getFullYear();
const years = Array.from({ length: 5 }, (_, index) => currentYear - index);

type UserTab = "admins" | "consumers";

const roleLabel: Record<UserRole, string> = {
  0: "Consumer",
  1: "Zone Admin",
  2: "Enterprise Admin",
};

const statusLabel: Record<UserStatus, string> = {
  0: "Active",
  1: "Inactive",
};

const columns: EnterpriseDataTableColumn<UserListItemDto>[] = [
  {
    key: "id",
    header: "User ID",
    render: (user) => <strong className="users-id">{user.id}</strong>,
  },
  {
    key: "name",
    header: "User",
    sortBy: "name",
    render: (user) => (
      <div className="users-name-cell">
        <span className="users-avatar">{user.name.charAt(0).toUpperCase()}</span>
        <strong>{user.name}</strong>
      </div>
    ),
  },
  { key: "email", header: "Email", sortBy: "email" },
  {
    key: "role",
    header: "Role",
    sortBy: "role",
    render: (user) => <span className="users-role">{roleLabel[user.role]}</span>,
  },
  {
    key: "zoneName",
    header: "Zone",
    sortBy: "zoneName",
    render: (user) => user.zoneName ?? "All zones",
  },
  {
    key: "status",
    header: "Status",
    sortBy: "status",
    render: (user) => (
      <StatusBadge
        label={statusLabel[user.status]}
        tone={user.status === 0 ? "active" : "inactive"}
      />
    ),
  },
];

export default function UsersPage() {
  const [activeTab, setActiveTab] = useState<UserTab>("admins");
  const [selectedYear, setSelectedYear] = useState(currentYear);
  const [status, setStatus] = useState<"" | UserStatusFilter>("");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [sortBy, setSortBy] = useState("name");
  const [sortDir, setSortDir] = useState<"asc" | "desc">("asc");

  const roleFilter =
    activeTab === "admins"
      ? ["Enterprise", "ZoneAdmin"] as const
      : ["EndUser"] as const;
  const requestKey = JSON.stringify([
    activeTab,
    status,
    search,
    page,
    sortBy,
    sortDir,
  ]);
  const usersRequest = useApiRequest(requestKey, (signal) =>
    getUsers(
      {
        page,
        pageSize: PAGE_SIZE,
        roles: [...roleFilter],
        status: status || undefined,
        search: search.trim() || undefined,
        sortBy,
        sortDir,
      },
      signal,
    ),
  );
  const summaryRequest = useApiRequest(
    `user-status-summary:${selectedYear}`,
    (signal) => getUserStatusSummary(selectedYear, signal),
  );

  const summary = summaryRequest.data;
  const totalStatusCount =
    (summary?.active ?? 0) + (summary?.deactivated ?? 0);
  const activePercentage =
    totalStatusCount > 0 ? ((summary?.active ?? 0) / totalStatusCount) * 100 : 0;
  const donutBackground =
    totalStatusCount === 0
      ? "var(--surface-bg, #e5e7eb)"
      : `conic-gradient(#2563eb 0% ${activePercentage}%, #f59e0b ${activePercentage}% 100%)`;

  const tabs = [
    { value: "admins" as const, label: "Admins" },
    { value: "consumers" as const, label: "Consumers" },
  ];

  return (
    <main className="users-page">
      <PageHeader
        title="User & Role Management"
        subtitle="Monitor enterprise administrators, zone administrators and consumers."
      />

      <section className="users-stats" aria-label="User summary">
        <StatCard
          label={activeTab === "admins" ? "Administrators" : "Consumers"}
          value={usersRequest.data?.totalCount.toLocaleString("en-IN") ?? "…"}
          description="Current server-filtered role group"
          icon={activeTab === "admins" ? "🛡️" : "👤"}
          accent="blue"
        />
        <StatCard
          label="Active accounts"
          value={summary?.active.toLocaleString("en-IN") ?? "…"}
          description="Enterprise status summary"
          icon="✓"
          accent="green"
        />
        <StatCard
          label="Inactive accounts"
          value={summary?.deactivated.toLocaleString("en-IN") ?? "…"}
          description="Enterprise status summary"
          icon="○"
          accent="orange"
        />
      </section>

      <section className="users-analytics">
        <div className="users-analytics-heading">
          <div>
            <h2>User Account Analytics</h2>
            <p>Active and inactive account distribution for the selected year.</p>
          </div>
          <label className="users-year-select">
            <span>Year</span>
            <select
              value={selectedYear}
              onChange={(event) => setSelectedYear(Number(event.target.value))}
            >
              {years.map((year) => (
                <option value={year} key={year}>{year}</option>
              ))}
            </select>
          </label>
        </div>

        {summaryRequest.isLoading ? (
          <p role="status">Loading account summary…</p>
        ) : summaryRequest.error ? (
          <div role="alert">
            <p>{summaryRequest.error}</p>
            <button type="button" onClick={summaryRequest.retry}>Try again</button>
          </div>
        ) : summary ? (
          <div className="users-chart-content">
            <div className="users-donut-wrapper">
              <div
                className="users-donut"
                style={{ background: donutBackground }}
                role="img"
                aria-label={`${summary.active} active and ${summary.deactivated} inactive users in ${summary.year}`}
              >
                <div className="users-donut-center">
                  <strong>{totalStatusCount.toLocaleString("en-IN")}</strong>
                  <span>Total Users</span>
                </div>
              </div>
            </div>
            <div className="users-chart-legend">
              <div className="users-legend-item">
                <span className="users-legend-dot active" />
                <div>
                  <span>Active Users</span>
                  <strong>{summary.active.toLocaleString("en-IN")}</strong>
                </div>
                <b>{activePercentage.toFixed(1)}%</b>
              </div>
              <div className="users-legend-item">
                <span className="users-legend-dot deactivated" />
                <div>
                  <span>Inactive Users</span>
                  <strong>{summary.deactivated.toLocaleString("en-IN")}</strong>
                </div>
                <b>{(100 - activePercentage).toFixed(1)}%</b>
              </div>
              <div className="users-chart-footnote">
                Account distribution for {summary.year}
              </div>
            </div>
          </div>
        ) : (
          <p role="status">No account summary is available.</p>
        )}
      </section>

      <section className="users-table-panel">
        <div className="users-table-heading">
          <div>
            <h2>Enterprise Users</h2>
            <p>Search, filter, sort and page using server-side queries.</p>
          </div>
          <label className="users-status-filter">
            <span>Status</span>
            <select
              value={status}
              onChange={(event) => {
                setStatus(event.target.value as "" | UserStatusFilter);
                setPage(1);
              }}
            >
              <option value="">All statuses</option>
              <option value="Active">Active</option>
              <option value="Inactive">Inactive</option>
            </select>
          </label>
        </div>

        <Tabs
          items={tabs}
          value={activeTab}
          onChange={(value) => {
            setActiveTab(value);
            setStatus("");
            setSearch("");
            setPage(1);
          }}
          ariaLabel="User role categories"
        />

        <label>
          Search users
          <input
            type="search"
            value={search}
            onChange={(event) => {
              setSearch(event.target.value);
              setPage(1);
            }}
          />
        </label>

        {usersRequest.isLoading ? (
          <p role="status">Loading users…</p>
        ) : usersRequest.error ? (
          <div role="alert">
            <p>{usersRequest.error}</p>
            <button type="button" onClick={usersRequest.retry}>Try again</button>
          </div>
        ) : usersRequest.data ? (
          <div className="users-table-content">
            <div className="users-tab-description">
              <strong>{activeTab === "admins" ? "Administrators" : "Consumers"}</strong>
              <span>{usersRequest.data.totalCount.toLocaleString("en-IN")} records</span>
            </div>
            <EnterpriseDataTable
              data={usersRequest.data.items}
              columns={columns}
              getRowKey={(user) => user.id}
              page={page}
              pageSize={PAGE_SIZE}
              totalCount={usersRequest.data.totalCount}
              sortBy={sortBy}
              sortDir={sortDir}
              isLoading={usersRequest.isLoading}
              onPageChange={setPage}
              onSortChange={(nextSortBy, nextSortDir) => {
                setSortBy(nextSortBy);
                setSortDir(nextSortDir);
                setPage(1);
              }}
            />
          </div>
        ) : (
          <p role="status">No user data is available.</p>
        )}
      </section>
    </main>
  );
}
