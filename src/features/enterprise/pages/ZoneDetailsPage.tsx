import { useEffect, useState } from "react";
import { Link, useParams } from "react-router-dom";
import { ConfirmDialog, useToast } from "../../../components/common";
import DataTable, { type DataTableColumn } from "../../../shared/components/DataTable";
import EmptyState from "../../../shared/components/EmptyState";
import PageHeader from "../../../shared/components/PageHeader";
import StatCard from "../../../shared/components/StatCard";
import StatusBadge from "../../../shared/components/StatusBadge";
import Tabs from "../../../shared/components/Tabs";
import {
	extractApiValidation,
	getActiveZoneAdmins,
	getMetersPaged,
	getZoneById,
	getZoneCustomers,
	parseZoneCoordinates,
	updateZone,
	updateZoneStatus,
	type EnterpriseMeterItem,
	type EnterpriseUserItem,
	type EnterpriseZoneCustomerItem,
	type EnterpriseZoneItem,
	type ZoneStatusValue,
} from "../services/enterpriseApi";
import "./ZoneDetailsPage.css";
import "./ZonesPage.css";

const meterColumns: DataTableColumn<EnterpriseMeterItem>[] = [
	{
		key: "meterNumber",
		header: "Meter ID",
		render: (meter) => (
			<Link to={`/enterprise/meters/${encodeURIComponent(meter.id)}`} className="zone-view-link">
				<strong>{meter.meterNumber}</strong>
			</Link>
		),
	},
	{ key: "ownerName", header: "Customer" },
	{
		key: "lastReading",
		header: "Last Reading (kWh)",
		render: (meter) => `${meter.lastReading.toLocaleString("en-IN")} kWh`,
	},
	{
		key: "status",
		header: "Status",
		render: (meter) => (
			<StatusBadge
				label={meter.status}
				tone={
					meter.status === "Active"
						? "active"
						: meter.status === "Faulty"
							? "maintenance"
							: "inactive"
				}
			/>
		),
	},
	{
		key: "id",
		header: "Details",
		sortable: false,
		render: (meter) => (
			<Link to={`/enterprise/meters/${encodeURIComponent(meter.id)}`} className="zone-view-link">
				View meter <span>→</span>
			</Link>
		),
	},
];

const customerColumns: DataTableColumn<EnterpriseZoneCustomerItem>[] = [
	{ key: "name", header: "Customer Name" },
	{ key: "email", header: "Email" },
	{ key: "phone", header: "Phone" },
	{
		key: "meterCount",
		header: "Meters",
		render: (customer) => customer.meterCount.toLocaleString("en-IN"),
	},
	{
		key: "status",
		header: "Status",
		render: (customer) => (
			<StatusBadge
				label={customer.status}
				tone={customer.status === "Active" ? "active" : "inactive"}
			/>
		),
	},
];

export default function ZoneDetailsPage() {
	const { zoneId } = useParams<{ zoneId: string }>();
	const { success: showSuccess, error: showError } = useToast();

	const [activeTab, setActiveTab] = useState<"meters" | "customers">("meters");
	const [loadState, setLoadState] = useState<{
		key: string;
		zone: EnterpriseZoneItem | null;
		meters: EnterpriseMeterItem[];
		customers: EnterpriseZoneCustomerItem[];
		admins: EnterpriseUserItem[];
		error: string | null;
	}>({ key: "", zone: null, meters: [], customers: [], admins: [], error: null });
	const [refreshKey, setRefreshKey] = useState(0);

	const [showEditModal, setShowEditModal] = useState(false);
	const [editForm, setEditForm] = useState({
		name: "",
		location: "",
		pincode: "",
		latitude: "",
		longitude: "",
		description: "",
		adminUserId: "",
		status: "Active" as ZoneStatusValue,
	});
	const [fieldErrors, setFieldErrors] = useState<Record<string, string>>({});
	const [formError, setFormError] = useState<string | null>(null);
	const [isSaving, setIsSaving] = useState(false);

	const [isConfirmStatusOpen, setIsConfirmStatusOpen] = useState(false);
	const [isUpdatingStatus, setIsUpdatingStatus] = useState(false);

	const requestKey = `${zoneId ?? ""}|${refreshKey}`;
	const isLoading = Boolean(zoneId) && loadState.key !== requestKey;
	const zone = loadState.zone;
	const meters = loadState.meters;
	const customers = loadState.customers;
	const admins = loadState.admins;
	const loadError = loadState.key === requestKey ? loadState.error : null;

	useEffect(() => {
		if (!zoneId) return;
		const controller = new AbortController();
		Promise.all([
			getZoneById(zoneId, controller.signal),
			getMetersPaged({ zoneId, page: 1, pageSize: 100 }, controller.signal),
			getZoneCustomers(zoneId, controller.signal),
			getActiveZoneAdmins(controller.signal),
		])
			.then(([zoneData, metersPage, zoneCustomers, activeAdmins]) => {
				if (!controller.signal.aborted) {
					setLoadState({
						key: requestKey,
						zone: zoneData,
						meters: metersPage.items,
						customers: zoneCustomers,
						admins: activeAdmins,
						error: null,
					});
				}
			})
			.catch((err: unknown) => {
				if (!controller.signal.aborted) {
					setLoadState((prev) => ({
						key: requestKey,
						zone: prev.zone,
						meters: prev.meters,
						customers: prev.customers,
						admins: prev.admins,
						error: extractApiValidation(err).message,
					}));
				}
			});
		return () => controller.abort();
	}, [requestKey, zoneId]);

	function openEdit() {
		if (!zone) return;
		setEditForm({
			name: zone.name,
			location: zone.location,
			pincode: zone.pincode,
			latitude: zone.latitude !== null ? String(zone.latitude) : "",
			longitude: zone.longitude !== null ? String(zone.longitude) : "",
			description: zone.description ?? "",
			adminUserId: zone.adminUserId ?? admins[0]?.id ?? "",
			status: zone.status,
		});
		setFieldErrors({});
		setFormError(null);
		setShowEditModal(true);
	}

	async function handleEditSubmit(event: React.FormEvent<HTMLFormElement>) {
		event.preventDefault();
		if (!zone) return;
		const clientErrors: Record<string, string> = {};
		if (editForm.name.trim().length < 2) clientErrors.name = "Zone name must be at least 2 characters.";
		if (editForm.location.trim().length < 2) clientErrors.location = "Location must be at least 2 characters.";
		if (!/^\d{6}$/.test(editForm.pincode.trim())) clientErrors.pincode = "Pincode must be a 6-digit number.";
		if (!editForm.adminUserId) clientErrors.adminUserId = "Select an active Zone Admin.";

		const coords = parseZoneCoordinates(editForm.latitude, editForm.longitude);
		Object.assign(clientErrors, coords.fieldErrors);

		if (Object.keys(clientErrors).length > 0) {
			setFieldErrors(clientErrors);
			setFormError("Please fix the highlighted fields.");
			return;
		}

		setIsSaving(true);
		setFieldErrors({});
		setFormError(null);
		try {
			await updateZone(zone.id, {
				name: editForm.name.trim(),
				location: editForm.location.trim(),
				pincode: editForm.pincode.trim(),
				description: editForm.description.trim() || null,
				adminUserId: editForm.adminUserId,
				status: editForm.status,
				latitude: coords.latitude,
				longitude: coords.longitude,
			});
			showSuccess(`Zone "${editForm.name.trim()}" updated.`);
			setShowEditModal(false);
			setRefreshKey((k) => k + 1);
		} catch (err: unknown) {
			const parsed = extractApiValidation(err);
			setFieldErrors(parsed.fieldErrors);
			setFormError(parsed.message);
			showError(parsed.message);
		} finally {
			setIsSaving(false);
		}
	}

	async function handleConfirmStatus() {
		if (!zone) return;
		const nextStatus: ZoneStatusValue = zone.status === "Active" ? "Inactive" : "Active";
		setIsUpdatingStatus(true);
		try {
			await updateZoneStatus(zone.id, nextStatus);
			showSuccess(`Zone "${zone.name}" marked as ${nextStatus}.`);
			setIsConfirmStatusOpen(false);
			setRefreshKey((k) => k + 1);
		} catch (err: unknown) {
			showError(extractApiValidation(err).message);
		} finally {
			setIsUpdatingStatus(false);
		}
	}

	if (isLoading) {
		return (
			<main className="zone-details-page">
				<PageHeader title="Zone Details" subtitle="Loading zone details…" />
				<div className="zones-state-box" role="status">
					Loading zone details…
				</div>
			</main>
		);
	}

	if (loadError || !zone) {
		return (
			<main className="zone-details-page">
				<PageHeader title="Zone Not Found" subtitle={loadError ?? "The requested zone could not be found."} />
				<div className="zones-state-box zones-state-box--error" role="alert">
					<span>{loadError ?? "Zone not found."}</span>
					<div className="zones-action-group">
						<button type="button" className="zones-inline-btn" onClick={() => setRefreshKey((k) => k + 1)}>
							Retry
						</button>
						<Link to="/enterprise/zones" className="zone-back-link">
							← Back to Zone Management
						</Link>
					</div>
				</div>
			</main>
		);
	}

	const tabs = [
		{ value: "meters" as const, label: `Meters (${meters.length})` },
		{ value: "customers" as const, label: `Customers (${customers.length})` },
	];

	const activeMeters = meters.filter((meter) => meter.status === "Active").length;
	const activeCustomers = customers.filter((customer) => customer.status === "Active").length;
	const hasCoords = zone.latitude !== null && zone.longitude !== null;

	return (
		<main className="zone-details-page">
			<div className="zone-breadcrumb">
				<Link to="/enterprise/zones">Zone Management</Link>
				<span>/</span>
				<span>{zone.name}</span>
			</div>

			<PageHeader
				title={`${zone.name} Zone`}
				subtitle="Zone overview, coordinates, meters and assigned customers."
				actions={
					<div className="zones-action-group">
						<button type="button" className="zones-inline-btn" onClick={openEdit}>
							Edit Zone
						</button>
						<button
							type="button"
							className="zones-inline-btn"
							onClick={() => setIsConfirmStatusOpen(true)}
						>
							{zone.status === "Active" ? "Deactivate" : "Activate"}
						</button>
						<Link to="/enterprise/zones" className="zone-back-button">
							← All Zones
						</Link>
					</div>
				}
			/>

			<section className="zone-overview-card">
				<div className="zone-overview-main">
					<div className="zone-overview-icon">📍</div>
					<div>
						<span className="zone-overview-label">OPERATIONAL ZONE</span>
						<h2>{zone.name}</h2>
						<p>{zone.location}</p>
						{zone.description && <p style={{ marginTop: "4px" }}>{zone.description}</p>}
					</div>
				</div>

				<StatusBadge
					label={zone.status}
					tone={zone.status === "Active" ? "active" : "inactive"}
				/>

				<div className="zone-overview-meta">
					<div>
						<span>Zone ID</span>
						<strong>{zone.id}</strong>
					</div>
					<div>
						<span>Assigned Admin</span>
						<strong>{zone.adminName || "Not assigned"}</strong>
					</div>
					<div>
						<span>Pincode</span>
						<strong>{zone.pincode}</strong>
					</div>
					<div>
						<span>Coordinates (Lat, Lng)</span>
						{hasCoords ? (
							<strong>
								{zone.latitude!.toFixed(4)}, {zone.longitude!.toFixed(4)}
							</strong>
						) : (
							<div className="zones-action-group">
								<strong style={{ color: "var(--warning-text, #c2410c)" }}>Missing</strong>
								<button type="button" className="zones-inline-btn" onClick={openEdit}>
									Add coordinates
								</button>
							</div>
						)}
					</div>
				</div>
			</section>

			<section className="zone-details-stats">
				<StatCard
					label="Total Meters"
					value={zone.totalMeters.toLocaleString("en-IN")}
					description="Registered in this zone"
					icon="⚡"
					accent="blue"
				/>
				<StatCard
					label="Active Meters"
					value={activeMeters}
					description="Currently active"
					icon="✓"
					accent="green"
				/>
				<StatCard
					label="Zone Customers"
					value={customers.length}
					description="Customers in this zone"
					icon="👥"
					accent="blue"
				/>
				<StatCard
					label="Active Customers"
					value={activeCustomers}
					description="Active customer accounts"
					icon="●"
					accent="green"
				/>
			</section>

			<section className="zone-records-panel">
				<div className="zone-records-heading">
					<div>
						<h2>Zone Meters &amp; Customers</h2>
						<p>Inspect meters and customer accounts strictly scoped to {zone.name} Zone.</p>
					</div>
				</div>

				<Tabs
					items={tabs}
					value={activeTab}
					onChange={setActiveTab}
					ariaLabel="Zone records"
				/>

				<div className="zone-tab-content">
					{activeTab === "meters" ? (
						<>
							<div className="zone-tab-heading">
								<div>
									<h3>Meters in {zone.name}</h3>
									<p>Click a meter number to open its dedicated meter details.</p>
								</div>
								<span className="zone-record-count">{meters.length} records</span>
							</div>

							{meters.length === 0 ? (
								<EmptyState title="No meters in this zone" description="No meters are currently registered in this zone." />
							) : (
								<DataTable
									data={meters}
									columns={meterColumns}
									getRowKey={(meter) => meter.id}
									pageSize={10}
								/>
							)}
						</>
					) : (
						<>
							<div className="zone-tab-heading">
								<div>
									<h3>Customers in {zone.name}</h3>
									<p>Read-only directory of consumers assigned to this zone (Zone Admins manage customer onboarding).</p>
								</div>
								<span className="zone-record-count">{customers.length} records</span>
							</div>

							{customers.length === 0 ? (
								<EmptyState title="No customers in this zone" description="No customer accounts are currently assigned to this zone." />
							) : (
								<DataTable
									data={customers}
									columns={customerColumns}
									getRowKey={(customer) => customer.id}
									pageSize={10}
								/>
							)}
						</>
					)}
				</div>
			</section>

			{showEditModal && (
				<div
					className="zones-modal-overlay"
					onMouseDown={(event) => {
						if (event.target === event.currentTarget && !isSaving) {
							setShowEditModal(false);
						}
					}}
				>
					<section className="zones-modal" role="dialog" aria-modal="true" aria-labelledby="zone-edit-title">
						<div className="zones-form-heading">
							<div>
								<h2 id="zone-edit-title">Edit Zone</h2>
								<p>Update zone information, coordinates and administrator assignment.</p>
							</div>
							<button
								type="button"
								className="zones-close-button"
								onClick={() => !isSaving && setShowEditModal(false)}
								disabled={isSaving}
								aria-label="Close"
							>
								×
							</button>
						</div>

						<form onSubmit={handleEditSubmit} className="zones-form" noValidate>
							<label>
								Zone Name *
								<input
									value={editForm.name}
									onChange={(e) => setEditForm((f) => ({ ...f, name: e.target.value }))}
									required
								/>
								{fieldErrors.name && <span className="zones-field-error">{fieldErrors.name}</span>}
							</label>

							<label>
								Assigned Admin *
								<select
									value={editForm.adminUserId}
									onChange={(e) => setEditForm((f) => ({ ...f, adminUserId: e.target.value }))}
									required
								>
									<option value="">Select active Zone Admin</option>
									{admins.map((admin) => (
										<option key={admin.id} value={admin.id}>
											{admin.name} ({admin.email})
										</option>
									))}
								</select>
								{fieldErrors.adminUserId && (
									<span className="zones-field-error">{fieldErrors.adminUserId}</span>
								)}
							</label>

							<label>
								Location *
								<input
									value={editForm.location}
									onChange={(e) => setEditForm((f) => ({ ...f, location: e.target.value }))}
									required
								/>
								{fieldErrors.location && <span className="zones-field-error">{fieldErrors.location}</span>}
							</label>

							<label>
								Pincode *
								<input
									value={editForm.pincode}
									onChange={(e) => setEditForm((f) => ({ ...f, pincode: e.target.value }))}
									maxLength={6}
									inputMode="numeric"
									required
								/>
								{fieldErrors.pincode && <span className="zones-field-error">{fieldErrors.pincode}</span>}
							</label>

							<label>
								Latitude (-90 to 90)
								<input
									value={editForm.latitude}
									onChange={(e) => setEditForm((f) => ({ ...f, latitude: e.target.value }))}
									placeholder="e.g. 12.9141"
									inputMode="decimal"
								/>
								{fieldErrors.latitude && <span className="zones-field-error">{fieldErrors.latitude}</span>}
							</label>

							<label>
								Longitude (-180 to 180)
								<input
									value={editForm.longitude}
									onChange={(e) => setEditForm((f) => ({ ...f, longitude: e.target.value }))}
									placeholder="e.g. 74.8560"
									inputMode="decimal"
								/>
								{fieldErrors.longitude && <span className="zones-field-error">{fieldErrors.longitude}</span>}
							</label>

							<label>
								Status *
								<select
									value={editForm.status}
									onChange={(e) => setEditForm((f) => ({ ...f, status: e.target.value as ZoneStatusValue }))}
								>
									<option value="Active">Active</option>
									<option value="Inactive">Inactive</option>
								</select>
							</label>

							<label className="zones-form-full">
								Description
								<textarea
									value={editForm.description}
									onChange={(e) => setEditForm((f) => ({ ...f, description: e.target.value }))}
									rows={3}
								/>
							</label>

							<div className="zones-form-actions">
								<button
									type="button"
									className="zones-cancel-button"
									onClick={() => setShowEditModal(false)}
									disabled={isSaving}
								>
									Cancel
								</button>
								<button type="submit" className="zones-submit-button" disabled={isSaving}>
									{isSaving ? "Saving…" : "Save Changes"}
								</button>
							</div>
						</form>

						{formError && (
							<p className="zones-form-error" role="alert">
								{formError}
							</p>
						)}
					</section>
				</div>
			)}

			<ConfirmDialog
				isOpen={isConfirmStatusOpen}
				title={zone.status === "Active" ? `Deactivate zone "${zone.name}"?` : `Activate zone "${zone.name}"?`}
				message={
					zone.status === "Active"
						? "Deactivated zones cannot accept new meter assignments."
						: "Activating this zone restores it to operational status."
				}
				confirmText={zone.status === "Active" ? "Deactivate" : "Activate"}
				loading={isUpdatingStatus}
				onCancel={() => {
					if (!isUpdatingStatus) setIsConfirmStatusOpen(false);
				}}
				onConfirm={handleConfirmStatus}
			/>
		</main>
	);
}
