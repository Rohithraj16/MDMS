import { useEffect, useRef, useState } from "react";
import { Link } from "react-router-dom";
import { ConfirmDialog } from "../../../components/common";
import { useToast } from "../../../components/common/ToastContext";
import { getErrorMessage } from "../../../services/http";
import { createManagedUser, resendUserInvite } from "../../../services/userManagement";
import CsvImportModal, { type CsvImportPreviewView } from "../../../shared/components/CsvImportModal";
import UserInviteDialog from "../../../shared/components/UserInviteDialog";
import "../../../shared/components/DataTable.css";
import PageHeader from "../../../shared/components/PageHeader";
import StatusBadge from "../../../shared/components/StatusBadge";
import { useActiveZoneId } from "../hooks/useActiveZoneId";
import {
	bulkActivateUsers,
	bulkDeactivateUsers,
	confirmCustomerImport,
	getCustomers,
	previewCustomerImport,
	updateUserStatus,
	type BulkDeactivateUsersResponse,
	type CustomerImportPreviewResponse,
} from "../services/zoneApi";
import type { PagedResultDto } from "../types/common";
import type { CustomerListItemDto } from "../types/Zone";
import "./UsersPage.css";

const PAGE_SIZE = 20;

export default function UsersPage() {
	const { error: toastError, success: toastSuccess } = useToast();
	const zoneId = useActiveZoneId();
	const [page, setPage] = useState(1);
	const [refreshKey, setRefreshKey] = useState(0);
	const [customersResult, setCustomersResult] = useState<{
		key: string;
		data?: PagedResultDto<CustomerListItemDto>;
		error?: string;
	}>({ key: "" });
	const [selectedIds, setSelectedIds] = useState<Set<string>>(() => new Set());
	const [isImportOpen, setIsImportOpen] = useState(false);
	const [isInviteOpen, setIsInviteOpen] = useState(false);
	const [invitePendingId, setInvitePendingId] = useState<string | null>(null);
	const [bulkAction, setBulkAction] = useState<"Active" | "Inactive" | null>(null);
	const [singleTarget, setSingleTarget] = useState<{
		customer: CustomerListItemDto;
		targetStatus: "Active" | "Inactive";
	} | null>(null);
	const [isUpdatingStatus, setIsUpdatingStatus] = useState(false);
	const [bulkSummary, setBulkSummary] = useState<{
		action: "Active" | "Inactive";
		result: BulkDeactivateUsersResponse;
	} | null>(null);
	const lastPreviewRef = useRef<CustomerImportPreviewResponse | null>(null);

	const requestKey = `${zoneId ?? ""}:${page}:${refreshKey}`;
	const isCurrentRequest = customersResult.key === requestKey;
	const result = isCurrentRequest ? customersResult.data : undefined;
	const isLoading = Boolean(zoneId) && !isCurrentRequest;
	const visibleCustomers = result?.items.filter((customer) => customer.zoneId === zoneId) ?? [];
	const error = zoneId
		? isCurrentRequest
			? (customersResult.error ?? null)
			: null
		: "A signed-in zone-admin account is required to load customers.";

	useEffect(() => {
		if (!zoneId) return;
		const controller = new AbortController();
		getCustomers(zoneId, page, PAGE_SIZE, controller.signal)
			.then((data) => {
				if (!controller.signal.aborted) {
					setCustomersResult({ key: requestKey, data });
				}
			})
			.catch((requestError: unknown) => {
				if (!controller.signal.aborted) {
					setCustomersResult({
						key: requestKey,
						error: getErrorMessage(requestError),
					});
				}
			});
		return () => controller.abort();
	}, [page, requestKey, zoneId]);

	function toggleSelect(id: string) {
		setSelectedIds((prev) => {
			const next = new Set(prev);
			if (next.has(id)) next.delete(id);
			else next.add(id);
			return next;
		});
	}

	async function handleSingleStatusChange() {
		if (!singleTarget || isUpdatingStatus) return;
		setIsUpdatingStatus(true);
		try {
			const updated = await updateUserStatus(singleTarget.customer.id, singleTarget.targetStatus);
			setSelectedIds((prev) => {
				if (!prev.has(updated.id)) return prev;
				const next = new Set(prev);
				next.delete(updated.id);
				return next;
			});
			setSingleTarget(null);
			setRefreshKey((k) => k + 1);
			toastSuccess(
				`Customer "${updated.name}" marked as ${singleTarget.targetStatus === "Active" ? "Active" : "Inactive"}.`,
			);
		} catch (err: unknown) {
			toastError(getErrorMessage(err));
		} finally {
			setIsUpdatingStatus(false);
		}
	}

	async function handleBulkStatusChange() {
		if (selectedIds.size === 0 || !bulkAction || isUpdatingStatus) return;
		setIsUpdatingStatus(true);
		try {
			const ids = Array.from(selectedIds);
			const res =
				bulkAction === "Active"
					? await bulkActivateUsers(ids)
					: await bulkDeactivateUsers(ids);
			setBulkSummary({ action: bulkAction, result: res });
			setSelectedIds(new Set());
			setBulkAction(null);
			setRefreshKey((k) => k + 1);
			const verb = bulkAction === "Active" ? "Activated" : "Deactivated";
			const unchangedLabel = bulkAction === "Active" ? "already active" : "already inactive";
			if (res.deactivatedCount === 0 && res.failedCount > 0) {
				const firstFailure = res.results.find(
					(item) => !item.succeeded && item.outcome !== "AlreadyActive" && item.outcome !== "AlreadyDeactivated",
				);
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
	}

	async function handleCreateUser(request: Parameters<typeof createManagedUser>[0]) {
		try {
			const created = await createManagedUser(request);
			setIsInviteOpen(false);
			setPage(1);
			setRefreshKey((key) => key + 1);
			toastSuccess(`Invitation sent to ${created.email}.`);
		} catch (error) {
			toastError(getErrorMessage(error));
			throw error;
		}
	}

	async function handleResendInvite(userId: string) {
		setInvitePendingId(userId);
		try {
			await resendUserInvite(userId);
			toastSuccess("Invitation email sent.");
			setRefreshKey((key) => key + 1);
		} catch (error) {
			toastError(getErrorMessage(error));
		} finally {
			setInvitePendingId(null);
		}
	}

	async function handlePreviewImport(file: File): Promise<CsvImportPreviewView> {
		const preview = await previewCustomerImport(file);
		lastPreviewRef.current = preview;
		return {
			isValid: preview.isValid,
			policy: preview.policy,
			totalRows: preview.totalRows,
			validCount: preview.validCount,
			errorCount: preview.errorCount,
			fileErrors: preview.fileErrors,
			rows: preview.rows.map((r) => ({
				rowNumber: r.rowNumber,
				summary: `${r.name} <${r.email}> (${r.resolvedZoneName ?? "Unresolved"})`,
				errors: r.errors,
				isValid: r.isValid,
			})),
		};
	}

	async function handleConfirmImport() {
		if (!lastPreviewRef.current) {
			return { succeeded: false, importedCount: 0, errors: ["Preview is missing."] };
		}
		return confirmCustomerImport(lastPreviewRef.current);
	}

	return (
		<section className="zone-users">
			<PageHeader
				title="Zone User Management"
				subtitle="Customer accounts and their registered meter information."
				actions={
					<div style={{ display: "flex", gap: "8px", flexWrap: "wrap" }}>
						<button type="button" className="zone-users__details-button" disabled={!zoneId}
							onClick={() => setIsInviteOpen(true)}>Add user</button>
						<button
							type="button"
							className="zone-users__details-button"
							disabled={!zoneId}
							onClick={() => setIsImportOpen(true)}
						>
							Import Customers CSV
						</button>
						<button
							type="button"
							className="zone-users__details-button"
							disabled={selectedIds.size === 0 || isUpdatingStatus}
							onClick={() => setBulkAction("Active")}
						>
							Activate Selected ({selectedIds.size})
						</button>
						<button
							type="button"
							className="zone-users__details-button"
							disabled={selectedIds.size === 0 || isUpdatingStatus}
							onClick={() => setBulkAction("Inactive")}
						>
							Deactivate Selected ({selectedIds.size})
						</button>
					</div>
				}
			/>

			{bulkSummary && (
				<div className="zone-users__message" role="status">
					<strong>
						{bulkSummary.action === "Active" ? "Bulk Activation Result:" : "Bulk Deactivation Result:"}
					</strong>{" "}
					{bulkSummary.result.deactivatedCount}{" "}
					{bulkSummary.action === "Active" ? "activated" : "deactivated"},{" "}
					{bulkSummary.result.alreadyDeactivatedCount}{" "}
					{bulkSummary.action === "Active" ? "already active" : "already inactive"},{" "}
					{bulkSummary.result.failedCount} failed.
				</div>
			)}

			{isLoading ? (
				<p className="zone-users__message" role="status">Loading customers…</p>
			) : error ? (
				<div className="zone-users__error" role="alert">
					<span>{error}</span>
					{zoneId && (
						<button type="button" onClick={() => setRefreshKey((value) => value + 1)}>
							Try again
						</button>
					)}
				</div>
			) : (
				<>
					<div className="zone-users__table-wrap">
						<table className="data-table">
							<thead>
								<tr>
									<th scope="col">Select</th>
									<th scope="col">Customer</th>
									<th scope="col">Email</th>
									<th scope="col">Phone</th>
									<th scope="col">Meters</th>
									<th scope="col">Status</th>
									<th scope="col">Actions</th>
								</tr>
							</thead>
							<tbody>
								{visibleCustomers.length ? (
									visibleCustomers.map((customer) => {
										const nextStatus: "Active" | "Inactive" =
											customer.status === 0 ? "Inactive" : "Active";
										return (
											<tr key={customer.id}>
												<td>
													<input
														type="checkbox"
														aria-label={`Select ${customer.name}`}
														disabled={isUpdatingStatus}
														checked={selectedIds.has(customer.id)}
														onChange={() => toggleSelect(customer.id)}
													/>
												</td>
												<td>{customer.name}</td>
												<td>{customer.email}</td>
												<td>{customer.phone || "—"}</td>
												<td>{customer.meterCount}</td>
												<td>
													<StatusBadge
														label={customer.invitePending ? "Invite pending" : customer.status === 0 ? "Active" : "Inactive"}
														tone={customer.invitePending ? "warning" : customer.status === 0 ? "active" : "inactive"}
													/>
												</td>
												<td>
													<div className="zone-users__actions">
														{customer.invitePending && <button type="button" className="zone-users__details-button"
															disabled={invitePendingId === customer.id}
															onClick={() => void handleResendInvite(customer.id)}>
															{invitePendingId === customer.id ? "Sending..." : "Resend invite"}
														</button>}
														<Link
															className="zone-users__details-button"
															to={`/zone/users/${encodeURIComponent(customer.id)}`}
														>
															View details
														</Link>
														<button
															type="button"
															className="zone-users__details-button"
															disabled={isUpdatingStatus}
															onClick={() =>
																setSingleTarget({ customer, targetStatus: nextStatus })
															}
														>
															{customer.status === 0 ? "Deactivate" : "Activate"}
														</button>
													</div>
												</td>
											</tr>
										);
									})
								) : (
									<tr><td colSpan={7}>No customers found for this zone.</td></tr>
								)}
							</tbody>
						</table>
					</div>
					{result && result.totalPages > 1 && (
						<nav className="data-table__pagination" aria-label="Customer pagination">
							<span>
								Showing {(page - 1) * PAGE_SIZE + 1}-
								{Math.min(page * PAGE_SIZE, result.totalCount)} of {result.totalCount}
							</span>
							<button
								type="button"
								onClick={() => setPage((current) => current - 1)}
								disabled={page <= 1 || isLoading}
							>
								Previous
							</button>
							<span>Page {page} of {result.totalPages}</span>
							<button
								type="button"
								onClick={() => setPage((current) => current + 1)}
								disabled={page >= result.totalPages || isLoading}
							>
								Next
							</button>
						</nav>
					)}
				</>
			)}

			<CsvImportModal
				isOpen={isImportOpen}
				title="Import Customers from CSV"
				description="Upload a CSV file to validate and preview customer accounts for your zone before importing."
				requiredColumnsHint="Required columns: Name, Email, Phone. Optional: ZoneName (must match your assigned zone)."
				onClose={() => setIsImportOpen(false)}
				onPreview={handlePreviewImport}
				onConfirm={handleConfirmImport}
				onImported={() => setRefreshKey((current) => current + 1)}
			/>

			{isInviteOpen && zoneId && <UserInviteDialog roles={["EndUser"]} zones={[]}
				fixedZoneId={zoneId} onClose={() => setIsInviteOpen(false)} onSubmit={handleCreateUser} />}

			<ConfirmDialog
				isOpen={Boolean(singleTarget)}
				title={
					singleTarget?.targetStatus === "Active"
						? `Activate "${singleTarget.customer.name}"?`
						: `Deactivate "${singleTarget?.customer.name}"?`
				}
				message={
					singleTarget?.targetStatus === "Active"
						? `Activating ${singleTarget.customer.email} restores their ability to sign in to MDMS.`
						: `Deactivating ${singleTarget?.customer.email} prevents them from signing in to MDMS.`
				}
				confirmText={singleTarget?.targetStatus === "Active" ? "Activate" : "Deactivate"}
				loadingText={singleTarget?.targetStatus === "Active" ? "Activating…" : "Deactivating…"}
				loading={isUpdatingStatus}
				onCancel={() => {
					if (!isUpdatingStatus) setSingleTarget(null);
				}}
				onConfirm={() => void handleSingleStatusChange()}
			/>

			<ConfirmDialog
				isOpen={bulkAction !== null}
				title={bulkAction === "Active" ? "Activate selected customers?" : "Deactivate selected customers?"}
				message={
					bulkAction === "Active"
						? `You are about to activate ${selectedIds.size} selected account(s).`
						: `You are about to deactivate ${selectedIds.size} selected account(s). Deactivated users will no longer be able to log in.`
				}
				confirmText={bulkAction === "Active" ? "Activate" : "Deactivate"}
				loadingText={bulkAction === "Active" ? "Activating…" : "Deactivating…"}
				loading={isUpdatingStatus}
				onCancel={() => {
					if (!isUpdatingStatus) setBulkAction(null);
				}}
				onConfirm={() => void handleBulkStatusChange()}
			/>
		</section>
	);
}
