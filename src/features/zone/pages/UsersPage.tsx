import { useEffect, useRef, useState } from "react";
import { Link } from "react-router-dom";
import { ConfirmDialog } from "../../../components/common";
import { useToast } from "../../../components/common/ToastContext";
import { getErrorMessage } from "../../../services/http";
import CsvImportModal, { type CsvImportPreviewView } from "../../../shared/components/CsvImportModal";
import DataTable, {
	type DataTableColumn,
} from "../../../shared/components/DataTable";
import PageHeader from "../../../shared/components/PageHeader";
import StatusBadge, {
	type StatusBadgeTone,
} from "../../../shared/components/StatusBadge";
import type { MeterStatus } from "../types/Meter";
import {
	bulkDeactivateUsers,
	confirmCustomerImport,
	getCustomerDetails,
	getCustomers,
	previewCustomerImport,
	type BulkDeactivateUsersResponse,
	type CustomerDetails,
	type CustomerImportPreviewResponse,
	type CustomerMeter,
	type ZoneCustomer,
} from "../services/zoneApi";
import "./UsersPage.css";

const customerMeterColumns: DataTableColumn<CustomerMeter>[] = [
	{
		key: "meterNumber",
		header: "Meter Number",
		render: (meter) => (
			<Link to={`/zone/meters/${encodeURIComponent(meter.id)}`}>{meter.meterNumber}</Link>
		),
	},
	{
		key: "status",
		header: "Status",
		render: (meter) => (
			<StatusBadge label={meter.status} tone={statusTones[meter.status]} />
		),
	},
	{ key: "readingKwh", header: "Reading (kWh)" },
	{ key: "lastUpdated", header: "Last Updated" },
];

const statusTones: Record<MeterStatus, StatusBadgeTone> = {
	Active: "active",
	Inactive: "inactive",
	Maintenance: "maintenance",
};

function CustomerDetailsDialog({
	customerId,
	onClose,
}: {
	customerId: string;
	onClose: () => void;
}) {
	const [result, setResult] = useState<{
		id: string;
		data?: CustomerDetails;
		error?: string;
	} | null>(null);
	const customer = result?.id === customerId ? (result.data ?? null) : null;
	const error = result?.id === customerId ? (result.error ?? null) : null;
	const isLoading = result?.id !== customerId;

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
					setResult({
						id: customerId,
						error: getErrorMessage(requestError),
					});
				}
			});

		return () => controller.abort();
	}, [customerId]);

	return (
		<div
			className="zone-users__backdrop"
			onMouseDown={(event) => {
				if (event.target === event.currentTarget) {
					onClose();
				}
			}}
		>
			<section
				className="zone-users__dialog"
				role="dialog"
				aria-modal="true"
				aria-labelledby="customer-details-title"
			>
				<div className="zone-users__dialog-header">
					<div>
						<h2 id="customer-details-title">
							{customer ? customer.name : "Customer details"}
						</h2>
						{customer && <p>{customer.email} · {customer.zoneName ?? "—"}</p>}
					</div>
					<button
						className="zone-users__close-button"
						type="button"
						onClick={onClose}
						aria-label="Close customer details"
					>
						×
					</button>
				</div>
				{isLoading ? (
					<p className="zone-users__message" role="status">
						Loading customer details…
					</p>
				) : error ? (
					<p className="zone-users__error" role="alert">{error}</p>
				) : customer ? (
					<>
						<dl className="zone-users__summary">
							<div>
								<dt>Phone</dt>
								<dd>{customer.phone}</dd>
							</div>
							<div>
								<dt>Status</dt>
								<dd>{customer.status}</dd>
							</div>
							<div>
								<dt>Registered meters</dt>
								<dd>{customer.meters.length}</dd>
							</div>
						</dl>
						<h3 className="zone-users__meters-heading">Customer meters</h3>
						<DataTable
							data={customer.meters}
							columns={customerMeterColumns}
							getRowKey={(meter) => meter.id}
						/>
					</>
				) : null}
			</section>
		</div>
	);
}

export default function UsersPage() {
	const { error: toastError, success: toastSuccess } = useToast();
	const [customersResult, setCustomersResult] = useState<{
		key: number;
		data?: ZoneCustomer[];
		error?: string;
	} | null>(null);
	const [refreshKey, setRefreshKey] = useState(0);
	const [selectedCustomerId, setSelectedCustomerId] = useState<string | null>(null);
	const [selectedIds, setSelectedIds] = useState<Set<string>>(() => new Set());
	const [isImportOpen, setIsImportOpen] = useState(false);
	const [isConfirmBulkOpen, setIsConfirmBulkOpen] = useState(false);
	const [isBulkSaving, setIsBulkSaving] = useState(false);
	const [bulkSummary, setBulkSummary] = useState<BulkDeactivateUsersResponse | null>(null);
	const lastPreviewRef = useRef<CustomerImportPreviewResponse | null>(null);

	const customers = customersResult?.key === refreshKey ? (customersResult.data ?? []) : [];
	const error = customersResult?.key === refreshKey ? (customersResult.error ?? null) : null;
	const isLoading = customersResult?.key !== refreshKey;

	useEffect(() => {
		const controller = new AbortController();
		getCustomers(undefined, controller.signal)
			.then((data) => {
				if (!controller.signal.aborted) {
					setCustomersResult({ key: refreshKey, data });
				}
			})
			.catch((requestError: unknown) => {
				if (!controller.signal.aborted) {
					setCustomersResult({ key: refreshKey, error: getErrorMessage(requestError) });
				}
			});

		return () => controller.abort();
	}, [refreshKey]);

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

	const customerColumns: DataTableColumn<ZoneCustomer>[] = [
		{
			key: "id",
			header: "Select",
			sortable: false,
			render: (customer) => (
				<input
					type="checkbox"
					aria-label={`Select ${customer.name}`}
					checked={selectedIds.has(customer.id)}
					onChange={() => toggleSelect(customer.id)}
				/>
			),
		},
		{ key: "name", header: "Customer" },
		{ key: "email", header: "Email" },
		{ key: "phone", header: "Phone" },
		{
			key: "zoneName",
			header: "Zone",
			render: (c) => c.zoneName ?? "—",
		},
		{ key: "meterCount", header: "Meters" },
		{
			key: "status",
			header: "Status",
			render: (c) => (
				<StatusBadge label={c.status} tone={c.status === "Active" ? "active" : "inactive"} />
			),
		},
		{
			key: "email",
			header: "Details",
			sortable: false,
			render: (customer) => (
				<button
					className="zone-users__details-button"
					type="button"
					onClick={() => setSelectedCustomerId(customer.id)}
				>
					View details
				</button>
			),
		},
	];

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
				<p className="zone-users__message" role="status">
					Loading customers…
				</p>
			) : error ? (
				<p className="zone-users__error" role="alert">{error}</p>
			) : (
				<DataTable
					data={customers}
					columns={customerColumns}
					getRowKey={(customer) => customer.id}
				/>
			)}

			{selectedCustomerId !== null && (
				<CustomerDetailsDialog
					customerId={selectedCustomerId}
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
