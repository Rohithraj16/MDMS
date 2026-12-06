import { useCallback, useEffect, useMemo, useState } from "react";
import { ConfirmDialog } from "../../../components/common";
import { useToast } from "../../../components/common/ToastContext";
import { useAuth } from "../../../context";
import { getErrorMessage } from "../../../services/http";
import DataTable, { type DataTableColumn } from "../../../shared/components/DataTable";
import PageHeader from "../../../shared/components/PageHeader";
import StatCard from "../../../shared/components/StatCard";
import StatusBadge from "../../../shared/components/StatusBadge";
import Tabs from "../../../shared/components/Tabs";
import {
	bulkDeactivateUsers,
	type BulkDeactivateUsersResponse,
} from "../../zone/services/zoneApi";
import {
	getUsers,
	getUserStatusSummary,
	type EnterpriseUserItem,
	type UserStatusSummaryDto,
} from "../services/enterpriseApi";
import "./UsersPage.css";

type UserTab = "admins" | "consumers";
const YEAR_OPTIONS = [2024, 2025, 2026, 2027];

export default function UsersPage() {
	const { user: currentUser } = useAuth();
	const { error: toastError, success: toastSuccess } = useToast();
	const [activeTab, setActiveTab] = useState<UserTab>("admins");
	const [selectedYear, setSelectedYear] = useState<number>(2026);
	const [statusFilter, setStatusFilter] = useState("All");
	const [users, setUsers] = useState<EnterpriseUserItem[]>([]);
	const [totalUsers, setTotalUsers] = useState(0);
	const [yearStats, setYearStats] = useState<UserStatusSummaryDto>({
		year: 2026,
		active: 0,
		deactivated: 0,
	});
	const [loadingUsers, setLoadingUsers] = useState(true);
	const [loadingStats, setLoadingStats] = useState(true);
	const [error, setError] = useState("");
	const [selectedIds, setSelectedIds] = useState<Set<string>>(() => new Set());
	const [isConfirmBulkOpen, setIsConfirmBulkOpen] = useState(false);
	const [singleTarget, setSingleTarget] = useState<EnterpriseUserItem | null>(null);
	const [isBulkSaving, setIsBulkSaving] = useState(false);
	const [bulkSummary, setBulkSummary] = useState<BulkDeactivateUsersResponse | null>(null);
	const [refreshKey, setRefreshKey] = useState(0);

	useEffect(() => {
		const controller = new AbortController();
		setLoadingStats(true);
		getUserStatusSummary(selectedYear, controller.signal)
			.then((data) => {
				if (!controller.signal.aborted) setYearStats(data);
			})
			.catch((err: unknown) => {
				if (!controller.signal.aborted) toastError(getErrorMessage(err));
			})
			.finally(() => {
				if (!controller.signal.aborted) setLoadingStats(false);
			});
		return () => controller.abort();
	}, [selectedYear, refreshKey, toastError]);

	useEffect(() => {
		const controller = new AbortController();
		setLoadingUsers(true);
		setError("");
		getUsers(
			{
				role: activeTab === "admins" ? ["Enterprise", "ZoneAdmin"] : ["EndUser"],
				status: statusFilter === "All" ? undefined : statusFilter,
				page: 1,
				pageSize: 100,
			},
			controller.signal,
		)
			.then((res) => {
				if (!controller.signal.aborted) {
					setUsers(res.items);
					setTotalUsers(res.totalCount);
				}
			})
			.catch((err: unknown) => {
				if (!controller.signal.aborted) setError(getErrorMessage(err));
			})
			.finally(() => {
				if (!controller.signal.aborted) setLoadingUsers(false);
			});
		return () => controller.abort();
	}, [activeTab, statusFilter, refreshKey]);

	function toggleSelect(id: string) {
		setSelectedIds((prev) => {
			const next = new Set(prev);
			if (next.has(id)) next.delete(id);
			else next.add(id);
			return next;
		});
	}

	const deactivateIds = useCallback(
		async (ids: string[]) => {
			if (ids.length === 0) return;
			setIsBulkSaving(true);
			try {
				const res = await bulkDeactivateUsers(ids);
				setBulkSummary(res);
				setSelectedIds((prev) => {
					const next = new Set(prev);
					ids.forEach((id) => next.delete(id));
					return next;
				});
				setIsConfirmBulkOpen(false);
				setSingleTarget(null);
				setRefreshKey((k) => k + 1);
				toastSuccess(
					`Deactivated ${res.deactivatedCount} user(s)` +
						(res.alreadyDeactivatedCount > 0 ? `, ${res.alreadyDeactivatedCount} already inactive` : "") +
						(res.failedCount > 0 ? `, ${res.failedCount} failed` : ""),
				);
			} catch (err: unknown) {
				toastError(getErrorMessage(err));
			} finally {
				setIsBulkSaving(false);
			}
		},
		[toastError, toastSuccess],
	);

	async function handleBulkDeactivate() {
		await deactivateIds(Array.from(selectedIds));
	}

	const columns = useMemo<DataTableColumn<EnterpriseUserItem>[]>(
		() => [
			{
				key: "id",
				header: "Select",
				sortable: false,
				render: (u) => {
					const isSelf = currentUser?.id === u.id;
					const canDeactivate = u.status === "Active" && !isSelf;
					return (
						<input
							type="checkbox"
							aria-label={`Select ${u.name}`}
							disabled={!canDeactivate}
							checked={canDeactivate && selectedIds.has(u.id)}
							onChange={() => canDeactivate && toggleSelect(u.id)}
						/>
					);
				},
			},
			{
				key: "name",
				header: "User",
				render: (user) => (
					<div className="users-name-cell">
						<span className="users-avatar">{user.name.charAt(0).toUpperCase()}</span>
						<strong>{user.name}</strong>
					</div>
				),
			},
			{ key: "email", header: "Email" },
			{
				key: "role",
				header: "Role",
				render: (user) => <span className="users-role">{user.role}</span>,
			},
			{
				key: "zoneName",
				header: "Zone",
				render: (user) => user.zoneName ?? "All Zones",
			},
			{
				key: "status",
				header: "Status",
				render: (user) => (
					<StatusBadge
						label={user.status}
						tone={user.status === "Active" ? "active" : "inactive"}
					/>
				),
			},
			{
				key: "id",
				header: "Action",
				sortable: false,
				render: (user) => {
					if (user.status !== "Active") {
						return <span style={{ color: "var(--text-secondary)", fontSize: "12px" }}>Deactivated</span>;
					}
					if (currentUser?.id === user.id) {
						return <span style={{ color: "var(--text-secondary)", fontSize: "12px" }}>Current user</span>;
					}
					return (
						<button
							type="button"
							className="zones-inline-btn"
							disabled={isBulkSaving}
							onClick={() => setSingleTarget(user)}
						>
							Deactivate
						</button>
					);
				},
			},
		],
		[currentUser?.id, isBulkSaving, selectedIds],
	);

	const totalYearlyUsers = yearStats.active + yearStats.deactivated;
	const activePercentage = totalYearlyUsers > 0 ? (yearStats.active / totalYearlyUsers) * 100 : 0;

	return (
		<main className="users-page">
			<PageHeader
				title="User & Role Management"
				subtitle="Monitor enterprise administrators, zone administrators and consumers."
				actions={
					<button
						type="button"
						disabled={selectedIds.size === 0 || isBulkSaving}
						onClick={() => setIsConfirmBulkOpen(true)}
					>
						Deactivate Selected ({selectedIds.size})
					</button>
				}
			/>

			<section className="users-stats">
				<StatCard
					label="Matching Users"
					value={totalUsers}
					description={`In ${activeTab} tab`}
					icon="👥"
					accent="blue"
				/>
				<StatCard
					label={`Active (${selectedYear})`}
					value={loadingStats ? "…" : yearStats.active}
					description="Year-end snapshot"
					icon="✓"
					accent="green"
				/>
				<StatCard
					label={`Deactivated (${selectedYear})`}
					value={loadingStats ? "…" : yearStats.deactivated}
					description="Year-end snapshot"
					icon="○"
					accent="orange"
				/>
			</section>

			<section className="users-analytics">
				<div className="users-analytics-heading">
					<div>
						<h2>User Account Analytics</h2>
						<p>Year-end active and deactivated account snapshot from PostgreSQL.</p>
					</div>

					<label className="users-year-select">
						<span>Year</span>
						<select
							value={selectedYear}
							onChange={(event) => setSelectedYear(Number(event.target.value))}
						>
							{YEAR_OPTIONS.map((year) => (
								<option value={year} key={year}>
									{year}
								</option>
							))}
						</select>
					</label>
				</div>

				<div className="users-chart-content">
					<div className="users-donut-wrapper">
						<div
							className="users-donut"
							style={{
								background: `conic-gradient(#2563eb 0% ${activePercentage}%, #f59e0b ${activePercentage}% 100%)`,
							}}
							role="img"
							aria-label={`${yearStats.active} active and ${yearStats.deactivated} deactivated users in ${selectedYear}`}
						>
							<div className="users-donut-center">
								<strong>{totalYearlyUsers.toLocaleString("en-IN")}</strong>
								<span>Total Users</span>
							</div>
						</div>
					</div>

					<div className="users-chart-legend">
						<div className="users-legend-item">
							<span className="users-legend-dot active" />
							<div>
								<span>Active Users</span>
								<strong>{yearStats.active.toLocaleString("en-IN")}</strong>
							</div>
							<b>{activePercentage.toFixed(1)}%</b>
						</div>

						<div className="users-legend-item">
							<span className="users-legend-dot deactivated" />
							<div>
								<span>Deactivated Users</span>
								<strong>{yearStats.deactivated.toLocaleString("en-IN")}</strong>
							</div>
							<b>{(totalYearlyUsers > 0 ? 100 - activePercentage : 0).toFixed(1)}%</b>
						</div>

						<div className="users-chart-footnote">
							Year-end snapshot for {selectedYear}
						</div>
					</div>
				</div>
			</section>

			{bulkSummary && (
				<div role="status" style={{ padding: "12px", borderRadius: "8px", background: "var(--surface-muted)" }}>
					<strong>Bulk Deactivation:</strong> {bulkSummary.deactivatedCount} deactivated,{" "}
					{bulkSummary.alreadyDeactivatedCount} already inactive, {bulkSummary.failedCount} failed.
				</div>
			)}

			<section className="users-table-panel">
				<div className="users-table-heading">
					<div>
						<h2>Enterprise Users</h2>
						<p>View user profiles, assigned roles and account status.</p>
					</div>

					<label className="users-status-filter">
						<span>Status</span>
						<select
							value={statusFilter}
							onChange={(event) => setStatusFilter(event.target.value)}
						>
							<option value="All">All Statuses</option>
							<option value="Active">Active</option>
							<option value="Inactive">Inactive</option>
						</select>
					</label>
				</div>

				<Tabs
					items={[
						{ value: "admins" as const, label: "Admins" },
						{ value: "consumers" as const, label: "Consumers" },
					]}
					value={activeTab}
					onChange={(value) => {
						setActiveTab(value);
						setSelectedIds(new Set());
					}}
					ariaLabel="User role categories"
				/>

				<div className="users-table-content">
					{error && (
						<p role="alert" style={{ color: "var(--danger-text, #b91c1c)" }}>
							{error}
						</p>
					)}
					{loadingUsers ? (
						<p role="status">Loading users…</p>
					) : (
						<DataTable
							data={users}
							columns={columns}
							getRowKey={(user) => user.id}
							pageSize={10}
						/>
					)}
				</div>
			</section>

			<ConfirmDialog
				isOpen={Boolean(singleTarget)}
				title={`Deactivate "${singleTarget?.name}"?`}
				message={`Deactivating ${singleTarget?.email} prevents them from signing in to MDMS.`}
				confirmText="Deactivate"
				loadingText="Deactivating…"
				loading={isBulkSaving}
				onCancel={() => {
					if (!isBulkSaving) setSingleTarget(null);
				}}
				onConfirm={() => {
					if (singleTarget) void deactivateIds([singleTarget.id]);
				}}
			/>

			<ConfirmDialog
				isOpen={isConfirmBulkOpen}
				title="Deactivate selected users?"
				message={`You are about to deactivate ${selectedIds.size} selected user account(s).`}
				confirmText="Deactivate"
				loadingText="Deactivating…"
				loading={isBulkSaving}
				onCancel={() => setIsConfirmBulkOpen(false)}
				onConfirm={() => void handleBulkDeactivate()}
			/>
		</main>
	);
}
