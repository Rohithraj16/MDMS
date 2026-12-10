import { useEffect, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { useToast } from "../../../components/common/ToastContext";
import { getErrorMessage } from "../../../services/http";
import { AnalyticsLineChart } from "../../../shared/components/AnalyticsCharts";
import PageHeader from "../../../shared/components/PageHeader";
import {
	downloadMeterReportCsv,
	downloadMeterReportPdf,
	getMeterReadings,
	getMeters,
} from "../services/billingApi";
import type {
	MeterListItemDto,
	MeterReadingDto,
	MeterReadingRange,
} from "../types/billing";
import type { PagedResultDto } from "../types/common";
import { useActiveCustomerId } from "../hooks/useActiveCustomerId";
import { formatDateTime } from "../../../services/clientPolicy";
import "./MeterDataPage.css";

interface MeterReadingsData {
	meter: MeterListItemDto;
	meters: MeterListItemDto[];
	readings: PagedResultDto<MeterReadingDto>;
}

const periods: { value: MeterReadingRange; label: string }[] = [
	{ value: "day", label: "Day" },
	{ value: "week", label: "Week" },
	{ value: "month", label: "Month" },
	{ value: "year", label: "Year" },
];

function getPeriodRange(period: MeterReadingRange): { from: string; to: string } {
	const toDate = new Date();
	const fromDate = new Date(toDate);
	if (period === "week") fromDate.setDate(toDate.getDate() - 6);
	else if (period === "month") fromDate.setDate(1);
	else if (period === "year") fromDate.setMonth(0, 1);
	return {
		from: fromDate.toISOString().slice(0, 10),
		to: toDate.toISOString().slice(0, 10),
	};
}

function formatTimestamp(value: string, range: MeterReadingRange) {
	const date = new Date(value);
	return range === "day"
		? date.toLocaleTimeString("en-IN", { hour: "2-digit", minute: "2-digit" })
		: date.toLocaleDateString("en-IN", { day: "2-digit", month: "short" });
}

function formatReadingTimestamp(value: string) {
	return new Date(value).toLocaleString("en-IN", {
		day: "numeric",
		month: "short",
		hour: "numeric",
		minute: "2-digit",
	});
}

export default function MeterDataPage() {
	const { error: toastError, success: toastSuccess } = useToast();
	const [searchParams] = useSearchParams();
	const userId = useActiveCustomerId();
	const [period, setPeriod] = useState<MeterReadingRange>("week");
	const [selectedMeterId, setSelectedMeterId] = useState(() => searchParams.get("meterId") ?? "");
	const [downloading, setDownloading] = useState(false);
	const [requestState, setRequestState] = useState<{
		key: string;
		data: MeterReadingsData | null;
		error: string;
		loading: boolean;
	}>({ key: "", data: null, error: "", loading: true });
	const [attempt, setAttempt] = useState(0);
	const [lastSyncedAt, setLastSyncedAt] = useState<string | null>(null);
	const requestKey = `${userId ?? ""}:${period}:${selectedMeterId}:${attempt}`;
	const isCurrentRequest = requestState.key === requestKey;
	const data = isCurrentRequest ? requestState.data : null;
	const loading = Boolean(userId) && (!isCurrentRequest || requestState.loading);
	const error = userId
		? isCurrentRequest
			? requestState.error
			: ""
		: "A signed-in end-user account is required to load meter data.";

	useEffect(() => {
		const controller = new AbortController();
		if (!userId) {
			return () => controller.abort();
		}

		getMeters(1, 100, controller.signal)
			.then(async (metersResult) => {
				const metersList = metersResult.items;
				const meter =
					(selectedMeterId
						? metersList.find((item) => item.id === selectedMeterId)
						: undefined) ??
					metersList.find((item) => item.lastReadingAt !== null) ??
					metersList[0];
				if (!meter) return null;

				const readings = await getMeterReadings(
					meter.id,
					period,
					controller.signal,
				);
				return { meter, meters: metersList, readings };
			})
			.then((result) => {
				if (!controller.signal.aborted) {
					setLastSyncedAt(new Date().toISOString());
					setRequestState({
						key: requestKey,
						data: result,
						error: "",
						loading: false,
					});
				}
			})
			.catch((err: unknown) => {
				if (!controller.signal.aborted) {
					setRequestState({
						key: requestKey,
						data: null,
						error: getErrorMessage(err),
						loading: false,
					});
				}
			});
		return () => controller.abort();
	}, [attempt, period, requestKey, selectedMeterId, userId]);

	useEffect(() => {
		if (!userId) return;
		const timer = window.setInterval(() => setAttempt((value) => value + 1), 10_000);
		return () => window.clearInterval(timer);
	}, [userId]);

	const activeMeterId = data?.meter.id ?? "";
	const meters = data?.meters ?? [];
	const readings = data?.readings.items ?? [];
	const chartReadings = readings.filter(
		(reading): reading is MeterReadingDto & { difference: number } =>
			reading.difference !== null,
	);

	async function handleExport(kind: "csv" | "pdf") {
		if (!activeMeterId) return;
		setDownloading(true);
		try {
			const { from, to } = getPeriodRange(period);
			if (kind === "csv") {
				await downloadMeterReportCsv(activeMeterId, from, to);
				toastSuccess("Meter report CSV downloaded.");
			} else {
				await downloadMeterReportPdf(activeMeterId, from, to);
				toastSuccess("Meter report PDF downloaded.");
			}
		} catch (err: unknown) {
			toastError(getErrorMessage(err));
		} finally {
			setDownloading(false);
		}
	}

	return (
		<section className="meter-data-page">
			<PageHeader
				title="Meter data"
				subtitle={
					data
						? `Detailed consumption for meter ${data.meter.meterNumber}.${lastSyncedAt ? ` Last synced ${formatDateTime(lastSyncedAt)}.` : ""}`
						: "Review readings recorded for your meter."
				}
				actions={
					activeMeterId ? (
						<div style={{ display: "flex", gap: "8px", flexWrap: "wrap", alignItems: "center" }}>
							{meters.length > 1 && (
								<select
									aria-label="Select meter"
									value={activeMeterId}
									onChange={(e) => setSelectedMeterId(e.target.value)}
								>
									{meters.map((m) => (
										<option key={m.id} value={m.id}>
											{m.meterNumber}
										</option>
									))}
								</select>
							)}
							<button
								type="button"
								disabled={downloading}
								onClick={() => void handleExport("csv")}
							>
								Export CSV
							</button>
							<button
								type="button"
								disabled={downloading}
								onClick={() => void handleExport("pdf")}
							>
								Download PDF
							</button>
						</div>
					) : undefined
				}
			/>
			<section className="meter-chart-card" aria-label="Meter consumption">
				<div className="meter-chart-head">
					<div>
						<h2>Consumption history</h2>
						<p>Consumption per reading interval for the selected period</p>
					</div>
					<div className="meter-periods" role="group" aria-label="Select meter data period">
						{periods.map((item) => (
							<button
								key={item.value}
								type="button"
								aria-pressed={period === item.value}
								className={period === item.value ? "is-active" : ""}
								onClick={() => setPeriod(item.value)}
							>
								{item.label}
							</button>
						))}
					</div>
				</div>
				{loading ? (
					<p className="meter-data-state" role="status">Loading meter data…</p>
				) : error ? (
					<div className="meter-data-error" role="alert">
						<span>{error}</span>
						<button type="button" onClick={() => setAttempt((value) => value + 1)}>
							Try again
						</button>
					</div>
				) : !data ? (
					<p className="meter-data-state">No meter is associated with this customer.</p>
				) : chartReadings.length === 0 ? (
					<p className="meter-data-state">No readings are available for this period.</p>
				) : (
					<>
						<div className="meter-chart-legend">
							<span><i className="legend-current" /> Consumption (kWh)</span>
						</div>
						<AnalyticsLineChart
							title={`Meter ${data.meter.meterNumber} consumption`}
							labels={chartReadings.map((reading) => formatTimestamp(reading.timestamp, period))}
							datasets={[
								{
									label: "Consumption",
									values: chartReadings.map((reading) => reading.difference),
								},
							]}
							unit="kWh"
						/>
					</>
				)}
			</section>
			<section className="meter-reading-card">
				<div className="meter-reading-head">
					<h2>Reading history</h2>
					<span>
						Showing {readings.length} of {data?.readings.totalCount ?? 0} records
					</span>
				</div>
				<div className="meter-reading-table-wrap">
					<table className="meter-reading-table">
						<thead>
							<tr>
								<th>Date / time</th>
								<th>Meter reading (kWh)</th>
								<th>Consumption (kWh)</th>
								<th>Notes</th>
							</tr>
						</thead>
						<tbody>
							{loading ? (
								<tr><td colSpan={4}>Loading readings…</td></tr>
							) : error ? (
								<tr><td colSpan={4}>Unable to load meter readings.</td></tr>
							) : readings.length > 0 ? (
								readings.map((reading) => (
									<tr key={reading.timestamp}>
										<td>{formatReadingTimestamp(reading.timestamp)}</td>
										<td>{reading.value.toLocaleString("en-IN", { maximumFractionDigits: 2 })}</td>
										<td>{reading.difference?.toFixed(2) ?? "—"}</td>
										<td>{reading.notes ?? "—"}</td>
									</tr>
								))
							) : (
								<tr><td colSpan={4}>No readings found for this period.</td></tr>
							)}
						</tbody>
					</table>
				</div>
			</section>
		</section>
	);
}
