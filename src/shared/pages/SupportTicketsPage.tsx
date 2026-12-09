import { useEffect, useState, type FormEvent } from "react";
import { useSearchParams } from "react-router-dom";
import { useAuth } from "../../context";
import { useToast } from "../../components/common/ToastContext";
import { getErrorMessage } from "../../services/http";
import { formatDateTime, formatMonth } from "../../services/clientPolicy";
import PageHeader from "../components/PageHeader";
import StatCard from "../components/StatCard";
import StatusBadge, { type StatusBadgeTone } from "../components/StatusBadge";
import Modal from "./Modal";
import { getBills, getPaymentHistory, type PaymentHistoryItemDto } from "../../features/end-user/services/billingApi";
import type { BillListItemDto } from "../../features/end-user/types/billing";
import {
	addSupportTicketNote,
	createSupportTicket,
	getSupportTicketDetails,
	getSupportTickets,
	getSupportTicketSummary,
	updateSupportTicketStatus,
	type SupportTicketCategory,
	type SupportTicketDetailsDto,
	type SupportTicketDto,
	type SupportTicketStatus,
	type SupportTicketSummaryDto,
} from "../services/supportTicketsApi";
import type { PagedResultDto } from "../../features/zone/types/common";
import "./SupportTicketsPage.css";
import "../components/DataTable.css";

const CATEGORY_LABELS: Record<SupportTicketCategory, string> = {
	0: "Billing",
	1: "Payment",
	2: "Meter",
	3: "Account",
	4: "Other",
};

const STATUS_LABELS: Record<SupportTicketStatus, string> = {
	0: "Open",
	1: "In Progress",
	2: "Resolved",
	3: "Closed",
};

const STATUS_TONES: Record<SupportTicketStatus, StatusBadgeTone> = {
	0: "warning",
	1: "maintenance",
	2: "success",
	3: "neutral",
};

export default function SupportTicketsPage() {
	const { user } = useAuth();
	const { success: toastSuccess, error: toastError } = useToast();
	const [searchParams] = useSearchParams();
	const initialBillId = searchParams.get("billId") ?? "";
	const initialPaymentId = searchParams.get("paymentId") ?? "";

	const isAdmin = user?.role === "ZoneAdmin" || user?.role === "Enterprise";
	const [page, setPage] = useState(1);
	const [statusFilter, setStatusFilter] = useState<"" | SupportTicketStatus>("");
	const [categoryFilter, setCategoryFilter] = useState<"" | SupportTicketCategory>("");
	const [search, setSearch] = useState("");
	const [refreshKey, setRefreshKey] = useState(0);

	const [summary, setSummary] = useState<SupportTicketSummaryDto | null>(null);
	const [ticketsState, setTicketsState] = useState<{
		key: string;
		data?: PagedResultDto<SupportTicketDto>;
		error?: string;
	}>({ key: "" });
	const [selectedId, setSelectedId] = useState<string | null>(null);
	const [rawDetails, setDetails] = useState<SupportTicketDetailsDto | null>(null);
	const [detailsLoadedKey, setDetailsLoadedKey] = useState("");

	// Create ticket modal state (End User / Zone Admin)
	const [createOpen, setCreateOpen] = useState(Boolean(initialBillId || initialPaymentId));
	const [category, setCategory] = useState<SupportTicketCategory>(initialPaymentId ? 1 : initialBillId ? 0 : 0);
	const [subject, setSubject] = useState("");
	const [description, setDescription] = useState("");
	const [billId, setBillId] = useState(initialBillId);
	const [paymentId, setPaymentId] = useState(initialPaymentId);
	const [createError, setCreateError] = useState("");
	const [isCreating, setIsCreating] = useState(false);
	const [customerBills, setCustomerBills] = useState<BillListItemDto[]>([]);
	const [customerPayments, setCustomerPayments] = useState<PaymentHistoryItemDto[]>([]);

	// Detail action state
	const [followUpNote, setFollowUpNote] = useState("");
	const [isAddingNote, setIsAddingNote] = useState(false);
	const [nextStatus, setNextStatus] = useState<SupportTicketStatus>(1);
	const [resolutionNote, setResolutionNote] = useState("");
	const [isUpdatingStatus, setIsUpdatingStatus] = useState(false);

	const requestKey = JSON.stringify([page, statusFilter, categoryFilter, search.trim(), refreshKey]);
	const isCurrent = ticketsState.key === requestKey;
	const isLoading = !isCurrent;
	const loadError = isCurrent ? (ticketsState.error ?? "") : "";
	const listData = isCurrent ? ticketsState.data : undefined;

	useEffect(() => {
		const controller = new AbortController();
		getSupportTicketSummary(undefined, controller.signal)
			.then((res) => {
				if (!controller.signal.aborted) setSummary(res);
			})
			.catch(() => undefined);

		getSupportTickets(
			{
				page,
				pageSize: 10,
				status: statusFilter === "" ? undefined : statusFilter,
				category: categoryFilter === "" ? undefined : categoryFilter,
				search: search.trim() || undefined,
			},
			controller.signal,
		)
			.then((res) => {
				if (!controller.signal.aborted) {
					setTicketsState({ key: requestKey, data: res });
					setSelectedId((prev) => prev || res.items[0]?.id || null);
				}
			})
			.catch((err: unknown) => {
				if (!controller.signal.aborted) {
					setTicketsState({ key: requestKey, error: getErrorMessage(err) });
				}
			});

		return () => controller.abort();
	}, [page, statusFilter, categoryFilter, search, refreshKey, requestKey]);

	const detailsKey = selectedId ? `${selectedId}:${refreshKey}` : "";
	const details = selectedId && rawDetails?.ticket.id === selectedId ? rawDetails : null;
	const detailsLoading = Boolean(selectedId) && !details && detailsLoadedKey !== detailsKey;

	useEffect(() => {
		if (!selectedId) return;
		const controller = new AbortController();
		getSupportTicketDetails(selectedId, controller.signal)
			.then((res) => {
				if (!controller.signal.aborted) {
					setDetails(res);
					setDetailsLoadedKey(detailsKey);
					setNextStatus(res.ticket.status === 0 ? 1 : res.ticket.status);
					setResolutionNote(res.ticket.resolutionNote ?? "");
				}
			})
			.catch((err: unknown) => {
				if (!controller.signal.aborted) {
					setDetailsLoadedKey(detailsKey);
					toastError(getErrorMessage(err));
				}
			});

		return () => controller.abort();
	}, [detailsKey, refreshKey, selectedId, toastError]);

	useEffect(() => {
		if (user?.role !== "EndUser" || !user?.id || !createOpen) return;
		const controller = new AbortController();
		Promise.all([
			getBills(user.id, 1, 20, undefined, controller.signal).catch(() => null),
			getPaymentHistory(1, 20, controller.signal).catch(() => null),
		]).then(([billsRes, paymentsRes]) => {
			if (controller.signal.aborted) return;
			if (billsRes) setCustomerBills(billsRes.items);
			if (paymentsRes) setCustomerPayments(paymentsRes.items);
		});
		return () => controller.abort();
	}, [createOpen, user?.id, user?.role]);

	async function handleCreateTicket(event: FormEvent<HTMLFormElement>) {
		event.preventDefault();
		if (isCreating) return;
		const trimmedSubject = subject.trim();
		const trimmedDescription = description.trim();
		if (trimmedSubject.length < 3) {
			setCreateError("Subject must be at least 3 characters.");
			return;
		}
		if (trimmedDescription.length < 5) {
			setCreateError("Description must be at least 5 characters.");
			return;
		}

		setCreateError("");
		setIsCreating(true);
		try {
			const created = await createSupportTicket({
				category,
				subject: trimmedSubject,
				description: trimmedDescription,
				billId: billId || undefined,
				paymentId: paymentId || undefined,
			});
			toastSuccess(`Support ticket ${created.ticket.ticketNumber} submitted.`);
			setCreateOpen(false);
			setSubject("");
			setDescription("");
			setBillId("");
			setPaymentId("");
			setSelectedId(created.ticket.id);
			setRefreshKey((k) => k + 1);
		} catch (err: unknown) {
			const msg = getErrorMessage(err);
			setCreateError(msg);
			toastError(msg);
		} finally {
			setIsCreating(false);
		}
	}

	async function handleAddFollowUp(event: FormEvent<HTMLFormElement>) {
		event.preventDefault();
		if (!details || isAddingNote) return;
		const trimmed = followUpNote.trim();
		if (trimmed.length < 3) {
			toastError("Follow-up note must be at least 3 characters.");
			return;
		}
		setIsAddingNote(true);
		try {
			const updated = await addSupportTicketNote(details.ticket.id, trimmed);
			setDetails(updated);
			setFollowUpNote("");
			toastSuccess("Follow-up added to ticket.");
			setRefreshKey((k) => k + 1);
		} catch (err: unknown) {
			toastError(getErrorMessage(err));
		} finally {
			setIsAddingNote(false);
		}
	}

	async function handleStatusUpdate(event: FormEvent<HTMLFormElement>) {
		event.preventDefault();
		if (!details || isUpdatingStatus) return;
		if ((nextStatus === 2 || nextStatus === 3) && resolutionNote.trim().length < 3) {
			toastError("A resolution note is required when resolving or closing a ticket.");
			return;
		}
		setIsUpdatingStatus(true);
		try {
			const updated = await updateSupportTicketStatus(details.ticket.id, {
				status: nextStatus,
				resolutionNote: resolutionNote.trim() || undefined,
			});
			setDetails(updated);
			toastSuccess(`Ticket ${updated.ticket.ticketNumber} updated to ${STATUS_LABELS[updated.ticket.status]}.`);
			setRefreshKey((k) => k + 1);
		} catch (err: unknown) {
			toastError(getErrorMessage(err));
		} finally {
			setIsUpdatingStatus(false);
		}
	}

	return (
		<section className="support-page">
			<PageHeader
				title={isAdmin ? "Support Tickets" : "Help & Support"}
				subtitle={
					isAdmin
						? "Track, assign, and resolve billing, payment, and meter support tickets."
						: "Submit billing, payment, meter, or account inquiries and track resolution progress."
				}
				actions={
					<button
						type="button"
						className="support-page__primary-btn"
						onClick={() => {
							setCreateError("");
							setCreateOpen(true);
						}}
					>
						New Support Ticket
					</button>
				}
			/>

			<div className="support-page__summary">
				<StatCard label="Open" value={summary?.openCount ?? 0} accent="orange" />
				<StatCard label="In Progress" value={summary?.inProgressCount ?? 0} accent="blue" />
				<StatCard label="Resolved" value={summary?.resolvedCount ?? 0} accent="green" />
				<StatCard label="Closed" value={summary?.closedCount ?? 0} accent="blue" />
			</div>

			<div className="support-page__toolbar">
				<div className="support-page__filters">
					<select
						aria-label="Filter by ticket status"
						value={statusFilter}
						onChange={(e) => {
							setStatusFilter(e.target.value === "" ? "" : (Number(e.target.value) as SupportTicketStatus));
							setPage(1);
						}}
					>
						<option value="">All statuses</option>
						<option value="0">Open</option>
						<option value="1">In Progress</option>
						<option value="2">Resolved</option>
						<option value="3">Closed</option>
					</select>
					<select
						aria-label="Filter by ticket category"
						value={categoryFilter}
						onChange={(e) => {
							setCategoryFilter(e.target.value === "" ? "" : (Number(e.target.value) as SupportTicketCategory));
							setPage(1);
						}}
					>
						<option value="">All categories</option>
						<option value="0">Billing</option>
						<option value="1">Payment</option>
						<option value="2">Meter</option>
						<option value="3">Account</option>
						<option value="4">Other</option>
					</select>
					<input
						type="search"
						aria-label="Search tickets"
						placeholder="Search ticket # or subject..."
						value={search}
						onChange={(e) => {
							setSearch(e.target.value);
							setPage(1);
						}}
					/>
				</div>
			</div>

			<div className="support-page__layout">
				<div>
					{isLoading ? (
						<p role="status">Loading support tickets…</p>
					) : loadError ? (
						<div role="alert">
							<p>{loadError}</p>
							<button type="button" onClick={() => setRefreshKey((k) => k + 1)}>
								Try again
							</button>
						</div>
					) : (
						<div className="data-table__wrap">
							<table className="data-table">
								<thead>
									<tr>
										<th scope="col">Ticket</th>
										<th scope="col">Category</th>
										{isAdmin && <th scope="col">Customer / Zone</th>}
										<th scope="col">Status</th>
										<th scope="col">Updated</th>
									</tr>
								</thead>
								<tbody>
									{listData?.items.length ? (
										listData.items.map((ticket) => (
											<tr
												key={ticket.id}
												className={selectedId === ticket.id ? "support-page__row-selected" : undefined}
												onClick={() => setSelectedId(ticket.id)}
												style={{ cursor: "pointer" }}
											>
												<td>
													<strong>{ticket.ticketNumber}</strong>
													<div>{ticket.subject}</div>
												</td>
												<td>{CATEGORY_LABELS[ticket.category]}</td>
												{isAdmin && (
													<td>
														<div>{ticket.userName}</div>
														<small>{ticket.zoneName ?? "Unassigned"}</small>
													</td>
												)}
												<td>
													<StatusBadge
														label={STATUS_LABELS[ticket.status]}
														tone={STATUS_TONES[ticket.status]}
													/>
												</td>
												<td>{formatDateTime(ticket.updatedAt)}</td>
											</tr>
										))
									) : (
										<tr>
											<td colSpan={isAdmin ? 5 : 4}>No support tickets found.</td>
										</tr>
									)}
								</tbody>
							</table>
						</div>
					)}

					{listData && listData.totalPages > 1 && (
						<nav className="data-table__pagination" aria-label="Ticket pagination">
							<span>
								Page {page} of {listData.totalPages}
							</span>
							<div>
								<button type="button" disabled={page <= 1} onClick={() => setPage((p) => p - 1)}>
									Previous
								</button>
								<button
									type="button"
									disabled={page >= listData.totalPages}
									onClick={() => setPage((p) => p + 1)}
								>
									Next
								</button>
							</div>
						</nav>
					)}
				</div>

				<aside className="support-page__detail-card" aria-label="Ticket details">
					{detailsLoading ? (
						<p role="status">Loading ticket details…</p>
					) : details ? (
						<>
							<div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", gap: 8 }}>
								<h2>{details.ticket.ticketNumber}</h2>
								<StatusBadge
									label={STATUS_LABELS[details.ticket.status]}
									tone={STATUS_TONES[details.ticket.status]}
								/>
							</div>
							<div className="support-page__meta">
								<strong>{details.ticket.subject}</strong>
								<span>Category: {CATEGORY_LABELS[details.ticket.category]}</span>
								<span>Opened by: {details.ticket.userName} ({details.ticket.userEmail})</span>
								{details.ticket.zoneName && <span>Zone: {details.ticket.zoneName}</span>}
								{details.ticket.billMonth && <span>Linked Bill: {formatMonth(details.ticket.billMonth)}</span>}
								{details.ticket.paymentTransactionId && (
									<span>Linked Payment: {details.ticket.paymentTransactionId}</span>
								)}
								{details.ticket.assignedToName && <span>Assigned to: {details.ticket.assignedToName}</span>}
								<span>Created: {formatDateTime(details.ticket.createdAt)}</span>
							</div>

							<p className="support-page__description">{details.ticket.description}</p>

							{details.ticket.resolutionNote && (
								<div>
									<strong>Resolution note</strong>
									<p className="support-page__description">{details.ticket.resolutionNote}</p>
								</div>
							)}

							{details.ticket.status !== 3 && (
								<form className="support-page__form" onSubmit={(e) => void handleAddFollowUp(e)}>
									<label>
										<span>Add follow-up note</span>
										<textarea
											value={followUpNote}
											onChange={(e) => setFollowUpNote(e.target.value)}
											placeholder="Add context or follow-up details..."
											minLength={3}
											maxLength={1000}
											required
										/>
									</label>
									<button type="submit" disabled={isAddingNote}>
										{isAddingNote ? "Adding note…" : "Post note"}
									</button>
								</form>
							)}

							{isAdmin && (
								<form className="support-page__form" onSubmit={(e) => void handleStatusUpdate(e)}>
									<h3>Update status</h3>
									<label>
										<span>Status</span>
										<select
											value={nextStatus}
											onChange={(e) => setNextStatus(Number(e.target.value) as SupportTicketStatus)}
										>
											<option value="0">Open</option>
											<option value="1">In Progress</option>
											<option value="2">Resolved</option>
											<option value="3">Closed</option>
										</select>
									</label>
									<label>
										<span>Resolution / Admin note</span>
										<textarea
											value={resolutionNote}
											onChange={(e) => setResolutionNote(e.target.value)}
											placeholder="Required when resolving or closing..."
											maxLength={2000}
										/>
									</label>
									<button type="submit" className="support-page__primary-btn" disabled={isUpdatingStatus}>
										{isUpdatingStatus ? "Updating…" : "Save ticket status"}
									</button>
								</form>
							)}

							<div>
								<h3>Activity history</h3>
								{details.history.length > 0 ? (
									<ul className="support-page__history">
										{details.history.map((item) => (
											<li key={item.id}>
												<strong>{item.action}</strong> by {item.actorName} ·{" "}
												<span>{formatDateTime(item.timestamp)}</span>
												<div>{item.details}</div>
											</li>
										))}
									</ul>
								) : (
									<p>No history recorded yet.</p>
								)}
							</div>
						</>
					) : (
						<p>Select a support ticket to view details and status history.</p>
					)}
				</aside>
			</div>

			<Modal
				isOpen={createOpen}
				onClose={() => !isCreating && setCreateOpen(false)}
				title="New Support Ticket"
			>
				<form className="support-page__form" onSubmit={(e) => void handleCreateTicket(e)}>
					<label>
						<span>Category</span>
						<select
							value={category}
							onChange={(e) => setCategory(Number(e.target.value) as SupportTicketCategory)}
						>
							<option value="0">Billing issue</option>
							<option value="1">Payment / receipt issue</option>
							<option value="2">Meter / reading issue</option>
							<option value="3">Account issue</option>
							<option value="4">Other</option>
						</select>
					</label>
					<label>
						<span>Subject</span>
						<input
							type="text"
							required
							minLength={3}
							maxLength={200}
							value={subject}
							onChange={(e) => setSubject(e.target.value)}
							placeholder="Short summary of the issue"
						/>
					</label>
					{user?.role === "EndUser" && (
						<>
							<label>
								<span>Related bill (optional)</span>
								<select value={billId} onChange={(e) => setBillId(e.target.value)}>
									<option value="">None</option>
									{customerBills.map((bill) => (
										<option key={bill.id} value={bill.id}>
											{formatMonth(bill.billingMonth)} · ₹{bill.amount.toFixed(2)}
										</option>
									))}
								</select>
							</label>
							<label>
								<span>Related payment (optional)</span>
								<select value={paymentId} onChange={(e) => setPaymentId(e.target.value)}>
									<option value="">None</option>
									{customerPayments.map((payment) => (
										<option key={payment.id} value={payment.id}>
											{payment.transactionId} · ₹{payment.amount.toFixed(2)}
										</option>
									))}
								</select>
							</label>
						</>
					)}
					<label>
						<span>Description</span>
						<textarea
							required
							minLength={5}
							maxLength={4000}
							value={description}
							onChange={(e) => setDescription(e.target.value)}
							placeholder="Describe what happened, including error messages or deducted amounts..."
						/>
					</label>
					{createError && <p role="alert" className="profile-error">{createError}</p>}
					<div className="modal__footer">
						<button type="button" onClick={() => setCreateOpen(false)} disabled={isCreating}>
							Cancel
						</button>
						<button type="submit" className="support-page__primary-btn" disabled={isCreating}>
							{isCreating ? "Submitting…" : "Submit ticket"}
						</button>
					</div>
				</form>
			</Modal>
		</section>
	);
}

