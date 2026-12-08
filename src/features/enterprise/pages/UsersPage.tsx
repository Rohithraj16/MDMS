import { useCallback, useEffect, useMemo, useState } from "react";
import { ConfirmDialog } from "../../../components/common";
import { useToast } from "../../../components/common/ToastContext";
import { useAuth } from "../../../context";
import UserInviteDialog from "../../../shared/components/UserInviteDialog";
import { createManagedUser, resendUserInvite } from "../../../services/userManagement";
import { getErrorMessage } from "../../../services/http";
import { AnalyticsDoughnutChart } from "../../../shared/components/AnalyticsCharts";
import PageHeader from "../../../shared/components/PageHeader";
import StatCard from "../../../shared/components/StatCard";
import StatusBadge from "../../../shared/components/StatusBadge";
import Tabs from "../../../shared/components/Tabs";
import {
  bulkDeactivateUsers,
  type BulkDeactivateUsersResponse,
} from "../../zone/services/zoneApi";
import EnterpriseDataTable, {
  type EnterpriseDataTableColumn,
} from "../components/EnterpriseDataTable";
import { useApiRequest } from "../hooks/useApiRequest";
import {
  bulkActivateUsers,
  getUsers,
  getUserStatusSummary,
  updateUserStatus,
} from "../services/usersApi";
import { getZones } from "../services/zonesApi";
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

const tabs: { value: UserTab; label: string }[] = [
  { value: "admins", label: "Admins" },
  { value: "consumers", label: "Consumers" },
];

export default function UsersPage() {
  const { user: currentUser } = useAuth();
  const { error: toastError, success: toastSuccess } = useToast();
  const [activeTab, setActiveTab] = useState<UserTab>("admins");
  const [selectedYear, setSelectedYear] = useState(currentYear);
  const [status, setStatus] = useState<"" | UserStatusFilter>("");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [sortBy, setSortBy] = useState("name");
  const [sortDir, setSortDir] = useState<"asc" | "desc">("asc");
  const [selectedIds, setSelectedIds] = useState<Set<string>>(() => new Set());
  const [bulkAction, setBulkAction] = useState<"Active" | "Inactive" | null>(null);
  const [singleTarget, setSingleTarget] = useState<{
    user: UserListItemDto;
    targetStatus: "Active" | "Inactive";
  } | null>(null);
  const [isUpdatingStatus, setIsUpdatingStatus] = useState(false);
  const [bulkSummary, setBulkSummary] = useState<{
    action: "Active" | "Inactive";
    result: BulkDeactivateUsersResponse;
  } | null>(null);
  const [isInviteOpen, setIsInviteOpen] = useState(false);
  const [invitePendingId, setInvitePendingId] = useState<string | null>(null);
  const [inviteZones, setInviteZones] = useState<{ id: string; name: string }[]>([]);

  useEffect(() => {
    const controller = new AbortController();
    getZones({ page: 1, pageSize: 100, sortBy: "name", sortDir: "asc" }, controller.signal)
      .then((result) => {
        if (!controller.signal.aborted) setInviteZones(result.items.map(({ id, name }) => ({ id, name })));
      })
      .catch(() => undefined);
    return () => controller.abort();
  }, []);

  const roleFilter =
    activeTab === "admins"
      ? (["Enterprise", "ZoneAdmin"] as const)
      : (["EndUser"] as const);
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

  const toggleSelect = useCallback((id: string) => {
    setSelectedIds((prev) => {
      const next = new Set(prev);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });
  }, []);

  const handleSingleStatusChange = useCallback(async () => {
    if (!singleTarget || isUpdatingStatus) return;
    setIsUpdatingStatus(true);
    try {
      const updated = await updateUserStatus(singleTarget.user.id, singleTarget.targetStatus);
      setSelectedIds((prev) => {
        if (!prev.has(updated.id)) return prev;
        const next = new Set(prev);
        next.delete(updated.id);
        return next;
      });
      setSingleTarget(null);
      usersRequest.retry();
      summaryRequest.retry();
      toastSuccess(
        `User "${updated.name}" marked as ${singleTarget.targetStatus === "Active" ? "Active" : "Inactive"}.`,
      );
    } catch (err: unknown) {
      toastError(getErrorMessage(err));
    } finally {
      setIsUpdatingStatus(false);
    }
  }, [isUpdatingStatus, singleTarget, summaryRequest, toastError, toastSuccess, usersRequest]);

  const handleBulkStatusChange = useCallback(
    async (ids: string[], targetStatus: "Active" | "Inactive") => {
      if (ids.length === 0 || isUpdatingStatus) return;
      setIsUpdatingStatus(true);
      try {
        const res =
          targetStatus === "Active"
            ? await bulkActivateUsers(ids)
            : await bulkDeactivateUsers(ids);
        setBulkSummary({ action: targetStatus, result: res });
        setSelectedIds((prev) => {
          const next = new Set(prev);
          ids.forEach((id) => next.delete(id));
          return next;
        });
        setBulkAction(null);
        usersRequest.retry();
        summaryRequest.retry();
        const verb = targetStatus === "Active" ? "Activated" : "Deactivated";
        const unchangedLabel =
          targetStatus === "Active" ? "already active" : "already inactive";
        if (res.deactivatedCount === 0 && res.failedCount > 0) {
          const firstFailure = res.results.find((item) => !item.succeeded && item.outcome !== "AlreadyActive" && item.outcome !== "AlreadyDeactivated");
          toastError(firstFailure?.message || `${verb} 0 user(s), ${res.failedCount} failed.`);
        } else {
          toastSuccess(
            `${verb} ${res.deactivatedCount} user(s)` +
              (res.alreadyDeactivatedCount > 0 ? `, ${res.alreadyDeactivatedCount} ${unchangedLabel}` : "") +
              (res.failedCount > 0 ? `, ${res.failedCount} failed` : ""),
          );
        }
      } catch (err: unknown) {
        toastError(getErrorMessage(err));
      } finally {
        setIsUpdatingStatus(false);
      }
    },
    [isUpdatingStatus, summaryRequest, toastError, toastSuccess, usersRequest],
  );

  const handleResendInvite = useCallback(async (userId: string) => {
    setInvitePendingId(userId);
    try {
      await resendUserInvite(userId);
      toastSuccess("Invitation email sent.");
      usersRequest.retry();
    } catch (error) {
      toastError(getErrorMessage(error));
    } finally {
      setInvitePendingId(null);
    }
  }, [toastError, toastSuccess, usersRequest]);

  const columns = useMemo<EnterpriseDataTableColumn<UserListItemDto>[]>(
    () => [
      {
        key: "id",
        id: "select",
        header: "Select",
        render: (u) => {
          const isSelf = currentUser?.id === u.id;
          return (
            <input
              type="checkbox"
              aria-label={`Select ${u.name}`}
              disabled={isSelf || isUpdatingStatus}
              checked={!isSelf && selectedIds.has(u.id)}
              onChange={() => !isSelf && toggleSelect(u.id)}
            />
          );
        },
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
            label={user.invitePending ? "Invite pending" : statusLabel[user.status]}
            tone={user.invitePending ? "warning" : user.status === 0 ? "active" : "inactive"}
          />
        ),
      },
      {
        key: "id",
        id: "action",
        header: "Action",
        render: (user) => {
          if (currentUser?.id === user.id) {
            return <span style={{ color: "var(--text-secondary)", fontSize: "12px" }}>Current user</span>;
          }
          const nextStatus: "Active" | "Inactive" = user.status === 0 ? "Inactive" : "Active";
          return <div className="zones-action-group">
            {user.invitePending && <button type="button" className="zones-inline-btn" disabled={invitePendingId === user.id}
              onClick={() => void handleResendInvite(user.id)}>{invitePendingId === user.id ? "Sending..." : "Resend invite"}</button>}
            <button type="button" className="zones-inline-btn" disabled={isUpdatingStatus}
              onClick={() => setSingleTarget({ user, targetStatus: nextStatus })}>
              {user.status === 0 ? "Deactivate" : "Activate"}
            </button>
          </div>;
        },
      },
    ],
    [currentUser?.id, handleResendInvite, invitePendingId, isUpdatingStatus, selectedIds, toggleSelect],
  );

  const handleCreateUser = async (request: Parameters<typeof createManagedUser>[0]) => {
    try {
      const created = await createManagedUser(request);
      setIsInviteOpen(false);
      setActiveTab(created.role === 0 ? "consumers" : "admins");
      setStatus("");
      setSearch("");
      setPage(1);
      usersRequest.retry();
      summaryRequest.retry();
      toastSuccess(`Invitation sent to ${created.email}.`);
    } catch (error) {
      toastError(getErrorMessage(error));
      throw error;
    }
  };

  return (
    <main className="users-page">
      <PageHeader
        title="User & Role Management"
        subtitle="Monitor enterprise administrators, zone administrators and consumers."
        actions={
          <div className="zones-action-group">
            <button type="button" className="zones-inline-btn" onClick={() => setIsInviteOpen(true)}>Add user</button>
            <button
              type="button"
              className="zones-inline-btn"
              disabled={selectedIds.size === 0 || isUpdatingStatus}
              onClick={() => setBulkAction("Active")}
            >
              Activate Selected ({selectedIds.size})
            </button>
            <button
              type="button"
              className="zones-inline-btn"
              disabled={selectedIds.size === 0 || isUpdatingStatus}
              onClick={() => setBulkAction("Inactive")}
            >
              Deactivate Selected ({selectedIds.size})
            </button>
          </div>
        }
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
            <AnalyticsDoughnutChart
              title={`Account status for ${summary.year}`}
              labels={["Active users", "Inactive users"]}
              values={[summary.active, summary.deactivated]}
              colors={["#2563eb", "#f59e0b"]}
            />
          </div>
        ) : (
          <p role="status">No account summary is available.</p>
        )}
      </section>

      {bulkSummary && (
        <div role="status" style={{ padding: "12px", borderRadius: "8px", background: "var(--surface-muted)", marginBottom: "14px" }}>
          <strong>{bulkSummary.action === "Active" ? "Bulk Activation:" : "Bulk Deactivation:"}</strong>{" "}
          {bulkSummary.result.deactivatedCount} {bulkSummary.action === "Active" ? "activated" : "deactivated"},{" "}
          {bulkSummary.result.alreadyDeactivatedCount}{" "}
          {bulkSummary.action === "Active" ? "already active" : "already inactive"},{" "}
          {bulkSummary.result.failedCount} failed.
        </div>
      )}

      <section className="users-table-panel" aria-label="User directory">
        <div className="users-table-heading">
          <div>
            <h2>Enterprise Users</h2>
            <p>Search, filter, sort and page through administrators and consumers.</p>
          </div>
          {usersRequest.data && (
            <span className="users-record-count">
              {usersRequest.data.totalCount.toLocaleString("en-IN")}{" "}
              {activeTab === "admins" ? "administrators" : "consumers"}
            </span>
          )}
        </div>

        <Tabs
          items={tabs}
          value={activeTab}
          onChange={(value) => {
            setActiveTab(value);
            setStatus("");
            setSearch("");
            setPage(1);
            setSelectedIds(new Set());
          }}
          ariaLabel="User role categories"
        />

        <div className="users-toolbar" role="region" aria-label="User search and filter controls">
          <div className="users-toolbar__filters">
            <div className="users-search-box">
              <svg
                className="users-search-box__icon"
                viewBox="0 0 20 20"
                fill="none"
                stroke="currentColor"
                strokeWidth="1.75"
                aria-hidden="true"
              >
                <circle cx="9" cy="9" r="5.75" />
                <path d="M13.5 13.5 17 17" strokeLinecap="round" />
              </svg>
              <input
                type="search"
                className="users-search-box__input"
                aria-label="Search users by name, email or zone"
                value={search}
                onChange={(event) => {
                  setSearch(event.target.value);
                  setPage(1);
                }}
                placeholder="Search by name, email or zone..."
              />
            </div>

            <label className="users-status-filter">
              <span>Status</span>
              <select
                aria-label="Filter users by status"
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

          {(search.trim() !== "" || status !== "") && (
            <button
              type="button"
              className="users-clear-btn"
              onClick={() => {
                setSearch("");
                setStatus("");
                setPage(1);
              }}
            >
              Clear filters
            </button>
          )}
        </div>

        {usersRequest.isLoading ? (
          <div className="users-state-box" role="status">
            <span>Loading {activeTab === "admins" ? "administrators" : "consumers"}…</span>
          </div>
        ) : usersRequest.error ? (
          <div className="users-state-box users-state-box--error" role="alert">
            <span>{usersRequest.error}</span>
            <button type="button" className="zones-inline-btn" onClick={usersRequest.retry}>
              Try again
            </button>
          </div>
        ) : usersRequest.data ? (
          <div className="users-table-content">
            {usersRequest.data.items.length === 0 ? (
              <div className="users-empty-state" role="status">
                <strong>
                  No {activeTab === "admins" ? "administrators" : "consumers"} found
                </strong>
                <p>
                  {search.trim()
                    ? `No results match "${search.trim()}"${status ? ` with status ${status}` : ""}. Try searching by full name or email.`
                    : `No ${activeTab === "admins" ? "administrators" : "consumers"} match the selected filter.`}
                </p>
                {(search.trim() !== "" || status !== "") && (
                  <button
                    type="button"
                    className="zones-inline-btn"
                    onClick={() => {
                      setSearch("");
                      setStatus("");
                      setPage(1);
                    }}
                  >
                    Clear search &amp; filters
                  </button>
                )}
              </div>
            ) : (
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
            )}
          </div>
        ) : (
          <div className="users-state-box" role="status">
            <span>No user data is available.</span>
          </div>
        )}
      </section>

      <ConfirmDialog
        isOpen={Boolean(singleTarget)}
        title={
          singleTarget?.targetStatus === "Active"
            ? `Activate "${singleTarget.user.name}"?`
            : `Deactivate "${singleTarget?.user.name}"?`
        }
        message={
          singleTarget?.targetStatus === "Active"
            ? `Activating ${singleTarget.user.email} restores their ability to sign in to MDMS.`
            : `Deactivating ${singleTarget?.user.email} prevents them from signing in to MDMS.`
        }
        confirmText={singleTarget?.targetStatus === "Active" ? "Activate" : "Deactivate"}
        loadingText={singleTarget?.targetStatus === "Active" ? "Activating…" : "Deactivating…"}
        loading={isUpdatingStatus}
        onCancel={() => {
          if (!isUpdatingStatus) setSingleTarget(null);
        }}
        onConfirm={() => {
          void handleSingleStatusChange();
        }}
      />

      {isInviteOpen && <UserInviteDialog roles={["EndUser", "ZoneAdmin"]} zones={inviteZones}
        onClose={() => setIsInviteOpen(false)} onSubmit={handleCreateUser} />}

      <ConfirmDialog
        isOpen={bulkAction !== null}
        title={bulkAction === "Active" ? "Activate selected users?" : "Deactivate selected users?"}
        message={
          bulkAction === "Active"
            ? `You are about to activate ${selectedIds.size} selected user account(s).`
            : `You are about to deactivate ${selectedIds.size} selected user account(s).`
        }
        confirmText={bulkAction === "Active" ? "Activate" : "Deactivate"}
        loadingText={bulkAction === "Active" ? "Activating…" : "Deactivating…"}
        loading={isUpdatingStatus}
        onCancel={() => {
          if (!isUpdatingStatus) setBulkAction(null);
        }}
        onConfirm={() => {
          if (bulkAction) void handleBulkStatusChange(Array.from(selectedIds), bulkAction);
        }}
      />
    </main>
  );
}
