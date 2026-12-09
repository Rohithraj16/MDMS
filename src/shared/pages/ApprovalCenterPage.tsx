import { useEffect, useState } from "react";
import { useAuth } from "../../context";
import { useToast } from "../../components/common/ToastContext";
import { getErrorMessage } from "../../services/http";
import { formatDateTime } from "../../services/clientPolicy";
import PageHeader from "../components/PageHeader";
import StatCard from "../components/StatCard";
import StatusBadge, { type StatusBadgeTone } from "../components/StatusBadge";
import Tabs from "../components/Tabs";
import Modal from "./Modal";
import {
approveProfileRequest,
getApprovals,
getApprovalSummary,
rejectProfileRequest,
type ApprovalSummaryDto,
} from "../services/approvalsApi";
import type { ProfileChangeRequestDto, ProfileChangeStatus } from "../../types/auth";
import type { PagedResultDto } from "../../features/zone/types/common";
import "./ApprovalCenterPage.css";
import "../components/DataTable.css";

const PAGE_SIZE = 10;

const statusLabel: Record<ProfileChangeStatus, string> = {
0: "Pending",
1: "Approved",
2: "Rejected",
};

const statusTone: Record<ProfileChangeStatus, StatusBadgeTone> = {
0: "warning",
1: "success",
2: "danger",
};

const roleLabel: Record<0 | 1 | 2, string> = {
0: "End User",
1: "Zone Admin",
2: "Enterprise Admin",
};

type ApprovalTab = "pending" | "history" | "all";

export default function ApprovalCenterPage() {
const { user } = useAuth();
const { success: toastSuccess, error: toastError } = useToast();
const [tab, setTab] = useState<ApprovalTab>("pending");
const [search, setSearch] = useState("");
const [page, setPage] = useState(1);
const [refreshKey, setRefreshKey] = useState(0);
const [summary, setSummary] = useState<ApprovalSummaryDto | null>(null);
const [resultState, setResultState] = useState<{
key: string;
data?: PagedResultDto<ProfileChangeRequestDto>;
error?: string;
}>({ key: "" });

const [activeModal, setActiveModal] = useState<{
type: "approve" | "reject";
request: ProfileChangeRequestDto;
} | null>(null);
const [decisionNote, setDecisionNote] = useState("");
const [modalError, setModalError] = useState("");
const [isSubmitting, setIsSubmitting] = useState(false);

const statusFilter: ProfileChangeStatus | undefined =
tab === "pending" ? 0 : undefined;
const historyOnly = tab === "history" ? true : undefined;
const requestKey = JSON.stringify([tab, search.trim(), page, refreshKey]);
const isCurrent = resultState.key === requestKey;
const isLoading = !isCurrent;
const loadError = isCurrent ? (resultState.error ?? "") : "";
const rawData = isCurrent ? resultState.data : undefined;
const visibleItems = rawData?.items ?? [];

useEffect(() => {
const controller = new AbortController();
getApprovalSummary(undefined, controller.signal)
.then((data) => {
if (!controller.signal.aborted) setSummary(data);
})
.catch(() => undefined);

getApprovals(
{
status: statusFilter,
historyOnly,
search: search.trim() || undefined,
page,
pageSize: PAGE_SIZE,
},
controller.signal,
)
.then((data) => {
if (!controller.signal.aborted) setResultState({ key: requestKey, data });
})
.catch((err: unknown) => {
if (!controller.signal.aborted) {
setResultState({ key: requestKey, error: getErrorMessage(err) });
}
});

return () => controller.abort();
}, [historyOnly, page, requestKey, search, statusFilter, refreshKey]);

function openDecision(type: "approve" | "reject", request: ProfileChangeRequestDto) {
setActiveModal({ type, request });
setDecisionNote("");
setModalError("");
}

async function handleDecisionSubmit(event: React.FormEvent<HTMLFormElement>) {
event.preventDefault();
if (!activeModal || isSubmitting) return;

if (activeModal.type === "reject" && decisionNote.trim().length < 3) {
setModalError("Please provide a rejection reason (at least 3 characters).");
return;
}

setIsSubmitting(true);
setModalError("");
try {
if (activeModal.type === "approve") {
await approveProfileRequest(activeModal.request.id, decisionNote);
toastSuccess(`Approved profile update for ${activeModal.request.requesterName}.`);
} else {
await rejectProfileRequest(activeModal.request.id, decisionNote);
toastSuccess(`Rejected profile update for ${activeModal.request.requesterName}.`);
}
setActiveModal(null);
setRefreshKey((k) => k + 1);
} catch (err: unknown) {
const msg = getErrorMessage(err);
setModalError(msg);
toastError(msg);
} finally {
setIsSubmitting(false);
}
}

const isZoneAdmin = user?.role === "ZoneAdmin";

return (
<section className="approval-center">
<PageHeader
title={isZoneAdmin ? "Zone Profile Approvals" : "Approval Center"}
subtitle={
isZoneAdmin
? "Review End User profile change requests within your zone."
: "Review, approve, or reject user and zone admin profile change requests."
}
/>

<div className="approval-center__summary">
<StatCard label="Pending Requests" value={summary?.pendingCount ?? 0} accent="orange" />
<StatCard label="Approved Requests" value={summary?.approvedCount ?? 0} accent="green" />
<StatCard label="Rejected Requests" value={summary?.rejectedCount ?? 0} accent="red" />
</div>

<div className="approval-center__filters">
<Tabs
ariaLabel="Approval filter tabs"
items={[
{ value: "pending", label: `Pending (${summary?.pendingCount ?? 0})` },
{ value: "history", label: "History" },
{ value: "all", label: "All requests" },
]}
value={tab}
onChange={(next) => {
setTab(next);
setPage(1);
}}
/>
<input
type="search"
className="approval-center__search"
aria-label="Search approval requests"
placeholder="Search by name or email..."
value={search}
onChange={(e) => {
setSearch(e.target.value);
setPage(1);
}}
/>
</div>

{isLoading ? (
<p role="status">Loading profile requests…</p>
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
<th scope="col">Requester</th>
<th scope="col">Zone</th>
<th scope="col">Current → Requested</th>
<th scope="col" className="nowrap">Submitted</th>
<th scope="col" className="nowrap">Status</th>
<th scope="col" className="nowrap">Review / Decision</th>
<th scope="col" className="actions-col">Actions</th>
</tr>
</thead>
<tbody>
{visibleItems.length > 0 ? (
visibleItems.map((item) => (
<tr key={item.id}>
<td>
<strong>{item.requesterName}</strong>
<div>{roleLabel[item.requesterRole]}</div>
</td>
<td>{item.zoneName ?? "Enterprise"}</td>
<td>
<div className="approval-center__diff">
<div className="approval-center__diff-row">
<span>Name:</span>
{item.currentName !== item.requestedName ? (
<>
<span className="approval-center__diff-old">{item.currentName}</span>
<span>→</span>
<span className="approval-center__diff-new">{item.requestedName}</span>
</>
) : (
<span>{item.currentName}</span>
)}
</div>
<div className="approval-center__diff-row">
<span>Email:</span>
{item.currentEmail !== item.requestedEmail ? (
<>
<span className="approval-center__diff-old">{item.currentEmail}</span>
<span>→</span>
<span className="approval-center__diff-new">{item.requestedEmail}</span>
</>
) : (
<span>{item.currentEmail}</span>
)}
</div>
<div className="approval-center__diff-row">
<span>Phone:</span>
{item.currentPhone !== item.requestedPhone ? (
<>
<span className="approval-center__diff-old">{item.currentPhone}</span>
<span>→</span>
<span className="approval-center__diff-new">{item.requestedPhone}</span>
</>
) : (
<span>{item.currentPhone}</span>
)}
</div>
{item.reason && <small>Reason: {item.reason}</small>}
</div>
</td>
<td className="nowrap">{formatDateTime(item.createdAt)}</td>
<td className="nowrap">
<StatusBadge
label={statusLabel[item.status]}
tone={statusTone[item.status]}
/>
</td>
<td>
{item.reviewedAt ? (
<div>
<div>{item.reviewedByName ?? "Admin"}</div>
<small>{formatDateTime(item.reviewedAt)}</small>
{item.reviewerNote && <div><small>Note: {item.reviewerNote}</small></div>}
</div>
) : (
"—"
)}
</td>
<td className="actions-col">
{item.status === 0 ? (
<div className="approval-center__actions">
<button
type="button"
className="approval-center__btn approval-center__btn--approve"
onClick={() => openDecision("approve", item)}
>
Approve
</button>
<button
type="button"
className="approval-center__btn approval-center__btn--reject"
onClick={() => openDecision("reject", item)}
>
Reject
</button>
</div>
) : (
<span>Reviewed</span>
)}
</td>
</tr>
))
) : (
<tr>
<td colSpan={7}>No profile change requests found.</td>
</tr>
)}
</tbody>
</table>
</div>
)}

{rawData && rawData.totalPages > 1 && (
<nav className="data-table__pagination" aria-label="Approval pagination">
<span>
Page {page} of {rawData.totalPages} ({rawData.totalCount} total)
</span>
<div>
<button type="button" disabled={page <= 1} onClick={() => setPage((p) => p - 1)}>
Previous
</button>
<button
type="button"
disabled={page >= rawData.totalPages}
onClick={() => setPage((p) => p + 1)}
>
Next
</button>
</div>
</nav>
)}

<Modal
isOpen={Boolean(activeModal)}
onClose={() => !isSubmitting && setActiveModal(null)}
title={activeModal?.type === "approve" ? "Approve Profile Change" : "Reject Profile Change"}
>
{activeModal && (
<form className="approval-center__modal-form" onSubmit={(e) => void handleDecisionSubmit(e)}>
<p>
{activeModal.type === "approve"
? `Apply requested profile updates for ${activeModal.request.requesterName}?`
: `Reject profile update request from ${activeModal.request.requesterName}?`}
</p>
<label>
<span>
{activeModal.type === "reject" ? "Rejection reason (required)" : "Reviewer note (optional)"}
</span>
<textarea
value={decisionNote}
onChange={(e) => setDecisionNote(e.target.value)}
required={activeModal.type === "reject"}
minLength={activeModal.type === "reject" ? 3 : 0}
maxLength={500}
placeholder={
activeModal.type === "reject"
? "Explain why this request is rejected..."
: "Optional approval note..."
}
/>
</label>
{modalError && <p role="alert" className="profile-error">{modalError}</p>}
<div className="modal__footer">
<button type="button" onClick={() => setActiveModal(null)} disabled={isSubmitting}>
Cancel
</button>
<button
type="submit"
disabled={isSubmitting}
className={
activeModal.type === "reject"
? "confirm-dialog__danger"
: "approval-center__btn approval-center__btn--approve"
}
>
{isSubmitting
? "Saving…"
: activeModal.type === "approve"
? "Confirm Approve"
: "Confirm Reject"}
</button>
</div>
</form>
)}
</Modal>
</section>
);
}

