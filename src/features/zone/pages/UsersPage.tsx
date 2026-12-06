import { useEffect, useRef, useState } from "react";
import { Link } from "react-router-dom";
import { ConfirmDialog } from "../../../components/common";
import { useToast } from "../../../components/common/ToastContext";
import { getErrorMessage } from "../../../services/http";
import CsvImportModal, { type CsvImportPreviewView } from "../../../shared/components/CsvImportModal";
import "../../../shared/components/DataTable.css";
import PageHeader from "../../../shared/components/PageHeader";
import StatusBadge, { type StatusBadgeTone } from "../../../shared/components/StatusBadge";
import { useActiveZoneId } from "../hooks/useActiveZoneId";
import {
	bulkDeactivateUsers,
	confirmCustomerImport,
	getCustomerDetails,
	getCustomers,
	previewCustomerImport,
	type BulkDeactivateUsersResponse,
	type CustomerImportPreviewResponse,
} from "../services/zoneApi";
import type { MeterStatus } from "../types/Meter";
import type { PagedResultDto } from "../types/common";
import type { CustomerDetailsDto, CustomerListItemDto } from "../types/Zone";
import "./UsersPage.css";

const PAGE_SIZE = 20;

const meterStatusLabel: Record<MeterStatus, string> = {
	0: "Active",
	1: "Inactive",
	2: "Faulty",
	3: "Retired",
};

const meterStatusTone: Record<MeterStatus, StatusBadgeTone> = {
	0: "active",
	1: "inactive",
	2: "danger",
	3: "neutral",
};

function formatLastUpdated(value: string | null): string {
	return value ? new Date(value).toLocaleString("en-IN") : "—";
}

function CustomerDetailsDialog({
	customerId,
	zoneId,
	onClose,
}: {
	customerId: string;
	zoneId: string;
	onClose: () => void;
}) {
	const [result, setResult] = useState<{
		id: string;
		data?: CustomerDetailsDto;
		error?: string;
	} | null>(null);
	const customer = result?.id === customerId ? (result.data ?? null) : null;
	const error = result?.id === customerId ? (result.error ?? null) : null;
	const isLoading = result?.id !== customerId;
	const visibleMeters = customer?.meters.filter((meter) => meter.zoneId === zoneId) ?? [];

	useEffect(() => {
		const controller = new AbortController();
		getCustomerDetails(customerId, controller.signal)
			.then((data) => {
				if (!controller.signal.aborted) {
					setResult({ id: customerId, data });
				}
			})
			.catch((requestError: unknown) => {
				if (!controller.signal.aborted) {
					setResult({ id: customerId, error: getErrorMessage(requestError) });
				}
			});
		return () => controller.abort();
	}, [customerId]);

	return (
		<div className="zone-users__dialog-backdrop" role="presentation" onClick={onClose}>
			<div
				className="zone-users__dialog"
				role="dialog"
				aria-modal="true"
				aria-labelledby="customer-details-title"
				onClick={(event) => event.stopPropagation()}
			>
				<div className="zone-users__dialog-header">
					<div>
						<h2 id="customer-details-title">
							{customer ? customer.name : "Customer details"}
						</h2>
						{customer && <p>{customer.email}</p>}
					</div>
					<button
						type="button"
						className="zone-users__close-button"
						onClick={onClose}
						aria-label="Close"
					>
						×
					</button>
				</div>

				{isLoading ? (
					<p className="zone-users__message" role="status">Loading customer details…</p>
				) : error ? (
					<p className="zone-users__error" role="alert">{error}</p>
				) : customer ? (
					<>
						<dl className="zone-users__meta">
							<div><dt>Phone</dt><dd>{customer.phone || "—"}</dd></div>
							<div><dt>Zone</dt><dd>{customer.zoneName ?? "—"}</dd></div>
							<div><dt>Status</dt><dd>{customer.status === 0 ? "Active" : "Inactive"}</dd></div>
						</dl>
						<h3>Registered meters</h3>
						{visibleMeters.length ? (
							<div className="zone-users__table-wrap">
								<table className="data-table">
									<thead>
										<tr>
											<th>Meter Number</th>
											<th>Status</th>
											<th>Reading (kWh)</th>
											<th>Last Updated</th>
										</tr>
									</thead>
									<tbody>
										{visibleMeters.map((meter) => (
											<tr key={meter.id}>
												<td>
													<Link to={`/zone/meters/${encodeURIComponent(meter.id)}`}>
														{meter.meterNumber}
													</Link>
												</td>
												<td>
													<StatusBadge
														label={meterStatusLabel[meter.status]}
														tone={meterStatusTone[meter.status]}
													/>
												</td>
												<td>{meter.lastReading.toLocaleString("en-IN")}</td>
												<td>{formatLastUpdated(meter.lastReadingAt)}</td>
											</tr>
										))}
									</tbody>
								</table>
							</div>
						) : (
							<p>No meters registered in this zone.</p>
						)}
					</>
				) : null}
			</div>
		</div>
	);
}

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
	const [selectedCustomerId, setSelectedCustomerId] = useState<string | null>(null);
	const [selectedIds, setSelectedIds] = useState<Set<string>>(() => new Set());
	const [isImportOpen, setIsImportOpen] = useState(false);
	const [isConfirmBulkOpen, setIsConfirmBulkOpen] = useState(false);
	const [isBulkSaving, setIsBulkSaving] = useState(false);
	const [bulkSummary, setBulkSummary] = useState<BulkDeactivateUsersResponse | null>(null);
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

	async function handleBulkDeactivate() {
		if (selectedIds.size === 0) return;
		setIsBulkSaving(true);
		try {
			const res = await bulkDeactivateUsers(Array.from(selectedIds));
			setBulkSummary(res);
			setSelectedIds(new Set());
			setIsConfirmBulkOpen(false);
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
							disabled={selectedIds.size === 0 || isBulkSaving}
							onClick={() => setIsConfirmBulkOpen(true)}
						>
							Deactivate Selected ({selectedIds.size})
						</button>
					</div>
				}
			/>

			{bulkSummary && (
				<div className="zone-users__message" role="status">
					<strong>Bulk Deactivation Result:</strong> {bulkSummary.deactivatedCount} deactivated,{" "}
					{bulkSummary.alreadyDeactivatedCount} already inactive, {bulkSummary.failedCount} failed.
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
									<th scope="col">Details</th>
								</tr>
							</thead>
							<tbody>
								{visibleCustomers.length ? (
									visibleCustomers.map((customer) => {
										const canSelect = customer.status === 0;
										return (
											<tr key={customer.id}>
												<td>
													<input
														type="checkbox"
														aria-label={`Select ${customer.name}`}
														disabled={!canSelect}
														checked={canSelect && selectedIds.has(customer.id)}
														onChange={() => canSelect && toggleSelect(customer.id)}
													/>
												</td>
												<td>{customer.name}</td>
												<td>{customer.email}</td>
												<td>{customer.phone || "—"}</td>
												<td>{customer.meterCount}</td>
												<td>
													<StatusBadge
														label={customer.status === 0 ? "Active" : "Inactive"}
														tone={customer.status === 0 ? "active" : "inactive"}
													/>
												</td>
												<td>
													<button
														className="zone-users__details-button"
														type="button"
														onClick={() => setSelectedCustomerId(customer.id)}
													>
														View details
													</button>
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

			{selectedCustomerId !== null && zoneId && (
				<CustomerDetailsDialog
					customerId={selectedCustomerId}
					zoneId={zoneId}
					onClose={() => setSelectedCustomerId(null)}
				/>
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

			<ConfirmDialog
				isOpen={isConfirmBulkOpen}
				title="Deactivate selected customers?"
				message={`You are about to deactivate ${selectedIds.size} selected account(s). Deactivated users will no longer be able to log in.`}
				confirmText="Deactivate"
				loadingText="Deactivating…"
				loading={isBulkSaving}
				onCancel={() => setIsConfirmBulkOpen(false)}
				onConfirm={() => void handleBulkDeactivate()}
			/>
		</section>
	);
}
