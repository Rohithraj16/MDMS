import { useEffect, useState } from "react";
import { useToast } from "../../../components/common/ToastContext";
import { useAuth } from "../../../context";
import { getErrorMessage } from "../../../services/http";
import PageHeader from "../../../shared/components/PageHeader";
import { useDevSession } from "../../../shared/session/DevSession";
import {
	downloadMeterReportCsv,
	downloadMeterReportPdf,
	getMeterData,
} from "../services/billingApi";
import type { MeterData, MeterDataPeriod, MeterUsagePoint } from "../types/billing";
import "./MeterDataPage.css";

const periods: { value: MeterDataPeriod; label: string }[] = [
	{ value: "day", label: "Day" },
	{ value: "week", label: "Week" },
	{ value: "month", label: "Month" },
	{ value: "year", label: "Year" },
];

function getLine(points: MeterUsagePoint[], max: number) {
	if (points.length === 0) return "";
	return points
		.map((point, index) => {
			const x = points.length === 1 ? 400 : 24 + (index / (points.length - 1)) * 752;
			const y = 220 - (point.consumptionKwh / max) * 190;
			return `${x},${y}`;
		})
		.join(" ");
}

function getPeriodRange(period: MeterDataPeriod): { from: string; to: string } {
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

export default function MeterDataPage() {
	const { user } = useAuth();
	const { session: devSession } = useDevSession();
	const { error: toastError, success: toastSuccess } = useToast();
	const userId = devSession?.role === "end-user" ? devSession.userId : user?.id ?? null;

	const [period, setPeriod] = useState<MeterDataPeriod>("week");
	const [meters, setMeters] = useState<{ id: string; meterNumber: string }[]>([]);
	const [selectedMeterId, setSelectedMeterId] = useState<string>("");
	const [data, setData] = useState<MeterData | null>(null);
	const [loading, setLoading] = useState(true);
	const [error, setError] = useState("");
	const [downloading, setDownloading] = useState(false);
	const [attempt, setAttempt] = useState(0);

	useEffect(() => {
		if (!userId) {
			setLoading(false);
			setError("A signed-in customer account is required to load meter data.");
			return;
		}

		const controller = new AbortController();
		setLoading(true);
		setError("");
		getMeterData(userId, period, selectedMeterId || undefined, controller.signal)
			.then((result) => {
				setMeters(result.meters);
				if (result.meterId && !selectedMeterId) {
					setSelectedMeterId(result.meterId);
				}
				setData(result.data);
			})
			.catch((err: unknown) => {
				if (!controller.signal.aborted) setError(getErrorMessage(err));
			})
			.finally(() => {
				if (!controller.signal.aborted) setLoading(false);
			});
		return () => controller.abort();
	}, [period, attempt, userId, selectedMeterId]);

	const activeMeterId = selectedMeterId || meters[0]?.id || "";
	const max = data
		? Math.max(1, ...data.current.map((point) => point.consumptionKwh))
		: 1;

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
						? `Detailed consumption for meter ${data.meterNumber}.`
						: "View your energy consumption and recorded readings."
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

			<section className="meter-chart-card" aria-label="Consumption overview">
				<div className="meter-chart-head">
					<div>
						<h2>Consumption trend</h2>
						<p>Aggregated consumption for the selected period</p>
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
					<p className="meter-data-state" role="status">
						Loading meter data…
					</p>
				) : error ? (
					<div className="meter-data-error" role="alert">
						<span>{error}</span>
						<button type="button" onClick={() => setAttempt((value) => value + 1)}>
							Try again
						</button>
					</div>
				) : data && data.current.length > 0 ? (
					<>
						<div className="meter-chart-wrap">
							<svg
								className="meter-chart"
								viewBox="0 0 800 260"
								role="img"
								aria-label={`Line chart showing consumption over ${period}`}
								preserveAspectRatio="none"
							>
								{[30, 90, 150, 210].map((y) => (
									<line key={y} x1="24" x2="776" y1={y} y2={y} className="meter-chart-grid" />
								))}
								<polyline
									points={getLine(data.current, max)}
									className="meter-chart-line meter-chart-line--current"
								/>
								{data.current.map((point, index) => {
									const x =
										data.current.length === 1
											? 400
											: 24 + (index / (data.current.length - 1)) * 752;
									const y = 220 - (point.consumptionKwh / max) * 190;
									return (
										<circle key={point.label} cx={x} cy={y} r="3.5" className="meter-chart-point">
											<title>{`${point.label}: ${point.consumptionKwh} kWh`}</title>
										</circle>
									);
								})}
							</svg>
						</div>
						<div className="meter-chart-axis">
							<span>{data.current[0]?.label}</span>
							<span>{data.current[Math.floor(data.current.length / 2)]?.label}</span>
							<span>{data.current.at(-1)?.label}</span>
							<span>kWh</span>
						</div>
					</>
				) : (
					<p className="meter-data-state">No consumption readings recorded for this period.</p>
				)}
			</section>

			<section className="meter-reading-card">
				<div className="meter-reading-head">
					<h2>Reading history</h2>
					<span>{data?.previous.length ?? 0} records</span>
				</div>
				<div className="meter-reading-table-wrap">
					<table className="meter-reading-table">
						<thead>
							<tr>
								<th>Timestamp</th>
								<th>Meter reading (kWh)</th>
								<th>Consumption (kWh)</th>
								<th>Notes</th>
							</tr>
						</thead>
						<tbody>
							{loading ? (
								<tr>
									<td colSpan={4}>Loading readings…</td>
								</tr>
							) : data && data.previous.length > 0 ? (
								data.previous.map((point, idx) => (
									<tr key={`${point.label}-${idx}`}>
										<td>{point.label}</td>
										<td>{point.readingKwh.toLocaleString("en-IN", { maximumFractionDigits: 3 })}</td>
										<td>{point.consumptionKwh.toFixed(3)}</td>
										<td>{point.notes}</td>
									</tr>
								))
							) : (
								<tr>
									<td colSpan={4}>No individual meter readings found for this period.</td>
								</tr>
							)}
						</tbody>
					</table>
				</div>
			</section>
		</section>
	);
}
