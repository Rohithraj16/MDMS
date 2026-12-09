import { useMemo, useState } from "react";
import { useToast } from "../../../components/common/ToastContext";
import {
	formatDate,
	formatDateTime,
	formatMoney,
	formatMonth,
	getClientPolicy,
} from "../../../services/clientPolicy";
import { getErrorMessage } from "../../../services/http";
import PageHeader from "../../../shared/components/PageHeader";
import StatCard from "../../../shared/components/StatCard";
import StatusBadge, { type StatusBadgeTone } from "../../../shared/components/StatusBadge";
import Modal from "../../../shared/pages/Modal";
import type { BillDetailsDto, BillStatusFilter } from "../../end-user/types/billing";
import EnterpriseDataTable, {
	type EnterpriseDataTableColumn,
} from "../components/EnterpriseDataTable";
import { useApiRequest } from "../hooks/useApiRequest";
import {
	downloadEnterpriseBillPdf,
	generateBills,
	getBillGenerationHistory,
	getBillOverview,
	getEnterpriseBillDetails,
	getEnterpriseBills,
	type BillGenerationResult,
	type BillGenerationRunDto,
	type EnterpriseBillListItemDto,
} from "../services/billsApi";
import { getEnterpriseZones } from "../services/enterpriseApi";
import "./BillingPage.css";

const PAGE_SIZE = 10;

function getLocalYearMonth(): string {
	try {
		const parts = new Intl.DateTimeFormat("en-US", {
			timeZone: getClientPolicy().timeZone,
			year: "numeric",
			month: "2-digit",
		}).formatToParts(new Date());
		const year = parts.find((p) => p.type === "year")?.value;
		const month = parts.find((p) => p.type === "month")?.value;
		if (year && month) return `${year}-${month}`;
	} catch {
		// Fall back to system local date if policy timeZone is unavailable
	}
	const now = new Date();
	return `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, "0")}`;
}

const billStatusLabel: Record<0 | 1 | 2, BillStatusFilter> = {
	0: "Pending",
	1: "Paid",
	2: "Overdue",
};

const billStatusTone: Record<0 | 1 | 2, StatusBadgeTone> = {
	0: "warning",
	1: "success",
	2: "danger",
};

export default function BillingPage() {
	const { success: toastSuccess, error: toastError } = useToast();
	const currentMonth = getLocalYearMonth();

	// Generation state
	const [generateMonth, setGenerateMonth] = useState(currentMonth);
	const [isGenerating, setIsGenerating] = useState(false);
	const [latestResult, setLatestResult] = useState<BillGenerationResult | null>(null);
	const [generateError, setGenerateError] = useState("");
	const [selectedRun, setSelectedRun] = useState<BillGenerationRunDto | null>(null);

	// Filters & table state
	const [zoneId, setZoneId] = useState("");
	const [filterMonth, setFilterMonth] = useState("");
	const [status, setStatus] = useState<"" | BillStatusFilter>("");
	const [search, setSearch] = useState("");
	const [page, setPage] = useState(1);
	const [sortBy, setSortBy] = useState("billingMonth");
	const [sortDir, setSortDir] = useState<"asc" | "desc">("desc");
	const [refreshNonce, setRefreshNonce] = useState(0);

	// Bill detail / PDF state
	const [activeBillSummary, setActiveBillSummary] = useState<EnterpriseBillListItemDto | null>(null);
	const [billDetails, setBillDetails] = useState<BillDetailsDto | null>(null);
	const [isLoadingDetails, setIsLoadingDetails] = useState(false);
	const [detailsError, setDetailsError] = useState("");
	const [downloadingBillId, setDownloadingBillId] = useState<string | null>(null);

	const zonesRequest = useApiRequest("enterprise-billing:zones", (signal) =>
		getEnterpriseZones(signal),
	);

	const overviewRequest = useApiRequest(
		JSON.stringify(["enterprise-billing:overview", zoneId, filterMonth, refreshNonce]),
		(signal) =>
			getBillOverview(
				{
					zoneId: zoneId || undefined,
					billingMonth: filterMonth || undefined,
				},
				signal,
			),
	);

	const historyRequest = useApiRequest(
		`enterprise-billing:history:${refreshNonce}`,
		(signal) => getBillGenerationHistory(15, signal),
	);

	const billsRequest = useApiRequest(
		JSON.stringify([
			"enterprise-billing:list",
			page,
			zoneId,
			filterMonth,
			status,
			search,
			sortBy,
			sortDir,
			refreshNonce,
		]),
		(signal) =>
			getEnterpriseBills(
				{
					page,
					pageSize: PAGE_SIZE,
					zoneId: zoneId || undefined,
					billingMonth: filterMonth || undefined,
					status: status || undefined,
					search: search || undefined,
					sortBy,
					sortDir,
				},
				signal,
			),
	);

	async function handleGenerate() {
		if (isGenerating || !generateMonth) return;
		if (generateMonth > currentMonth) {
			const msg = "Billing month cannot be in the future.";
			setGenerateError(msg);
			toastError(msg);
			return;
		}
		setIsGenerating(true);
		setGenerateError("");
		try {
			const nextResult = await generateBills(generateMonth);
			setLatestResult(nextResult);
			setRefreshNonce((prev) => prev + 1);
			toastSuccess(`Generated ${nextResult.generatedCount} bills for ${formatMonth(generateMonth)}.`);
		} catch (err: unknown) {
			const message = getErrorMessage(err);
			setGenerateError(message);
			toastError(message);
		} finally {
			setIsGenerating(false);
		}
	}

	async function openBillDetails(bill: EnterpriseBillListItemDto) {
		setActiveBillSummary(bill);
		setBillDetails(null);
		setDetailsError("");
		setIsLoadingDetails(true);
		try {
			const details = await getEnterpriseBillDetails(bill.id);
			setBillDetails(details);
		} catch (err: unknown) {
			const msg = getErrorMessage(err);
			setDetailsError(msg);
			toastError(msg);
		} finally {
			setIsLoadingDetails(false);
		}
	}

	async function handleDownloadPdf(billId: string) {
		if (downloadingBillId) return;
		setDownloadingBillId(billId);
		try {
			await downloadEnterpriseBillPdf(billId);
			toastSuccess("Bill PDF downloaded.");
		} catch (err: unknown) {
			toastError(getErrorMessage(err));
		} finally {
			setDownloadingBillId(null);
		}
	}

	const billColumns = useMemo<EnterpriseDataTableColumn<EnterpriseBillListItemDto>[]>(
		() => [
			{
				key: "customerName",
				header: "Customer",
				sortBy: "customerName",
				render: (bill) => (
					<div className="enterprise-billing-cell-stack">
						<strong>{bill.customerName}</strong>
						<span>{bill.customerEmail}</span>
					</div>
				),
			},
			{
				key: "zoneName",
				header: "Zone",
				render: (bill) => bill.zoneName ?? "Unassigned",
			},
			{
				key: "meterNumber",
				header: "Meter",
				render: (bill) => bill.meterNumber ?? "—",
			},
			{
				key: "billingMonth",
				header: "Billing Month",
				sortBy: "billingMonth",
				render: (bill) => formatMonth(bill.billingMonth),
			},
			{
				key: "unitsKwh",
				header: "Units (kWh)",
				sortBy: "unitsKwh",
				render: (bill) => `${bill.unitsKwh.toLocaleString("en-IN", { maximumFractionDigits: 2 })} kWh`,
			},
			{
				key: "amount",
				header: "Total",
				sortBy: "amount",
				render: (bill) => <strong>{formatMoney(bill.amount)}</strong>,
			},
			{
				key: "dueDate",
				header: "Due Date",
				sortBy: "dueDate",
				render: (bill) => formatDate(bill.dueDate),
			},
			{
				key: "status",
				header: "Status",
				sortBy: "status",
				render: (bill) => (
					<StatusBadge
						label={billStatusLabel[bill.status]}
						tone={billStatusTone[bill.status]}
					/>
				),
			},
			{
				key: "id",
				id: "actions",
				header: "Actions",
				render: (bill) => (
					<div className="enterprise-billing-actions">
						<button
							type="button"
							className="enterprise-billing-btn-secondary"
							onClick={() => void openBillDetails(bill)}
						>
							View Details
						</button>
						<button
							type="button"
							className="enterprise-billing-btn-secondary"
							disabled={downloadingBillId === bill.id}
							onClick={() => void handleDownloadPdf(bill.id)}
						>
							{downloadingBillId === bill.id ? "Downloading…" : "PDF"}
						</button>
					</div>
				),
			},
		],
		// eslint-disable-next-line react-hooks/exhaustive-deps
		[downloadingBillId],
	);

	const overview = overviewRequest.data;
	const history = historyRequest.data ?? [];
	const billsPage = billsRequest.data;
	const zones = zonesRequest.data ?? [];

	return (
		<section className="enterprise-billing-page">
			<PageHeader
				title="Enterprise Billing & Collections"
				subtitle="Monitor enterprise-wide billing overview, trigger monthly bill generation runs, inspect historical runs, and download itemized bill statements."
			/>

			{/* 1. Billing Overview KPIs */}
			<section className="enterprise-billing-kpis" aria-label="Billing overview summary">
				{overviewRequest.isLoading && !overview ? (
					<p role="status">Loading billing overview…</p>
				) : overviewRequest.error && !overview ? (
					<div role="alert" className="enterprise-billing-error">
						<span>{overviewRequest.error}</span>{" "}
						<button
							type="button"
							className="enterprise-billing-btn-secondary"
							onClick={overviewRequest.retry}
						>
							Retry
						</button>
					</div>
				) : overview ? (
					<>
						<StatCard
							label="Total Billed"
							value={formatMoney(overview.totalBilledAmount)}
							description={`${overview.totalBills.toLocaleString("en-IN")} total bills`}
							icon="🧾"
							accent="blue"
						/>
						<StatCard
							label="Collected"
							value={formatMoney(overview.collectedAmount)}
							description={`${overview.paidCount.toLocaleString("en-IN")} paid · ${overview.collectionRatePercent.toFixed(1)}% collection rate`}
							icon="✓"
							accent="green"
						/>
						<StatCard
							label="Pending Balance"
							value={formatMoney(overview.outstandingAmount)}
							description={`${overview.pendingCount.toLocaleString("en-IN")} pending bills`}
							icon="⏳"
							accent="orange"
						/>
						<StatCard
							label="Overdue Amount"
							value={formatMoney(overview.overdueAmount)}
							description={`${overview.overdueCount.toLocaleString("en-IN")} overdue bills`}
							icon="⚠️"
							accent="red"
						/>
					</>
				) : null}
			</section>

			{/* 2. Monthly Generation + Run History */}
			<div className="enterprise-billing-grid">
				<section className="enterprise-billing-card" aria-labelledby="ent-bill-gen-heading">
					<h2 id="ent-bill-gen-heading">Monthly Bill Generation</h2>
					<p>
						Generate one official tariff bill for each active meter in an active zone with
						complete monthly readings. Re-running for the same month is idempotent.
					</p>
					<div className="enterprise-billing-generate-row">
						<div className="enterprise-billing-field">
							<label htmlFor="billing-month">Billing month</label>
							<input
								id="billing-month"
								type="month"
								required
								max={currentMonth}
								value={generateMonth}
								onChange={(event) => {
									setGenerateMonth(event.target.value);
									if (generateError) setGenerateError("");
								}}
							/>
						</div>
						<button
							type="button"
							className="enterprise-billing-btn-primary"
							disabled={isGenerating || !generateMonth}
							onClick={() => void handleGenerate()}
						>
							{isGenerating ? "Generating bills…" : "Generate bills"}
						</button>
					</div>

					{generateError && (
						<p role="alert" className="enterprise-billing-error">
							{generateError}
						</p>
					)}

					{latestResult && (
						<div className="enterprise-billing-result" aria-live="polite">
							<h3>Latest run result — {formatMonth(latestResult.billingMonth)}</h3>
							<p>
								{latestResult.generatedCount} generated · {latestResult.existingCount} already existed ·{" "}
								{latestResult.skippedMeters.length} skipped
							</p>
							{latestResult.skippedMeters.length > 0 && (
								<div className="enterprise-billing-skipped">
									<h4>Skipped meters ({latestResult.skippedMeters.length})</h4>
									<ul>
										{latestResult.skippedMeters.map((meter) => (
											<li key={meter.meterId}>
												<strong>{meter.meterNumber}:</strong> {meter.reason}
											</li>
										))}
									</ul>
								</div>
							)}
						</div>
					)}
				</section>

				<section className="enterprise-billing-card" aria-labelledby="ent-bill-history-heading">
					<div className="enterprise-billing-card__header">
						<div>
							<h2 id="ent-bill-history-heading">Generation Run History</h2>
							<p>Persistent audit trail of recent monthly billing batches.</p>
						</div>
						<button
							type="button"
							className="enterprise-billing-btn-secondary"
							onClick={historyRequest.retry}
						>
							Refresh
						</button>
					</div>

					{historyRequest.isLoading && history.length === 0 ? (
						<p role="status">Loading run history…</p>
					) : historyRequest.error ? (
						<p role="alert" className="enterprise-billing-error">
							{historyRequest.error}
						</p>
					) : history.length === 0 ? (
						<p role="status">No billing generation runs recorded yet.</p>
					) : (
						<div className="enterprise-billing-table-wrap">
							<table className="enterprise-billing-mini-table">
								<thead>
									<tr>
										<th>Month</th>
										<th>Executed</th>
										<th>Triggered By</th>
										<th>Generated</th>
										<th>Existing</th>
										<th>Skipped</th>
									</tr>
								</thead>
								<tbody>
									{history.map((run) => (
										<tr key={run.id}>
											<td>
												<strong>{formatMonth(run.billingMonth)}</strong>
											</td>
											<td>{formatDateTime(run.generatedAt)}</td>
											<td>{run.triggeredByName ?? "System"}</td>
											<td>{run.generatedCount}</td>
											<td>{run.existingCount}</td>
											<td>
												{run.skippedCount > 0 ? (
													<button
														type="button"
														className="enterprise-billing-link-btn"
														onClick={() => setSelectedRun(run)}
													>
														{run.skippedCount} skipped
													</button>
												) : (
													"0"
												)}
											</td>
										</tr>
									))}
								</tbody>
							</table>
						</div>
					)}
				</section>
			</div>

			{/* 3. Filtered Bill Management Table */}
			<section className="enterprise-billing-card" aria-labelledby="ent-bill-list-heading">
				<div className="enterprise-billing-card__header">
					<div>
						<h2 id="ent-bill-list-heading">Generated Bills</h2>
						<p>Filter customer bills across all zones, inspect line-item charges, or export official PDF statements.</p>
					</div>
					{billsPage && (
						<span className="enterprise-billing-count">
							{billsPage.totalCount.toLocaleString("en-IN")} bills
						</span>
					)}
				</div>

				<div className="enterprise-billing-filters">
					<label>
						<span>Search</span>
						<input
							type="search"
							placeholder="Customer, email or meter…"
							value={search}
							onChange={(event) => {
								setSearch(event.target.value);
								setPage(1);
							}}
						/>
					</label>

					<label>
						<span>Zone</span>
						<select
							aria-label="Filter by zone"
							value={zoneId}
							onChange={(event) => {
								setZoneId(event.target.value);
								setPage(1);
							}}
						>
							<option value="">All Zones</option>
							{zones.map((z) => (
								<option key={z.id} value={z.id}>
									{z.name}
								</option>
							))}
						</select>
					</label>

					<label>
						<span>Billing Month</span>
						<input
							aria-label="Filter by billing month"
							type="month"
							value={filterMonth}
							onChange={(event) => {
								setFilterMonth(event.target.value);
								setPage(1);
							}}
						/>
					</label>

					<label>
						<span>Status</span>
						<select
							aria-label="Filter by bill status"
							value={status}
							onChange={(event) => {
								setStatus(event.target.value as "" | BillStatusFilter);
								setPage(1);
							}}
						>
							<option value="">All Statuses</option>
							<option value="Pending">Pending</option>
							<option value="Paid">Paid</option>
							<option value="Overdue">Overdue</option>
						</select>
					</label>

					{(zoneId || filterMonth || status || search) && (
						<button
							type="button"
							className="enterprise-billing-btn-secondary"
							onClick={() => {
								setZoneId("");
								setFilterMonth("");
								setStatus("");
								setSearch("");
								setPage(1);
							}}
						>
							Clear Filters
						</button>
					)}
				</div>

				{billsRequest.isLoading && !billsPage ? (
					<p role="status">Loading bills…</p>
				) : billsRequest.error ? (
					<div role="alert" className="enterprise-billing-error">
						<span>{billsRequest.error}</span>{" "}
						<button
							type="button"
							className="enterprise-billing-btn-secondary"
							onClick={billsRequest.retry}
						>
							Retry
						</button>
					</div>
				) : billsPage ? (
					<EnterpriseDataTable
						data={billsPage.items}
						columns={billColumns}
						getRowKey={(bill) => bill.id}
						page={page}
						pageSize={PAGE_SIZE}
						totalCount={billsPage.totalCount}
						sortBy={sortBy}
						sortDir={sortDir}
						isLoading={billsRequest.isLoading}
						onPageChange={setPage}
						onSortChange={(nextSortBy, nextSortDir) => {
							setSortBy(nextSortBy);
							setSortDir(nextSortDir);
							setPage(1);
						}}
					/>
				) : (
					<p role="status">No bills matched your filters.</p>
				)}
			</section>

			{/* Skipped Meters Run Modal */}
			<Modal
				isOpen={Boolean(selectedRun)}
				title={selectedRun ? `Skipped Meters — ${formatMonth(selectedRun.billingMonth)}` : "Skipped Meters"}
				onClose={() => setSelectedRun(null)}
				footer={
					<button
						type="button"
						className="enterprise-billing-btn-secondary"
						onClick={() => setSelectedRun(null)}
					>
						Close
					</button>
				}
			>
				{selectedRun && (
					<div className="enterprise-billing-skipped">
						<p>
							Run executed {formatDateTime(selectedRun.generatedAt)} by{" "}
							<strong>{selectedRun.triggeredByName ?? "System"}</strong> (
							{selectedRun.generatedCount} generated, {selectedRun.existingCount} existing,{" "}
							{selectedRun.skippedCount} skipped).
						</p>
						{selectedRun.skippedMeters.length === 0 ? (
							<p>No skipped meter details were captured for this run.</p>
						) : (
							<ul>
								{selectedRun.skippedMeters.map((m) => (
									<li key={m.meterId}>
										<strong>{m.meterNumber}:</strong> {m.reason}
									</li>
								))}
							</ul>
						)}
					</div>
				)}
			</Modal>

			{/* Bill Details Modal */}
			<Modal
				isOpen={Boolean(activeBillSummary)}
				title={
					activeBillSummary
						? `Bill Statement — ${formatMonth(activeBillSummary.billingMonth)}`
						: "Bill Statement"
				}
				onClose={() => {
					setActiveBillSummary(null);
					setBillDetails(null);
					setDetailsError("");
				}}
				footer={
					<div className="enterprise-billing-actions">
						{activeBillSummary && (
							<button
								type="button"
								className="enterprise-billing-btn-primary"
								disabled={downloadingBillId === activeBillSummary.id}
								onClick={() => void handleDownloadPdf(activeBillSummary.id)}
							>
								{downloadingBillId === activeBillSummary.id ? "Downloading…" : "Download Official PDF"}
							</button>
						)}
						<button
							type="button"
							className="enterprise-billing-btn-secondary"
							onClick={() => {
								setActiveBillSummary(null);
								setBillDetails(null);
							}}
						>
							Close
						</button>
					</div>
				}
			>
				{activeBillSummary && (
					<div className="enterprise-bill-modal-body">
						<dl className="enterprise-bill-summary-grid">
							<div>
								<dt>Customer</dt>
								<dd>{activeBillSummary.customerName}</dd>
							</div>
							<div>
								<dt>Zone &amp; Meter</dt>
								<dd>
									{activeBillSummary.zoneName ?? "Unassigned"} ·{" "}
									{activeBillSummary.meterNumber ?? "—"}
								</dd>
							</div>
							<div>
								<dt>Due Date</dt>
								<dd>{formatDate(activeBillSummary.dueDate)}</dd>
							</div>
							<div>
								<dt>Status</dt>
								<dd>
									<StatusBadge
										label={billStatusLabel[activeBillSummary.status]}
										tone={billStatusTone[activeBillSummary.status]}
									/>
								</dd>
							</div>
						</dl>

						{isLoadingDetails ? (
							<p role="status">Loading itemized bill breakdown…</p>
						) : detailsError ? (
							<p role="alert" className="enterprise-billing-error">
								{detailsError}
							</p>
						) : billDetails ? (
							<>
								<dl className="enterprise-bill-charges">
									<div>
										<dt>Consumption</dt>
										<dd>{billDetails.unitsKwh.toLocaleString("en-IN", { maximumFractionDigits: 3 })} kWh</dd>
									</div>
									<div>
										<dt>Energy Charge</dt>
										<dd>{formatMoney(billDetails.energyCharge)}</dd>
									</div>
									<div>
										<dt>Fixed Charge</dt>
										<dd>{formatMoney(billDetails.fixedCharge)}</dd>
									</div>
									<div>
										<dt>Tax</dt>
										<dd>{formatMoney(billDetails.tax)}</dd>
									</div>
									<div>
										<dt>Late Fee</dt>
										<dd>{formatMoney(billDetails.lateFee)}</dd>
									</div>
									<div className="enterprise-bill-charges__total">
										<dt>Total Payable</dt>
										<dd>{formatMoney(billDetails.amount)}</dd>
									</div>
								</dl>

								{billDetails.days.length > 0 && (
									<div className="enterprise-billing-table-wrap">
										<h4>Daily Meter Breakdown</h4>
										<table className="enterprise-billing-mini-table">
											<thead>
												<tr>
													<th>Date</th>
													<th>Reading (kWh)</th>
													<th>Usage (kWh)</th>
													<th>Cost</th>
												</tr>
											</thead>
											<tbody>
												{billDetails.days.slice(0, 31).map((day) => (
													<tr key={day.date}>
														<td>{formatDate(day.date)}</td>
														<td>{day.reading.toLocaleString("en-IN", { maximumFractionDigits: 3 })}</td>
														<td>{day.consumption.toLocaleString("en-IN", { maximumFractionDigits: 3 })}</td>
														<td>{formatMoney(day.cost)}</td>
													</tr>
												))}
											</tbody>
										</table>
									</div>
								)}
							</>
						) : null}
					</div>
				)}
			</Modal>
		</section>
	);
}
