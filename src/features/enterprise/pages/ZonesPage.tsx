import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { ConfirmDialog, useToast } from "../../../components/common";
import "../../../shared/components/DataTable.css";
import EmptyState from "../../../shared/components/EmptyState";
import PageHeader from "../../../shared/components/PageHeader";
import StatCard from "../../../shared/components/StatCard";
import StatusBadge from "../../../shared/components/StatusBadge";
import {
	createZone,
	extractApiValidation,
	getActiveZoneAdmins,
	getZoneSummary,
	getZonesPaged,
	parseZoneCoordinates,
	updateZone,
	updateZoneStatus,
	type EnterpriseUserItem,
	type EnterpriseZoneItem,
	type PagedResult,
	type ZoneStatusValue,
	type ZoneSummaryDto,
} from "../services/enterpriseApi";
import "./ZonesPage.css";

interface ZoneFormState {
	name: string;
	location: string;
	pincode: string;
	latitude: string;
	longitude: string;
	description: string;
	adminUserId: string;
	status: ZoneStatusValue;
}

const initialFormState: ZoneFormState = {
	name: "",
	location: "",
	pincode: "",
	latitude: "",
	longitude: "",
	description: "",
	adminUserId: "",
	status: "Active",
};

type ZoneSortKey = "name" | "location" | "totalMeters" | "status";

export default function ZonesPage() {
	const { success: showSuccess, error: showError } = useToast();

	const [searchInput, setSearchInput] = useState("");
	const [search, setSearch] = useState("");
	const [statusFilter, setStatusFilter] = useState<"All" | ZoneStatusValue>("All");
	const [sortBy, setSortBy] = useState<ZoneSortKey>("name");
	const [sortDir, setSortDir] = useState<"asc" | "desc">("asc");
	const [page, setPage] = useState(1);
	const pageSize = 5;

	const [loadState, setLoadState] = useState<{
		key: string;
		zonesResult: PagedResult<EnterpriseZoneItem> | null;
		summary: ZoneSummaryDto | null;
		error: string | null;
	}>({ key: "", zonesResult: null, summary: null, error: null });
	const [admins, setAdmins] = useState<EnterpriseUserItem[]>([]);
	const [refreshKey, setRefreshKey] = useState(0);

	const [showForm, setShowForm] = useState(false);
	const [editingZone, setEditingZone] = useState<EnterpriseZoneItem | null>(null);
	const [formState, setFormState] = useState<ZoneFormState>(initialFormState);
	const [fieldErrors, setFieldErrors] = useState<Record<string, string>>({});
	const [formError, setFormError] = useState<string | null>(null);
	const [isSaving, setIsSaving] = useState(false);

	const [statusTarget, setStatusTarget] = useState<EnterpriseZoneItem | null>(null);
	const [isUpdatingStatus, setIsUpdatingStatus] = useState(false);

	useEffect(() => {
		const timer = setTimeout(() => {
			setSearch(searchInput.trim());
			setPage(1);
		}, 250);
		return () => clearTimeout(timer);
	}, [searchInput]);

	const requestKey = `${refreshKey}|${search}|${statusFilter}|${sortBy}|${sortDir}|${page}`;
	const isLoading = loadState.key !== requestKey;
	const zonesResult = loadState.zonesResult;
	const summary = loadState.summary;
	const loadError = loadState.key === requestKey ? loadState.error : null;

	useEffect(() => {
		const controller = new AbortController();
		Promise.all([
			getZonesPaged({ search, status: statusFilter, sortBy, sortDir, page, pageSize }, controller.signal),
			getZoneSummary(controller.signal),
		])
			.then(([paged, stats]) => {
				if (!controller.signal.aborted) {
					setLoadState({
						key: requestKey,
						zonesResult: paged,
						summary: stats,
						error: null,
					});
				}
			})
			.catch((err: unknown) => {
				if (!controller.signal.aborted) {
					setLoadState((prev) => ({
						key: requestKey,
						zonesResult: prev.zonesResult,
						summary: prev.summary,
						error: extractApiValidation(err).message,
					}));
				}
			});
		return () => controller.abort();
	}, [page, requestKey, search, sortBy, sortDir, statusFilter]);

	useEffect(() => {
		const controller = new AbortController();
		getActiveZoneAdmins(controller.signal)
			.then((items) => {
				if (!controller.signal.aborted) {
					setAdmins(items);
				}
			})
			.catch(() => {
				// Admin dropdown error will surface clearly inside the modal when opening
			});
		return () => controller.abort();
	}, [refreshKey]);

	function openAddModal() {
		setEditingZone(null);
		setFormState({
			...initialFormState,
			adminUserId: admins[0]?.id ?? "",
		});
		setFieldErrors({});
		setFormError(null);
		setShowForm(true);
	}

	function openEditModal(zone: EnterpriseZoneItem) {
		setEditingZone(zone);
		setFormState({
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
		setShowForm(true);
	}

	function closeForm() {
		if (isSaving) return;
		setShowForm(false);
		setEditingZone(null);
		setFieldErrors({});
		setFormError(null);
	}

	useEffect(() => {
		if (!showForm) return;
		function handleEscape(event: KeyboardEvent) {
			if (event.key === "Escape") {
				closeForm();
			}
		}
		document.addEventListener("keydown", handleEscape);
		return () => document.removeEventListener("keydown", handleEscape);
	});

	function validateClientForm(): {
		errors: Record<string, string>;
		latitude: number | null;
		longitude: number | null;
	} {
		const nextErrors: Record<string, string> = {};
		if (formState.name.trim().length < 2) {
			nextErrors.name = "Zone name must be at least 2 characters.";
		}
		if (formState.location.trim().length < 2) {
			nextErrors.location = "Location must be at least 2 characters.";
		}
		if (!/^\d{6}$/.test(formState.pincode.trim())) {
			nextErrors.pincode = "Pincode must be a 6-digit number.";
		}
		if (!formState.adminUserId) {
			nextErrors.adminUserId = "Please select an active Zone Admin.";
		}
		const coords = parseZoneCoordinates(formState.latitude, formState.longitude);
		Object.assign(nextErrors, coords.fieldErrors);
		return { errors: nextErrors, latitude: coords.latitude, longitude: coords.longitude };
	}

	async function handleFormSubmit(event: React.FormEvent<HTMLFormElement>) {
		event.preventDefault();
		const { errors: clientErrors, latitude, longitude } = validateClientForm();
		if (Object.keys(clientErrors).length > 0) {
			setFieldErrors(clientErrors);
			setFormError("Please correct the highlighted fields.");
			return;
		}

		setIsSaving(true);
		setFieldErrors({});
		setFormError(null);
		try {
			const payload = {
				name: formState.name.trim(),
				location: formState.location.trim(),
				pincode: formState.pincode.trim(),
				description: formState.description.trim() || null,
				adminUserId: formState.adminUserId,
				status: formState.status,
				latitude,
				longitude,
			};
			if (editingZone) {
				await updateZone(editingZone.id, payload);
				showSuccess(`Zone "${payload.name}" updated.`);
			} else {
				await createZone(payload);
				showSuccess(`Zone "${payload.name}" created.`);
			}
			setShowForm(false);
			setEditingZone(null);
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

	async function handleConfirmStatusToggle() {
		if (!statusTarget) return;
		const nextStatus: ZoneStatusValue = statusTarget.status === "Active" ? "Inactive" : "Active";
		setIsUpdatingStatus(true);
		try {
			await updateZoneStatus(statusTarget.id, nextStatus);
			showSuccess(`Zone "${statusTarget.name}" marked as ${nextStatus}.`);
			setStatusTarget(null);
			setRefreshKey((k) => k + 1);
		} catch (err: unknown) {
			showError(extractApiValidation(err).message);
		} finally {
			setIsUpdatingStatus(false);
		}
	}

	function handleSort(column: ZoneSortKey) {
		setPage(1);
		if (sortBy === column) {
			setSortDir((d) => (d === "asc" ? "desc" : "asc"));
		} else {
			setSortBy(column);
			setSortDir("asc");
		}
	}

	const zones = zonesResult?.items ?? [];
	const totalCount = zonesResult?.totalCount ?? 0;
	const totalPages = Math.max(1, zonesResult?.totalPages ?? 1);

	return (
		<main className="zones-page">
			<PageHeader
				title="Zone Management"
				subtitle="Manage operational zones, administrators and meter distribution."
				actions={
					<button type="button" className="zones-add-button" onClick={openAddModal}>
						<span>＋</span> Add New Zone
					</button>
				}
			/>

			<section className="zones-stats">
				<StatCard
					label="Total Zones"
					value={summary ? summary.totalZones : "—"}
					description="Across the enterprise"
					icon="🌐"
					accent="blue"
				/>
				<StatCard
					label="Active Zones"
					value={summary ? summary.activeZones : "—"}
					description="Currently operational"
					icon="✓"
					accent="green"
				/>
				<StatCard
					label="Inactive Zones"
					value={summary ? summary.inactiveZones : "—"}
					description="Currently deactivated"
					icon="○"
					accent="orange"
				/>
				<StatCard
					label="Total Meters"
					value={summary ? summary.totalMeters.toLocaleString("en-IN") : "—"}
					description="Meters across all zones"
					icon="⚡"
					accent="blue"
				/>
			</section>

			<section className="zones-table-panel">
				<div className="zones-table-heading">
					<div>
						<h2>All Zones</h2>
						<p>View and manage all registered operational zones.</p>
					</div>

					<div className="zones-filter-controls">
						<input
							type="search"
							className="zones-search-input"
							aria-label="Search zones"
							placeholder="Search by zone or location..."
							value={searchInput}
							onChange={(event) => setSearchInput(event.target.value)}
						/>
						<label className="zones-filter">
							<span>Status:</span>
							<select
								value={statusFilter}
								onChange={(event) => {
									setStatusFilter(event.target.value as "All" | ZoneStatusValue);
									setPage(1);
								}}
							>
								<option value="All">All Statuses</option>
								<option value="Active">Active</option>
								<option value="Inactive">Inactive</option>
							</select>
						</label>
					</div>
				</div>

				{isLoading ? (
					<div className="zones-state-box" role="status">
						Loading zones from server…
					</div>
				) : loadError ? (
					<div className="zones-state-box zones-state-box--error" role="alert">
						<span>{loadError}</span>
						<button
							type="button"
							className="zones-inline-btn"
							onClick={() => setRefreshKey((k) => k + 1)}
						>
							Retry
						</button>
					</div>
				) : zones.length === 0 ? (
					<EmptyState
						title="No zones found"
						description={
							search || statusFilter !== "All"
								? "No zones match the selected search or status filter."
								: "No operational zones have been created yet."
						}
					/>
				) : (
					<div className="data-table-container">
						<table className="data-table">
							<thead>
								<tr>
									<th scope="col" aria-sort={sortBy === "name" ? (sortDir === "asc" ? "ascending" : "descending") : "none"}>
										<button type="button" className="data-table__sort-button" onClick={() => handleSort("name")}>
											Zone Name {sortBy === "name" ? (sortDir === "asc" ? "↑" : "↓") : ""}
										</button>
									</th>
									<th scope="col">Assigned Admin</th>
									<th scope="col" aria-sort={sortBy === "totalMeters" ? (sortDir === "asc" ? "ascending" : "descending") : "none"}>
										<button type="button" className="data-table__sort-button" onClick={() => handleSort("totalMeters")}>
											Total Meters {sortBy === "totalMeters" ? (sortDir === "asc" ? "↑" : "↓") : ""}
										</button>
									</th>
									<th scope="col" aria-sort={sortBy === "location" ? (sortDir === "asc" ? "ascending" : "descending") : "none"}>
										<button type="button" className="data-table__sort-button" onClick={() => handleSort("location")}>
											Location {sortBy === "location" ? (sortDir === "asc" ? "↑" : "↓") : ""}
										</button>
									</th>
									<th scope="col">Pincode</th>
									<th scope="col" aria-sort={sortBy === "status" ? (sortDir === "asc" ? "ascending" : "descending") : "none"}>
										<button type="button" className="data-table__sort-button" onClick={() => handleSort("status")}>
											Status {sortBy === "status" ? (sortDir === "asc" ? "↑" : "↓") : ""}
										</button>
									</th>
									<th scope="col">Action</th>
								</tr>
							</thead>
							<tbody>
								{zones.map((zone) => (
									<tr key={zone.id}>
										<td>
											<div className="zone-name-cell">
												<span className="zone-name-cell__icon">📍</span>
												<strong>{zone.name}</strong>
											</div>
										</td>
										<td>{zone.adminName || "Not assigned"}</td>
										<td>{zone.totalMeters.toLocaleString("en-IN")}</td>
										<td>
											<div>{zone.location}</div>
											{(zone.latitude === null || zone.longitude === null) && (
												<small style={{ color: "var(--warning-text, #c2410c)" }}>
													Coordinates missing
												</small>
											)}
										</td>
										<td>{zone.pincode}</td>
										<td>
											<StatusBadge
												label={zone.status}
												tone={zone.status === "Active" ? "active" : "inactive"}
											/>
										</td>
										<td>
											<div className="zones-action-group">
												<button
													type="button"
													className="zones-inline-btn"
													onClick={() => openEditModal(zone)}
												>
													Edit
												</button>
												<button
													type="button"
													className="zones-inline-btn"
													onClick={() => setStatusTarget(zone)}
												>
													{zone.status === "Active" ? "Deactivate" : "Activate"}
												</button>
												<Link to={`/enterprise/zones/${zone.id}`} className="zone-view-link">
													View details <span>→</span>
												</Link>
											</div>
										</td>
									</tr>
								))}
							</tbody>
						</table>

						{totalPages > 1 && (
							<nav className="data-table__pagination" aria-label="Zones pagination">
								<span>
									Showing {(page - 1) * pageSize + 1}-{Math.min(page * pageSize, totalCount)} of {totalCount}
								</span>
								<button
									type="button"
									onClick={() => setPage((p) => Math.max(1, p - 1))}
									disabled={page <= 1}
								>
									Previous
								</button>
								<span>
									Page {page} of {totalPages}
								</span>
								<button
									type="button"
									onClick={() => setPage((p) => Math.min(totalPages, p + 1))}
									disabled={page >= totalPages}
								>
									Next
								</button>
							</nav>
						)}
					</div>
				)}
			</section>

			{/* Add / Edit Zone Modal */}
			{showForm && (
				<div
					className="zones-modal-overlay"
					onMouseDown={(event) => {
						if (event.target === event.currentTarget) {
							closeForm();
						}
					}}
				>
					<section
						className="zones-modal"
						role="dialog"
						aria-modal="true"
						aria-labelledby="zones-modal-title"
					>
						<div className="zones-form-heading">
							<div>
								<h2 id="zones-modal-title">{editingZone ? "Edit Zone" : "Add New Zone"}</h2>
								<p>
									{editingZone
										? "Update zone details, assigned administrator and operational status."
										: "Enter the information for the new operational zone."}
								</p>
							</div>

							<button
								type="button"
								className="zones-close-button"
								onClick={closeForm}
								disabled={isSaving}
								aria-label="Close form"
							>
								×
							</button>
						</div>

						<form onSubmit={handleFormSubmit} className="zones-form" noValidate>
							<label>
								Zone Name *
								<input
									name="name"
									value={formState.name}
									onChange={(event) => setFormState((s) => ({ ...s, name: event.target.value }))}
									placeholder="Enter zone name"
									required
									autoFocus
								/>
								{fieldErrors.name && <span className="zones-field-error">{fieldErrors.name}</span>}
							</label>

							<label>
								Assigned Admin *
								<select
									name="adminUserId"
									value={formState.adminUserId}
									onChange={(event) => setFormState((s) => ({ ...s, adminUserId: event.target.value }))}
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
									name="location"
									value={formState.location}
									onChange={(event) => setFormState((s) => ({ ...s, location: event.target.value }))}
									placeholder="Enter location"
									required
								/>
								{fieldErrors.location && (
									<span className="zones-field-error">{fieldErrors.location}</span>
								)}
							</label>

							<label>
								Pincode *
								<input
									name="pincode"
									value={formState.pincode}
									onChange={(event) => setFormState((s) => ({ ...s, pincode: event.target.value }))}
									placeholder="6-digit pincode"
									maxLength={6}
									inputMode="numeric"
									required
								/>
								{fieldErrors.pincode && (
									<span className="zones-field-error">{fieldErrors.pincode}</span>
								)}
							</label>

							<label>
								Latitude (-90 to 90)
								<input
									name="latitude"
									value={formState.latitude}
									onChange={(event) => setFormState((s) => ({ ...s, latitude: event.target.value }))}
									placeholder="e.g. 12.9141"
									inputMode="decimal"
								/>
								{fieldErrors.latitude && (
									<span className="zones-field-error">{fieldErrors.latitude}</span>
								)}
							</label>

							<label>
								Longitude (-180 to 180)
								<input
									name="longitude"
									value={formState.longitude}
									onChange={(event) => setFormState((s) => ({ ...s, longitude: event.target.value }))}
									placeholder="e.g. 74.8560"
									inputMode="decimal"
								/>
								{fieldErrors.longitude && (
									<span className="zones-field-error">{fieldErrors.longitude}</span>
								)}
							</label>

							<label>
								Status *
								<select
									name="status"
									value={formState.status}
									onChange={(event) =>
										setFormState((s) => ({ ...s, status: event.target.value as ZoneStatusValue }))
									}
								>
									<option value="Active">Active</option>
									<option value="Inactive">Inactive</option>
								</select>
							</label>

							<label className="zones-form-full">
								Description
								<textarea
									name="description"
									value={formState.description}
									onChange={(event) =>
										setFormState((s) => ({ ...s, description: event.target.value }))
									}
									placeholder="Enter zone description"
									rows={3}
								/>
								{fieldErrors.description && (
									<span className="zones-field-error">{fieldErrors.description}</span>
								)}
							</label>

							<div className="zones-form-actions">
								<button
									type="button"
									className="zones-cancel-button"
									onClick={closeForm}
									disabled={isSaving}
								>
									Cancel
								</button>

								<button type="submit" className="zones-submit-button" disabled={isSaving}>
									{isSaving ? "Saving…" : editingZone ? "Save Changes" : "Create Zone"}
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
				isOpen={Boolean(statusTarget)}
				title={
					statusTarget?.status === "Active"
						? `Deactivate zone "${statusTarget.name}"?`
						: `Activate zone "${statusTarget?.name}"?`
				}
				message={
					statusTarget?.status === "Active"
						? "Deactivated zones cannot accept new meter assignments until reactivated."
						: "Activating this zone restores it to operational status."
				}
				confirmText={statusTarget?.status === "Active" ? "Deactivate" : "Activate"}
				loading={isUpdatingStatus}
				onCancel={() => {
					if (!isUpdatingStatus) setStatusTarget(null);
				}}
				onConfirm={handleConfirmStatusToggle}
			/>
		</main>
	);
}
