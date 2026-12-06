import { useEffect, useMemo, useState } from "react";
import { useToast } from "../../../components/common/ToastContext";
import { getErrorMessage } from "../../../services/http";
import DataTable, { type DataTableColumn } from "../../../shared/components/DataTable";
import PageHeader from "../../../shared/components/PageHeader";
import StatCard from "../../../shared/components/StatCard";
import {
	exportAuditLogsCsv,
	exportAuditLogsPdf,
	getAuditLogs,
	type AuditLogItem,
} from "../services/enterpriseApi";
import "./AuditLogsPage.css";

const formatTimestamp = (timestamp: string) =>
	new Date(timestamp).toLocaleString("en-IN", {
		day: "2-digit",
		month: "short",
		year: "numeric",
		hour: "2-digit",
		minute: "2-digit",
	});

export default function AuditLogsPage() {
	const { error: toastError, success: toastSuccess } = useToast();
	const [statusFilter, setStatusFilter] = useState("All");
	const [fromDate, setFromDate] = useState("");
	const [toDate, setToDate] = useState("");
	const [search, setSearch] = useState("");
	const [page, setPage] = useState(1);
	const [logs, setLogs] = useState<AuditLogItem[]>([]);
	const [totalCount, setTotalCount] = useState(0);
	const [totalPages, setTotalPages] = useState(1);
	const [loading, setLoading] = useState(true);
	const [error, setError] = useState("");
	const [exporting, setExporting] = useState(false);

	useEffect(() => {
		if (fromDate && toDate && fromDate > toDate) {
			setError("From date must be on or before To date.");
			setLoading(false);
			return;
		}

		const controller = new AbortController();
		setLoading(true);
		setError("");
		getAuditLogs(
			{
				status: statusFilter === "All" ? undefined : statusFilter,
				from: fromDate || undefined,
				to: toDate || undefined,
				search: search.trim() || undefined,
				page,
				pageSize: 20,
			},
			controller.signal,
		)
			.then((res) => {
				if (!controller.signal.aborted) {
					setLogs(res.items);
					setTotalCount(res.totalCount);
					setTotalPages(Math.max(1, res.totalPages));
				}
			})
			.catch((err: unknown) => {
				if (!controller.signal.aborted) setError(getErrorMessage(err));
			})
			.finally(() => {
				if (!controller.signal.aborted) setLoading(false);
			});

		return () => controller.abort();
	}, [statusFilter, fromDate, toDate, search, page]);

	const columns = useMemo<DataTableColumn<AuditLogItem>[]>(
		() => [
			{
				key: "timestamp",
				header: "Timestamp",
				sortable: true,
				render: (row) => formatTimestamp(row.timestamp),
			},
			{ key: "userName", header: "User", sortable: true },
			{ key: "action", header: "Action", sortable: true },
			{ key: "resource", header: "Resource", sortable: true },
			{ key: "status", header: "Status", sortable: true },
		],
		[],
	);

	const successCount = logs.filter((l) => l.status === "Success").length;
	const failedCount = logs.filter((l) => l.status === "Failure").length;

	async function handleExport(kind: "csv" | "pdf") {
		if (fromDate && toDate && fromDate > toDate) return;
		setExporting(true);
		const params = {
			status: statusFilter === "All" ? undefined : statusFilter,
			from: fromDate || undefined,
			to: toDate || undefined,
			search: search.trim() || undefined,
		};
		try {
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
				subtitle="Track user activities and monitor important actions across the MDMS platform."
				actions={
					<div style={{ display: "flex", gap: "8px", flexWrap: "wrap" }}>
						<button
							type="button"
							className="audit-reset-button"
							disabled={exporting || loading}
							onClick={() => void handleExport("csv")}
						>
							Export CSV
						</button>
						<button
							type="button"
							className="audit-reset-button"
							disabled={exporting || loading}
							onClick={() => void handleExport("pdf")}
						>
							Download PDF
						</button>
					</div>
				}
			/>

			<section className="audit-stats-grid">
				<StatCard
					label="Matching Records"
					value={totalCount}
					description="Server-side filtered count"
					icon="📋"
					accent="blue"
				/>
				<StatCard
					label="Page Success"
					value={successCount}
					description="Succeeded on this page"
					icon="✓"
					accent="green"
				/>
				<StatCard
					label="Page Failures"
					value={failedCount}
					description="Failed on this page"
					icon="⚠️"
					accent="red"
				/>
			</section>

			<section className="audit-content-card">
				<div className="audit-content-header">
					<div>
						<h2>Activity History</h2>
						<p>
							Review who performed an action, what resource was affected, and when it happened.
						</p>
					</div>
					<span className="audit-record-count">
						Page {page} of {totalPages} ({totalCount} total)
					</span>
				</div>

				<div className="audit-filters">
					<div className="audit-filter-field">
						<label htmlFor="audit-search">Search</label>
						<input
							id="audit-search"
							type="search"
							placeholder="Action, resource, or user…"
							value={search}
							onChange={(e) => {
								setSearch(e.target.value);
								setPage(1);
							}}
						/>
					</div>

					<div className="audit-filter-field">
						<label htmlFor="audit-status">Status</label>
						<select
							id="audit-status"
							value={statusFilter}
							onChange={(event) => {
								setStatusFilter(event.target.value);
								setPage(1);
							}}
						>
							<option value="All">All Statuses</option>
							<option value="Success">Success</option>
							<option value="Failure">Failure</option>
						</select>
					</div>

					<div className="audit-filter-field">
						<label htmlFor="audit-from">From Date</label>
						<input
							id="audit-from"
							type="date"
							value={fromDate}
							max={toDate || undefined}
							onChange={(event) => {
								setFromDate(event.target.value);
								setPage(1);
							}}
						/>
					</div>

					<div className="audit-filter-field">
						<label htmlFor="audit-to">To Date</label>
						<input
							id="audit-to"
							type="date"
							value={toDate}
							min={fromDate || undefined}
							onChange={(event) => {
								setToDate(event.target.value);
								setPage(1);
							}}
						/>
					</div>

					<button
						type="button"
						className="audit-reset-button"
						onClick={() => {
							setSearch("");
							setStatusFilter("All");
							setFromDate("");
							setToDate("");
							setPage(1);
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
					<p role="status">Loading audit logs…</p>
				) : (
					<>
						<DataTable
							data={logs}
							columns={columns}
							getRowKey={(row) => row.id}
							pageSize={20}
						/>
						{totalPages > 1 && (
							<div style={{ display: "flex", gap: "10px", justifyContent: "flex-end", marginTop: "12px" }}>
								<button
									type="button"
									className="audit-reset-button"
									disabled={page <= 1}
									onClick={() => setPage((p) => Math.max(1, p - 1))}
								>
									Previous Page
								</button>
								<button
									type="button"
									className="audit-reset-button"
									disabled={page >= totalPages}
									onClick={() => setPage((p) => p + 1)}
								>
									Next Page
								</button>
							</div>
						)}
					</>
				)}
			</section>

			<p className="audit-note">
				Audit records are displayed in read-only mode. Entries cannot be edited or deleted from this screen.
			</p>
		</div>
	);
}
