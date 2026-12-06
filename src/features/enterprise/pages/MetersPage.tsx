import { useEffect, useMemo, useState } from "react";
import { Link } from "react-router-dom";
import { ConfirmDialog, useToast } from "../../../components/common";
import "../../../shared/components/DataTable.css";
import EmptyState from "../../../shared/components/EmptyState";
import PageHeader from "../../../shared/components/PageHeader";
import StatCard from "../../../shared/components/StatCard";
import StatusBadge from "../../../shared/components/StatusBadge";
import {
	createMeter,
	exportEnterpriseMetersCsv,
	extractApiValidation,
	getActiveCustomers,
	getEnterpriseDashboard,
	getEnterpriseZones,
	getMeterById,
	getMeterSummary,
	getMetersPaged,
	updateMeter,
	updateMeterStatus,
	type CustomerOptionItem,
	type EnterpriseMeterItem,
	type MeterStatusValue,
	type MeterSummaryDto,
	type PagedResult,
	type TariffCategoryValue,
} from "../services/enterpriseApi";
import "./MetersPage.css";
import "./ZonesPage.css";

const zoneColors = ["#3b82f6", "#8b5cf6", "#06b6d4", "#10b981", "#f59e0b", "#ec4899"];

type MeterSortKey = "meterNumber" | "ownerName" | "zoneName" | "lastReading" | "status";

interface MeterFormState {
	meterNumber: string;
	zoneId: string;
	customerId: string;
	tariffCategory: TariffCategoryValue;
	status: MeterStatusValue;
	lastReading: string;
}

const initialMeterForm: MeterFormState = {
	meterNumber: "",
	zoneId: "",
	customerId: "",
	tariffCategory: "Residential",
	status: "Active",
	lastReading: "0",
};

export default function MetersPage() {
	const { success: showSuccess, error: showError } = useToast();

	const [selectedZone, setSelectedZone] = useState("All");
	const [selectedStatus, setSelectedStatus] = useState<"All" | MeterStatusValue>("All");
	const [searchInput, setSearchInput] = useState("");
	const [search, setSearch] = useState("");
	const [sortBy, setSortBy] = useState<MeterSortKey>("meterNumber");
	const [sortDir, setSortDir] = useState<"asc" | "desc">("asc");
	const [page, setPage] = useState(1);
	const pageSize = 10;

	const [loadState, setLoadState] = useState<{
		key: string;
		zones: { id: string; name: string }[];
		zoneConsumption: { zoneId: string; zoneName: string; totalConsumptionKwh: number }[];
		metersResult: PagedResult<EnterpriseMeterItem> | null;
		summary: MeterSummaryDto | null;
		error: string | null;
	}>({
		key: "",
		zones: [],
		zoneConsumption: [],
		metersResult: null,
		summary: null,
		error: null,
	});
	const [isExporting, setIsExporting] = useState(false);
	const [refreshKey, setRefreshKey] = useState(0);

	const [showForm, setShowForm] = useState(false);
	const [editingMeterId, setEditingMeterId] = useState<string | null>(null);
	const [isLoadingDetails, setIsLoadingDetails] = useState(false);
	const [formState, setFormState] = useState<MeterFormState>(initialMeterForm);
	const [customersState, setCustomersState] = useState<{ key: string; items: CustomerOptionItem[] }>({
		key: "",
		items: [],
	});
	const [fieldErrors, setFieldErrors] = useState<Record<string, string>>({});
	const [formError, setFormError] = useState<string | null>(null);
	const [isSaving, setIsSaving] = useState(false);

	const [statusTarget, setStatusTarget] = useState<EnterpriseMeterItem | null>(null);
	const [isUpdatingStatus, setIsUpdatingStatus] = useState(false);

	useEffect(() => {
		const timer = setTimeout(() => {
			setSearch(searchInput.trim());
			setPage(1);
		}, 250);
		return () => clearTimeout(timer);
	}, [searchInput]);

	const requestKey = `${refreshKey}|${selectedZone}|${selectedStatus}|${search}|${sortBy}|${sortDir}|${page}`;
	const isLoading = loadState.key !== requestKey;
	const zones = loadState.zones;
	const zoneConsumption = loadState.zoneConsumption;
	const metersResult = loadState.metersResult;
	const summary = loadState.summary;
	const loadError = loadState.key === requestKey ? loadState.error : null;

	const customersKey = showForm ? (formState.zoneId || "all") : "";
	const customers = customersState.items;
	const isLoadingCustomers = showForm && customersState.key !== customersKey;

	useEffect(() => {
		const controller = new AbortController();
		const zoneFilter = selectedZone === "All" ? undefined : selectedZone;
		Promise.all([
			getMetersPaged(
				{ zoneId: zoneFilter, status: selectedStatus, search, sortBy, sortDir, page, pageSize },
				controller.signal,
			),
			getMeterSummary(zoneFilter, controller.signal),
			getEnterpriseZones(controller.signal),
			getEnterpriseDashboard("month", controller.signal),
		])
			.then(([paged, meterStats, zoneOptions, dashboard]) => {
				if (!controller.signal.aborted) {
					setLoadState({
						key: requestKey,
						metersResult: paged,
						summary: meterStats,
						zones: zoneOptions,
						zoneConsumption: dashboard.consumptionPerZone,
						error: null,
					});
				}
			})
			.catch((err: unknown) => {
				if (!controller.signal.aborted) {
					setLoadState((prev) => ({
						key: requestKey,
						metersResult: prev.metersResult,
						summary: prev.summary,
						zones: prev.zones,
						zoneConsumption: prev.zoneConsumption,
						error: extractApiValidation(err).message,
					}));
				}
			});
		return () => controller.abort();
	}, [page, requestKey, search, selectedStatus, selectedZone, sortBy, sortDir]);

	useEffect(() => {
		if (!showForm) return;
		const zoneForCustomers = formState.zoneId || undefined;
		const controller = new AbortController();
		getActiveCustomers(zoneForCustomers, controller.signal)
			.then((items) => {
				if (!controller.signal.aborted) {
					setCustomersState({ key: customersKey, items });
					setFormState((prev) => ({
						...prev,
						customerId: items.some((c) => c.id === prev.customerId)
							? prev.customerId
							: (items[0]?.id ?? ""),
					}));
				}
			})
			.catch((err: unknown) => {
				if (!controller.signal.aborted) {
					setCustomersState((prev) => ({ key: customersKey, items: prev.items }));
					setFormError(extractApiValidation(err).message);
				}
			});
		return () => controller.abort();
	}, [customersKey, formState.zoneId, showForm]);

	function openAddModal() {
		const defaultZoneId = selectedZone !== "All" ? selectedZone : (zones[0]?.id ?? "");
		setEditingMeterId(null);
		setIsLoadingDetails(false);
		setFormState({
			...initialMeterForm,
			zoneId: defaultZoneId,
		});
		setFieldErrors({});
		setFormError(null);
		setShowForm(true);
	}

	async function openEditModal(meter: EnterpriseMeterItem) {
		setEditingMeterId(meter.id);
		setFieldErrors({});
		setFormError(null);
		setFormState({
			meterNumber: meter.meterNumber,
			zoneId: meter.zoneId,
			customerId: "",
			tariffCategory: "Residential",
			status: meter.status,
			lastReading: String(meter.lastReading),
		});
		setShowForm(true);
		setIsLoadingDetails(true);
		try {
			const details = await getMeterById(meter.id);
			setFormState({
				meterNumber: details.meterNumber,
				zoneId: details.zoneId,
				customerId: details.ownerUserId ?? "",
				tariffCategory: details.tariffCategory,
				status: details.status,
				lastReading: String(details.lastReading),
			});
		} catch (err: unknown) {
			const parsed = extractApiValidation(err);
			setFormError(parsed.message);
			showError(parsed.message);
		} finally {
			setIsLoadingDetails(false);
		}
	}

	function closeForm() {
		if (isSaving) return;
		setShowForm(false);
		setEditingMeterId(null);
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

	function validateClientForm(): Record<string, string> {
		const nextErrors: Record<string, string> = {};
		if (formState.meterNumber.trim().length < 3) {
			nextErrors.meterNumber = "Meter ID must be at least 3 characters.";
		}
		if (!formState.zoneId) {
			nextErrors.zoneId = "Please select a zone.";
		}
		if (!formState.customerId) {
			nextErrors.customerId = "Please select an active customer in the selected zone.";
		}
		if (!editingMeterId) {
			const reading = Number(formState.lastReading);
			if (Number.isNaN(reading) || reading < 0) {
				nextErrors.lastReading = "Initial reading must be 0 or greater.";
			}
		}
		return nextErrors;
	}

	async function handleFormSubmit(event: React.FormEvent<HTMLFormElement>) {
		event.preventDefault();
		const clientErrors = validateClientForm();
		if (Object.keys(clientErrors).length > 0) {
			setFieldErrors(clientErrors);
			setFormError("Please correct the highlighted fields.");
			return;
		}

		setIsSaving(true);
		setFieldErrors({});
		setFormError(null);
		try {
			if (editingMeterId) {
				await updateMeter(editingMeterId, {
					meterNumber: formState.meterNumber.trim(),
					zoneId: formState.zoneId,
					customerId: formState.customerId,
					tariffCategory: formState.tariffCategory,
					status: formState.status,
				});
				showSuccess(`Meter "${formState.meterNumber.trim()}" updated.`);
			} else {
				await createMeter({
					meterNumber: formState.meterNumber.trim(),
					zoneId: formState.zoneId,
					customerId: formState.customerId,
					tariffCategory: formState.tariffCategory,
					status: formState.status,
					lastReading: Number(formState.lastReading) || 0,
				});
				showSuccess(`Meter "${formState.meterNumber.trim()}" created.`);
			}
			setShowForm(false);
			setEditingMeterId(null);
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
		const nextStatus: MeterStatusValue = statusTarget.status === "Active" ? "Inactive" : "Active";
		setIsUpdatingStatus(true);
		try {
			await updateMeterStatus(statusTarget.id, nextStatus);
			showSuccess(`Meter "${statusTarget.meterNumber}" marked as ${nextStatus}.`);
			setStatusTarget(null);
			setRefreshKey((k) => k + 1);
		} catch (err: unknown) {
			showError(extractApiValidation(err).message);
		} finally {
			setIsUpdatingStatus(false);
		}
	}

	async function handleExportCsv() {
		setIsExporting(true);
		try {
			const filename = await exportEnterpriseMetersCsv({
				zoneId: selectedZone,
				status: selectedStatus,
				search,
				sortBy,
				sortDir,
			});
			showSuccess(`Exported ${filename}.`);
		} catch (err: unknown) {
			showError(extractApiValidation(err).message);
		} finally {
			setIsExporting(false);
		}
	}

	function handleSort(column: MeterSortKey) {
		setPage(1);
		if (sortBy === column) {
			setSortDir((d) => (d === "asc" ? "desc" : "asc"));
		} else {
			setSortBy(column);
			setSortDir("asc");
		}
	}

	const meters = metersResult?.items ?? [];
	const totalCount = metersResult?.totalCount ?? 0;
	const totalPages = Math.max(1, metersResult?.totalPages ?? 1);

	const visibleConsumption = useMemo(() => {
		if (selectedZone === "All") return zoneConsumption;
		return zoneConsumption.filter((z) => z.zoneId === selectedZone);
	}, [selectedZone, zoneConsumption]);

	const totalConsumption = useMemo(
		() => visibleConsumption.reduce((sum, item) => sum + item.totalConsumptionKwh, 0),
		[visibleConsumption],
	);

	const maxConsumption = useMemo(
		() => Math.max(0, ...visibleConsumption.map((item) => item.totalConsumptionKwh)),
		[visibleConsumption],
	);

	return (
		<main className="meters-page">
			<PageHeader
				title="Enterprise Meter Management"
				subtitle="Monitor meter inventory, connectivity and energy consumption across all zones."
				actions={
					<div className="meters-toolbar-actions">
						<button
							type="button"
							className="meters-reset-button"
							onClick={handleExportCsv}
							disabled={isExporting}
						>
							{isExporting ? "Exporting…" : "Export CSV"}
						</button>
						<button type="button" className="zones-add-button" onClick={openAddModal}>
							<span>＋</span> Add Meter
						</button>
					</div>
				}
			/>

			<section className="meters-stats">
				<StatCard
					label="Total Meters"
					value={summary ? summary.total : "—"}
					description={selectedZone === "All" ? "Registered across all zones" : "Registered in selected zone"}
					icon="⚡"
					accent="blue"
				/>
				<StatCard
					label="Active Meters"
					value={summary ? summary.active : "—"}
					description="Currently operational"
					icon="✓"
					accent="green"
				/>
				<StatCard
					label="Inactive Meters"
					value={summary ? summary.inactive : "—"}
					description="Deactivated or offline"
					icon="○"
					accent="orange"
				/>
				<StatCard
					label="Faulty Meters"
					value={summary ? summary.faulty : "—"}
					description="Require attention"
					icon="⚠️"
					accent="red"
				/>
			</section>

			<section className="meters-chart-panel">
				<div className="meters-section-heading">
					<div>
						<h2>Consumption by Zone</h2>
						<p>Current month energy consumption distribution across operational zones.</p>
					</div>
					<span className="meters-chart-unit">kWh</span>
				</div>

				{visibleConsumption.length === 0 ? (
					<EmptyState title="No consumption data" description="No zone consumption readings available for this period." />
				) : (
					<div className="meters-chart">
						{visibleConsumption.map((item, idx) => {
							const percentage =
								maxConsumption > 0 ? (item.totalConsumptionKwh / maxConsumption) * 100 : 0;

							return (
								<div className="meters-chart-row" key={item.zoneId}>
									<div className="meters-chart-label">
										<span>{item.zoneName}</span>
										<strong>{item.totalConsumptionKwh.toLocaleString("en-IN")} kWh</strong>
									</div>

									<div
										className="meters-chart-track"
										role="img"
										aria-label={`${item.zoneName}: ${item.totalConsumptionKwh} kilowatt hours`}
									>
										<div
											className="meters-chart-bar"
											style={{
												width: `${percentage}%`,
												backgroundColor: zoneColors[idx % zoneColors.length],
											}}
										/>
									</div>
								</div>
							);
						})}
					</div>
				)}

				<div className="meters-chart-footer">
					<span>Total displayed consumption</span>
					<strong>{totalConsumption.toLocaleString("en-IN")} kWh</strong>
				</div>
			</section>

			<section className="meters-table-panel">
				<div className="meters-section-heading">
					<div>
						<h2>Meter Inventory</h2>
						<p>Search, filter, create and manage meters across the enterprise.</p>
					</div>

					<span className="meters-record-count">
						{meters.length} of {totalCount} meters
					</span>
				</div>

				<div className="meters-filters">
					<label>
						<span>Search Meter or Consumer</span>
						<input
							type="search"
							placeholder="Search meter ID or customer..."
							value={searchInput}
							onChange={(event) => setSearchInput(event.target.value)}
						/>
					</label>

					<label>
						<span>Filter by Zone</span>
						<select
							value={selectedZone}
							onChange={(event) => {
								setSelectedZone(event.target.value);
								setPage(1);
							}}
						>
							<option value="All">All Zones</option>
							{zones.map((zone) => (
								<option value={zone.id} key={zone.id}>
									{zone.name}
								</option>
							))}
						</select>
					</label>

					<label>
						<span>Filter by Status</span>
						<select
							value={selectedStatus}
							onChange={(event) => {
								setSelectedStatus(event.target.value as "All" | MeterStatusValue);
								setPage(1);
							}}
						>
							<option value="All">All Statuses</option>
							<option value="Active">Active</option>
							<option value="Inactive">Inactive</option>
							<option value="Faulty">Faulty</option>
							<option value="Retired">Retired</option>
						</select>
					</label>

					<button
						type="button"
						className="meters-reset-button"
						onClick={() => {
							setSelectedZone("All");
							setSelectedStatus("All");
							setSearchInput("");
							setSearch("");
							setPage(1);
						}}
					>
						Reset Filters
					</button>
				</div>

				{isLoading ? (
					<div className="zones-state-box" role="status">
						Loading meters from server…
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
				) : meters.length === 0 ? (
					<EmptyState
						title="No meters found"
						description="No meters match your current search or filter selection."
					/>
				) : (
					<div className="data-table-container">
						<table className="data-table">
							<thead>
								<tr>
									<th scope="col" aria-sort={sortBy === "meterNumber" ? (sortDir === "asc" ? "ascending" : "descending") : "none"}>
										<button type="button" className="data-table__sort-button" onClick={() => handleSort("meterNumber")}>
											Meter ID {sortBy === "meterNumber" ? (sortDir === "asc" ? "↑" : "↓") : ""}
										</button>
									</th>
									<th scope="col" aria-sort={sortBy === "ownerName" ? (sortDir === "asc" ? "ascending" : "descending") : "none"}>
										<button type="button" className="data-table__sort-button" onClick={() => handleSort("ownerName")}>
											Consumer {sortBy === "ownerName" ? (sortDir === "asc" ? "↑" : "↓") : ""}
										</button>
									</th>
									<th scope="col" aria-sort={sortBy === "zoneName" ? (sortDir === "asc" ? "ascending" : "descending") : "none"}>
										<button type="button" className="data-table__sort-button" onClick={() => handleSort("zoneName")}>
											Zone {sortBy === "zoneName" ? (sortDir === "asc" ? "↑" : "↓") : ""}
										</button>
									</th>
									<th scope="col" aria-sort={sortBy === "lastReading" ? (sortDir === "asc" ? "ascending" : "descending") : "none"}>
										<button type="button" className="data-table__sort-button" onClick={() => handleSort("lastReading")}>
											Last Reading {sortBy === "lastReading" ? (sortDir === "asc" ? "↑" : "↓") : ""}
										</button>
									</th>
									<th scope="col" aria-sort={sortBy === "status" ? (sortDir === "asc" ? "ascending" : "descending") : "none"}>
										<button type="button" className="data-table__sort-button" onClick={() => handleSort("status")}>
											Meter Status {sortBy === "status" ? (sortDir === "asc" ? "↑" : "↓") : ""}
										</button>
									</th>
									<th scope="col">Action</th>
								</tr>
							</thead>
							<tbody>
								{meters.map((meter) => (
									<tr key={meter.id}>
										<td>
											<Link to={`/enterprise/meters/${encodeURIComponent(meter.id)}`} className="zone-view-link">
												<strong className="meter-id">{meter.meterNumber}</strong>
											</Link>
										</td>
										<td>{meter.ownerName}</td>
										<td>{meter.zoneName}</td>
										<td>
											<strong>{meter.lastReading.toLocaleString("en-IN")} kWh</strong>
										</td>
										<td>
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
										</td>
										<td>
											<div className="zones-action-group">
												<button
													type="button"
													className="zones-inline-btn"
													onClick={() => openEditModal(meter)}
												>
													Edit
												</button>
												<button
													type="button"
													className="zones-inline-btn"
													onClick={() => setStatusTarget(meter)}
												>
													{meter.status === "Active" ? "Deactivate" : "Activate"}
												</button>
											</div>
										</td>
									</tr>
								))}
							</tbody>
						</table>

						{totalPages > 1 && (
							<nav className="data-table__pagination" aria-label="Meters pagination">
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

			{showForm && (
				<div
					className="zones-modal-overlay"
					onMouseDown={(event) => {
						if (event.target === event.currentTarget) {
							closeForm();
						}
					}}
				>
					<section className="zones-modal" role="dialog" aria-modal="true" aria-labelledby="meter-modal-title">
						<div className="zones-form-heading">
							<div>
								<h2 id="meter-modal-title">{editingMeterId ? "Edit Meter" : "Add New Meter"}</h2>
								<p>
									{editingMeterId
										? "Update meter number, customer ownership, tariff or operational status."
										: "Register a smart meter for an active customer in an active zone."}
								</p>
							</div>
							<button
								type="button"
								className="zones-close-button"
								onClick={closeForm}
								disabled={isSaving}
								aria-label="Close"
							>
								×
							</button>
						</div>

						{isLoadingDetails ? (
							<div className="zones-state-box" role="status">
								Loading meter details…
							</div>
						) : (
							<form onSubmit={handleFormSubmit} className="zones-form" noValidate>
								<label>
									Meter ID *
									<input
										value={formState.meterNumber}
										onChange={(e) => setFormState((s) => ({ ...s, meterNumber: e.target.value }))}
										placeholder="MTR-2001"
										required
										autoFocus
									/>
									{fieldErrors.meterNumber && (
										<span className="zones-field-error">{fieldErrors.meterNumber}</span>
									)}
								</label>

								<label>
									Zone *
									<select
										value={formState.zoneId}
										onChange={(e) => setFormState((s) => ({ ...s, zoneId: e.target.value }))}
										required
									>
										<option value="">Select zone</option>
										{zones.map((z) => (
											<option key={z.id} value={z.id}>
												{z.name}
											</option>
										))}
									</select>
									{fieldErrors.zoneId && (
										<span className="zones-field-error">{fieldErrors.zoneId}</span>
									)}
								</label>

								<label className="zones-form-full">
									Customer *
									<select
										value={formState.customerId}
										onChange={(e) => setFormState((s) => ({ ...s, customerId: e.target.value }))}
										disabled={isLoadingCustomers || customers.length === 0}
										required
									>
										<option value="">
											{isLoadingCustomers
												? "Loading customers…"
												: customers.length === 0
													? "No active customers in selected zone"
													: "Select customer"}
										</option>
										{customers.map((customer) => (
											<option key={customer.id} value={customer.id}>
												{customer.name} ({customer.email})
											</option>
										))}
									</select>
									{fieldErrors.customerId && (
										<span className="zones-field-error">{fieldErrors.customerId}</span>
									)}
								</label>

								<label>
									Tariff Category *
									<select
										value={formState.tariffCategory}
										onChange={(e) =>
											setFormState((s) => ({
												...s,
												tariffCategory: e.target.value as TariffCategoryValue,
											}))
										}
									>
										<option value="Residential">Residential</option>
										<option value="Commercial">Commercial</option>
										<option value="Industrial">Industrial</option>
										<option value="Agricultural">Agricultural</option>
									</select>
									{fieldErrors.tariffCategory && (
										<span className="zones-field-error">{fieldErrors.tariffCategory}</span>
									)}
								</label>

								<label>
									Status *
									<select
										value={formState.status}
										onChange={(e) =>
											setFormState((s) => ({ ...s, status: e.target.value as MeterStatusValue }))
										}
									>
										<option value="Active">Active</option>
										<option value="Inactive">Inactive</option>
										<option value="Faulty">Faulty</option>
										<option value="Retired">Retired</option>
									</select>
									{fieldErrors.status && (
										<span className="zones-field-error">{fieldErrors.status}</span>
									)}
								</label>

								{!editingMeterId && (
									<label>
										Initial Reading (kWh)
										<input
											type="number"
											min="0"
											step="0.001"
											value={formState.lastReading}
											onChange={(e) => setFormState((s) => ({ ...s, lastReading: e.target.value }))}
										/>
										{fieldErrors.lastReading && (
											<span className="zones-field-error">{fieldErrors.lastReading}</span>
										)}
									</label>
								)}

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
										{isSaving ? "Saving…" : editingMeterId ? "Save Changes" : "Create Meter"}
									</button>
								</div>
							</form>
						)}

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
						? `Deactivate meter "${statusTarget.meterNumber}"?`
						: `Activate meter "${statusTarget?.meterNumber}"?`
				}
				message={
					statusTarget?.status === "Active"
						? "Deactivated meters will stop active billing/reading workflows until reactivated."
						: "Activating this meter restores it to operational status."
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
