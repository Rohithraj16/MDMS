import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { getErrorMessage } from "../../../services/http";
import { formatDate, formatMoney, formatMonth } from "../../../services/clientPolicy";
import PageHeader from "../../../shared/components/PageHeader";
import StatusBadge, { type StatusBadgeTone } from "../../../shared/components/StatusBadge";
import Tabs, { type TabItem } from "../../../shared/components/Tabs";
import { getBills } from "../services/billingApi";
import type {
	BillListItemDto,
	BillStatus,
	BillStatusFilter,
} from "../types/billing";
import type { PagedResultDto } from "../types/common";
import { useActiveCustomerId } from "../hooks/useActiveCustomerId";
import "./BillsPage.css";
import "../../../shared/components/DataTable.css";

type BillFilter = "All" | BillStatusFilter;

const BILL_PAGE_SIZE = 8;

const statusLabel: Record<BillStatus, BillStatusFilter> = {
	0: "Pending",
	1: "Paid",
	2: "Overdue",
};

const statusTone: Record<BillStatus, StatusBadgeTone> = {
	0: "warning",
	1: "success",
	2: "danger",
};

const billTabs: TabItem<BillFilter>[] = [
	{ value: "All", label: "All bills" },
	{ value: "Pending", label: "Pending" },
	{ value: "Paid", label: "Paid" },
	{ value: "Overdue", label: "Overdue" },
];

export default function BillsPage() {
	const userId = useActiveCustomerId();
	const [filter, setFilter] = useState<BillFilter>("All");
	const [search, setSearch] = useState("");
	const [page, setPage] = useState(1);
	const [requestState, setRequestState] = useState<{
		key: string;
		result: PagedResultDto<BillListItemDto> | null;
		error: string;
		loading: boolean;
	}>({ key: "", result: null, error: "", loading: true });
	const [attempt, setAttempt] = useState(0);
	const requestKey = `${userId ?? ""}:${filter}:${search.trim()}:${page}:${attempt}`;
	const isCurrentRequest = requestState.key === requestKey;
	const result = isCurrentRequest ? requestState.result : null;
	const loading = Boolean(userId) && (!isCurrentRequest || requestState.loading);
	const error = userId
		? isCurrentRequest
			? requestState.error
			: ""
		: "A signed-in end-user account is required to load bills.";

	useEffect(() => {
		const controller = new AbortController();
		if (!userId) {
			return () => controller.abort();
		}

		getBills(
			userId,
			page,
			BILL_PAGE_SIZE,
			filter === "All" ? undefined : filter,
			controller.signal,
			search.trim() || undefined,
		)
			.then((nextResult) => {
				setRequestState({
					key: requestKey,
					result: nextResult,
					error: "",
					loading: false,
				});
			})
			.catch((err: unknown) => {
				if (!controller.signal.aborted) {
					setRequestState({
						key: requestKey,
						result: null,
						error: getErrorMessage(err),
						loading: false,
					});
				}
			});
		return () => controller.abort();
	}, [attempt, filter, page, requestKey, search, userId]);

	return (
		<section className="bills-page">
			<PageHeader title="My bills" subtitle="Review your monthly bills, meters, and payment status." />
			<p className="bills-note">All bills are generated on the 1st of every month.</p>
			<div style={{ display: "flex", justifyContent: "space-between", flexWrap: "wrap", gap: 12, marginBottom: 14 }}>
				<Tabs
					items={billTabs}
					value={filter}
					onChange={(value) => {
						setFilter(value);
						setPage(1);
					}}
					ariaLabel="Filter bills by status"
				/>
				<input
					type="search"
					aria-label="Search bills by meter number"
					placeholder="Search by meter number..."
					value={search}
					onChange={(e) => {
						setSearch(e.target.value);
						setPage(1);
					}}
					style={{ padding: "8px 12px", borderRadius: 8, border: "1px solid var(--control-border)", background: "var(--surface-background)", color: "var(--text-primary)" }}
				/>
			</div>
			{loading ? (
				<p role="status" className="bills-state">Loading bills…</p>
			) : error ? (
				<div className="bills-error" role="alert">
					<span>{error}</span>
					<button type="button" onClick={() => setAttempt((value) => value + 1)}>
						Try again
					</button>
				</div>
			) : (
				<>
					<div className="bills-table-wrap">
						<table className="data-table">
							<thead>
								<tr>
									<th scope="col">Billing month</th>
									<th scope="col">Meter</th>
									<th scope="col">Units</th>
									<th scope="col">Amount</th>
									<th scope="col">Due date</th>
									<th scope="col">Status</th>
									<th scope="col">Action</th>
								</tr>
							</thead>
							<tbody>
								{result?.items.length ? (
									result.items.map((bill) => (
										<tr key={bill.id}>
											<td>{formatMonth(bill.billingMonth)}</td>
											<td>{bill.meterNumber ?? "—"}</td>
											<td>{bill.unitsKwh.toLocaleString("en-IN", { maximumFractionDigits: 2 })} kWh</td>
											<td>{formatMoney(bill.amount)}</td>
											<td>{formatDate(bill.dueDate)}</td>
											<td>
												<StatusBadge
													label={statusLabel[bill.status]}
													tone={statusTone[bill.status]}
												/>
											</td>
											<td>
												<div style={{ display: "flex", gap: 8, flexWrap: "wrap" }}>
													<Link className="bill-action" to={`/user/bills/${bill.id}`}>
														View bill
													</Link>
													{bill.status !== 1 && (
														<Link className="bill-action" to={`/user/bills/${bill.id}/pay`}>
															Pay
														</Link>
													)}
												</div>
											</td>
										</tr>
									))
								) : (
									<tr>
										<td colSpan={7}>No bills found.</td>
									</tr>
								)}
							</tbody>
						</table>
					</div>
					{result && result.totalPages > 1 && (
						<nav className="data-table__pagination" aria-label="Bills pagination">
							<span>
								Showing {(page - 1) * BILL_PAGE_SIZE + 1}-
								{Math.min(page * BILL_PAGE_SIZE, result.totalCount)} of {result.totalCount}
							</span>
							<button
								type="button"
								onClick={() => setPage((current) => current - 1)}
								disabled={page <= 1 || loading}
							>
								Previous
							</button>
							<span>Page {page} of {result.totalPages}</span>
							<button
								type="button"
								onClick={() => setPage((current) => current + 1)}
								disabled={page >= result.totalPages || loading}
							>
								Next
							</button>
						</nav>
					)}
				</>
			)}
		</section>
	);
}
