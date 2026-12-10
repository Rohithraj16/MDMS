import { useEffect, useState } from "react";
import { Link, useParams } from "react-router-dom";
import { useToast } from "../../../components/common/ToastContext";
import { getErrorMessage } from "../../../services/http";
import DataTable, { type DataTableColumn } from "../../../shared/components/DataTable";
import EmptyState from "../../../shared/components/EmptyState";
import PageHeader from "../../../shared/components/PageHeader";
import StatCard from "../../../shared/components/StatCard";
import StatusBadge, { type StatusBadgeTone } from "../../../shared/components/StatusBadge";
import Tabs, { type TabItem } from "../../../shared/components/Tabs";
import {
	exportEnterpriseMeterReportCsv,
	exportEnterpriseMeterReportPdf,
	getEnterpriseMeterReadings,
	getEnterpriseMeterReport,
	getEnterpriseMeterStatusHistory,
	getMeterById,
	updateMeterStatus,
	type EnterpriseMeterDetails,
	type EnterpriseMeterReadingItem,
	type EnterpriseMeterReportDto,
	type EnterpriseMeterStatusHistoryItem,
	type MeterStatusValue,
} from "../services/enterpriseApi";
import { formatDateTime } from "../../../services/clientPolicy";
import Modal from "../../../shared/pages/Modal";
import "../../zone/pages/MeterDetailsPage.css";

type ReadingRange = "day" | "week" | "month" | "year";

function getReportDateRange(range: ReadingRange): { from: string; to: string } {
	const to = new Date();
	const from = new Date(to);
	const daysBack = range === "day" ? 1 : range === "week" ? 6 : range === "month" ? 29 : 364;
	from.setDate(to.getDate() - daysBack);
	const fmt = (d: Date) =>
		`${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
	return { from: fmt(from), to: fmt(to) };
}

const rangeTabs: TabItem<ReadingRange>[] = [
	{ value: "day", label: "Day" },
	{ value: "week", label: "Week" },
	{ value: "month", label: "Month" },
	{ value: "year", label: "Year" },
];

const statusTones: Record<MeterStatusValue, StatusBadgeTone> = {
	Active: "active",
	Inactive: "inactive",
	Faulty: "maintenance",
	Retired: "inactive",
};

const readingColumns: DataTableColumn<EnterpriseMeterReadingItem>[] = [
	{
		key: "timestamp",
		header: "Timestamp",
		render: (row) =>
			new Date(row.timestamp).toLocaleString("en-IN", {
				day: "numeric",
				month: "short",
				year: "numeric",
				hour: "2-digit",
				minute: "2-digit",
			}),
	},
	{
		key: "value",
		header: "Reading (kWh)",
		render: (row) => `${row.value.toLocaleString("en-IN", { maximumFractionDigits: 3 })} kWh`,
	},
	{
		key: "difference",
		header: "Usage Delta",
		render: (row) =>
			row.difference !== null
				? `${row.difference.toLocaleString("en-IN", { maximumFractionDigits: 3 })} kWh`
				: "—",
	},
	{
		key: "notes",
		header: "Source / Notes",
		render: (row) => row.notes ?? "Recorded",
	},
];

export default function MeterDetailsPage() {
	const { meterId = "" } = useParams<{ meterId: string }>();
	const { error: toastError, success: toastSuccess } = useToast();

	const [range, setRange] = useState<ReadingRange>("month");
	const [refreshKey, setRefreshKey] = useState(0);
	const [exporting, setExporting] = useState<"csv" | "pdf" | null>(null);
	const [history, setHistory] = useState<EnterpriseMeterStatusHistoryItem[]>([]);
	const [statusModalTarget, setStatusModalTarget] = useState<"Active" | "Inactive" | null>(null);
	const [statusReason, setStatusReason] = useState("");
	const [statusError, setStatusError] = useState("");
	const [isUpdatingStatus, setIsUpdatingStatus] = useState(false);

	const [loadState, setLoadState] = useState<{
		key: string;
		meter: EnterpriseMeterDetails | null;
		readings: EnterpriseMeterReadingItem[];
		report: EnterpriseMeterReportDto | null;
		error: string | null;
	}>({ key: "", meter: null, readings: [], report: null, error: null });

	const requestKey = `${meterId}|${range}|${refreshKey}`;
	const isLoading = Boolean(meterId) && loadState.key !== requestKey;
	const meter = loadState.key === requestKey ? loadState.meter : null;
	const readings = loadState.key === requestKey ? loadState.readings : [];
	const report = loadState.key === requestKey ? loadState.report : null;
	const loadError = loadState.key === requestKey ? loadState.error : null;

	useEffect(() => {
		if (!meterId) return;
		const controller = new AbortController();
		const { from, to } = getReportDateRange(range);
		Promise.all([
			getMeterById(meterId, controller.signal),
			getEnterpriseMeterReadings(meterId, range, 1, 50, controller.signal),
			getEnterpriseMeterReport(meterId, from, to, controller.signal),
		])
			.then(([meterData, readingsPage, reportData]) => {
				if (!controller.signal.aborted) {
					setLoadState({
						key: requestKey,
						meter: meterData,
						readings: readingsPage.items,
						report: reportData,
						error: null,
					});
				}
			})
			.catch((err: unknown) => {
				if (!controller.signal.aborted) {
					setLoadState({
						key: requestKey,
						meter: null,
						readings: [],
						report: null,
						error: getErrorMessage(err),
					});
				}
			});
		getEnterpriseMeterStatusHistory(meterId, controller.signal)
			.then((items) => {
				if (!controller.signal.aborted) setHistory(items);
			})
			.catch(() => undefined);
		return () => controller.abort();
	}, [meterId, range, requestKey]);

	async function handleExport(format: "csv" | "pdf") {
		if (!meterId) return;
		setExporting(format);
		const fallbackRange = getReportDateRange(range);
		const from = report?.fromDate ?? fallbackRange.from;
		const to = report?.toDate ?? fallbackRange.to;
		try {
			if (format === "csv") {
				await exportEnterpriseMeterReportCsv(meterId, from, to);
				toastSuccess("Meter report CSV downloaded.");
			} else {
				await exportEnterpriseMeterReportPdf(meterId, from, to);
				toastSuccess("Meter report PDF downloaded.");
			}
		} catch (err: unknown) {
			toastError(getErrorMessage(err));
		} finally {
			setExporting(null);
		}
	}

	async function handleStatusConfirm() {
		if (!meter || !statusModalTarget || isUpdatingStatus) return;
		if (statusModalTarget === "Inactive" && statusReason.trim().length < 3) {
			setStatusError("Please provide a deactivation reason (at least 3 characters).");
			return;
		}
		setStatusError("");
		setIsUpdatingStatus(true);
		try {
			await updateMeterStatus(
				meter.id,
				statusModalTarget,
				statusModalTarget === "Inactive" ? statusReason.trim() : undefined,
			);
			toastSuccess(`Meter ${meter.meterNumber} updated to ${statusModalTarget}.`);
			setStatusModalTarget(null);
			setStatusReason("");
			setRefreshKey((k) => k + 1);
		} catch (err: unknown) {
			const msg = getErrorMessage(err);
			setStatusError(msg);
			toastError(msg);
		} finally {
			setIsUpdatingStatus(false);
		}
	}

	return (
		<section className="meter-details">
			<PageHeader
				title={meter ? `Meter ${meter.meterNumber}` : "Meter Details"}
				subtitle="Meter configuration, assigned customer, zone and consumption readings."
				actions={
					<div style={{ display: "flex", gap: "10px", alignItems: "center", flexWrap: "wrap" }}>
						{meter && (
							<>
								{meter.status !== "Retired" && (
									<button
										type="button"
										className="zones-inline-btn"
										onClick={() => {
											setStatusReason("");
											setStatusError("");
											setStatusModalTarget(meter.status === "Active" ? "Inactive" : "Active");
										}}
									>
										{meter.status === "Active" ? "Deactivate Meter" : "Activate Meter"}
									</button>
								)}
								<button
									type="button"
									className="zones-inline-btn"
									disabled={exporting !== null}
									onClick={() => void handleExport("csv")}
								>
									{exporting === "csv" ? "Exporting…" : "Meter Report CSV"}
								</button>
								<button
									type="button"
									className="zones-inline-btn"
									disabled={exporting !== null}
									onClick={() => void handleExport("pdf")}
								>
									{exporting === "pdf" ? "Exporting…" : "Meter Report PDF"}
								</button>
							</>
						)}
						<Link className="meter-details__back-link" to="/enterprise/meters">
							← Back to Meters
						</Link>
					</div>
				}
			/>

			{!meterId ? (
				<p className="meter-details__error" role="alert">
					Meter ID is missing from this address.
				</p>
			) : isLoading ? (
				<p className="meter-details__message" role="status">
					Loading meter details…
				</p>
			) : loadError || !meter ? (
				<div className="meter-details__error" role="alert">
					<span>{loadError ?? "Meter not found."}</span>{" "}
					<button
						type="button"
						className="zones-inline-btn"
						onClick={() => setRefreshKey((k) => k + 1)}
					>
						Retry
					</button>
				</div>
			) : (
				<>
					<div className="meter-details__grid">
						<section className="meter-details__card" aria-labelledby="ent-meter-info-title">
							<h2 id="ent-meter-info-title">Meter information</h2>
							<dl>
								<div>
									<dt>Meter Number</dt>
									<dd>{meter.meterNumber}</dd>
								</div>
								<div>
									<dt>Status</dt>
									<dd>
										<StatusBadge label={meter.status} tone={statusTones[meter.status]} />
									</dd>
								</div>
								<div>
									<dt>Tariff Category</dt>
									<dd>{meter.tariffCategory}</dd>
								</div>
								<div>
									<dt>Installed Date</dt>
									<dd>
										{new Date(meter.installedDate).toLocaleDateString("en-IN", {
											day: "numeric",
											month: "short",
											year: "numeric",
										})}
									</dd>
								</div>
								<div>
									<dt>Zone</dt>
									<dd>
										<Link className="meter-details__back-link" to={`/enterprise/zones/${encodeURIComponent(meter.zoneId)}`}>
											{meter.zoneName}
										</Link>
									</dd>
								</div>
								<div>
									<dt>Current Reading</dt>
									<dd>{meter.lastReading.toLocaleString("en-IN")} kWh</dd>
								</div>
								<div>
									<dt>Last Updated</dt>
									<dd>
										{meter.lastReadingAt
											? new Date(meter.lastReadingAt).toLocaleString("en-IN")
											: "—"}
									</dd>
								</div>
								{meter.deactivatedReason && (
									<div>
										<dt>Deactivation Reason</dt>
										<dd>{meter.deactivatedReason}</dd>
									</div>
								)}
								{meter.deactivatedAt && (
									<div>
										<dt>Deactivated At</dt>
										<dd>{formatDateTime(meter.deactivatedAt)}</dd>
									</div>
								)}
							</dl>
						</section>

						<section className="meter-details__card" aria-labelledby="ent-meter-customer-title">
							<h2 id="ent-meter-customer-title">Assigned customer &amp; zone</h2>
							<dl>
								<div>
									<dt>Customer</dt>
									<dd>{meter.ownerName}</dd>
								</div>
								<div>
									<dt>Service Zone</dt>
									<dd>{meter.zoneName}</dd>
								</div>
							</dl>
							<Link
								className="meter-details__customers-link"
								to={`/enterprise/zones/${encodeURIComponent(meter.zoneId)}`}
							>
								View {meter.zoneName} Zone details →
							</Link>
						</section>
					</div>

					{report && (
						<section
							style={{
								display: "grid",
								gridTemplateColumns: "repeat(auto-fit, minmax(200px, 1fr))",
								gap: "16px",
								marginTop: "18px",
							}}
							aria-label="Meter consumption summary"
						>
							<StatCard
								label="Period Consumption"
								value={`${report.totalConsumptionKwh.toLocaleString("en-IN", { maximumFractionDigits: 2 })} kWh`}
								description={`${report.fromDate} to ${report.toDate}`}
								icon="⚡"
								accent="blue"
							/>
							<StatCard
								label="Average Daily Usage"
								value={`${report.averageDailyKwh.toLocaleString("en-IN", { maximumFractionDigits: 2 })} kWh`}
								description="Reported period average"
								icon="📊"
								accent="green"
							/>
							<StatCard
								label="Peak Daily Usage"
								value={`${report.peakDailyKwh.toLocaleString("en-IN", { maximumFractionDigits: 2 })} kWh`}
								description="Peak daily consumption"
								icon="📈"
								accent="orange"
							/>
						</section>
					)}

					<section className="meter-details__card" style={{ marginTop: "18px" }}>
						<div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", flexWrap: "wrap", gap: "12px", marginBottom: "14px" }}>
							<h2 style={{ margin: 0 }}>Meter Readings</h2>
							<Tabs items={rangeTabs} value={range} onChange={setRange} ariaLabel="Reading range" />
						</div>
						{readings.length === 0 ? (
							<EmptyState
								title="No readings in this period"
								description="Try selecting a wider time range."
							/>
						) : (
							<DataTable
								data={readings}
								columns={readingColumns}
								getRowKey={(row) => `${row.timestamp}-${row.value}`}
								pageSize={10}
							/>
						)}
					</section>

					{history.length > 0 && (
						<section className="meter-details__card" style={{ marginTop: "18px" }} aria-labelledby="ent-meter-history-title">
							<h2 id="ent-meter-history-title">Status &amp; Audit History</h2>
							<ul style={{ margin: 0, paddingLeft: "18px", display: "grid", gap: "8px" }}>
								{history.map((entry) => (
									<li key={entry.id}>
										<strong>{entry.action}</strong> — {entry.details}{" "}
										<span style={{ color: "var(--text-secondary)", fontSize: "0.85em" }}>
											({entry.actorName} · {formatDateTime(entry.timestamp)})
										</span>
									</li>
								))}
							</ul>
						</section>
					)}

					<Modal
						isOpen={Boolean(statusModalTarget)}
						title={
							statusModalTarget === "Inactive"
								? `Deactivate meter "${meter.meterNumber}"?`
								: `Activate meter "${meter.meterNumber}"?`
						}
						onClose={() => {
							if (!isUpdatingStatus) {
								setStatusModalTarget(null);
								setStatusReason("");
								setStatusError("");
							}
						}}
						footer={
							<div style={{ display: "flex", gap: "10px", justifyContent: "flex-end" }}>
								<button
									type="button"
									className="zones-cancel-button"
									disabled={isUpdatingStatus}
									onClick={() => {
										setStatusModalTarget(null);
										setStatusReason("");
										setStatusError("");
									}}
								>
									Cancel
								</button>
								<button
									type="button"
									className="zones-submit-button"
									disabled={isUpdatingStatus}
									onClick={() => void handleStatusConfirm()}
								>
									{isUpdatingStatus
										? "Saving…"
										: statusModalTarget === "Inactive"
											? "Deactivate"
											: "Activate"}
								</button>
							</div>
						}
					>
						{statusModalTarget === "Inactive" ? (
							<>
								<p style={{ marginTop: 0 }}>Provide an operational reason before deactivating this meter.</p>
								<label style={{ display: "grid", gap: "6px", fontWeight: 600 }}>
									Deactivation Reason *
									<textarea
										rows={3}
										value={statusReason}
										onChange={(e) => {
											setStatusReason(e.target.value);
											if (statusError) setStatusError("");
										}}
									/>
								</label>
							</>
						) : (
							<p style={{ marginTop: 0 }}>Activating this meter restores billing and reading workflows.</p>
						)}
						{statusError && (
							<p role="alert" style={{ color: "var(--danger-text)", marginBottom: 0 }}>
								{statusError}
							</p>
						)}
					</Modal>
				</>
			)}
		</section>
	);
}
