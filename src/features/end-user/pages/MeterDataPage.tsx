import { useEffect, useState } from "react";
import { getErrorMessage } from "../../../services/http";
import PageHeader from "../../../shared/components/PageHeader";
import { getMeterReadings, getMeters } from "../services/billingApi";
import type {
	MeterListItemDto,
	MeterReadingDto,
	MeterReadingRange,
} from "../types/billing";
import type { PagedResultDto } from "../types/common";
import { useActiveCustomerId } from "../hooks/useActiveCustomerId";
import "./MeterDataPage.css";

interface MeterReadingsData {
	meter: MeterListItemDto;
	readings: PagedResultDto<MeterReadingDto>;
}

const periods: { value: MeterReadingRange; label: string }[] = [
	{ value: "day", label: "Day" },
	{ value: "week", label: "Week" },
	{ value: "month", label: "Month" },
];

function getLine(points: MeterReadingDto[], max: number) {
	return points.map((point, index) => {
		const x = points.length === 1 ? 400 : 24 + (index / (points.length - 1)) * 752;
		const consumption = point.difference ?? 0;
		const y = 220 - (consumption / max) * 190;
		return `${x},${y}`;
	}).join(" ");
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
	const userId = useActiveCustomerId();
	const [period, setPeriod] = useState<MeterReadingRange>("week");
	const [requestState, setRequestState] = useState<{
		key: string;
		data: MeterReadingsData | null;
		error: string;
		loading: boolean;
	}>({ key: "", data: null, error: "", loading: true });
	const [attempt, setAttempt] = useState(0);
	const requestKey = `${userId ?? ""}:${period}:${attempt}`;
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
			.then(async (meters) => {
				const meter =
					meters.items.find((item) => item.lastReadingAt !== null) ??
					meters.items[0];
				if (!meter) return null;

				const readings = await getMeterReadings(
					meter.id,
					period,
					controller.signal,
				);
				return { meter, readings };
			})
			.then((result) => {
				if (!controller.signal.aborted) {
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
	}, [attempt, period, requestKey, userId]);

	const readings = data?.readings.items ?? [];
	const max = Math.max(
		1,
		...readings.map((reading) => reading.difference ?? 0),
	);

	return (
		<section className="meter-data-page">
			<PageHeader
				title="Meter data"
				subtitle={
					data
						? `Detailed consumption for meter ${data.meter.meterNumber}.`
						: "Review readings recorded for your meter."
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
				) : readings.length === 0 ? (
					<p className="meter-data-state">No readings are available for this period.</p>
				) : (
					<>
						<div className="meter-chart-legend">
							<span><i className="legend-current" /> Consumption (kWh)</span>
						</div>
						<div className="meter-chart-wrap">
							<svg
								className="meter-chart"
								viewBox="0 0 800 260"
								role="img"
								aria-label={`Meter consumption over ${period}`}
								preserveAspectRatio="none"
							>
								{[30, 90, 150, 210].map((y) => (
									<line key={y} x1="24" x2="776" y1={y} y2={y} className="meter-chart-grid" />
								))}
								<polyline
									points={getLine(readings, max)}
									className="meter-chart-line meter-chart-line--current"
								/>
								{readings.map((reading, index) => {
									const x = readings.length === 1 ? 400 : 24 + (index / (readings.length - 1)) * 752;
									const y = 220 - ((reading.difference ?? 0) / max) * 190;
									return <circle key={reading.timestamp} cx={x} cy={y} r="3.5" className="meter-chart-point" />;
								})}
							</svg>
						</div>
						<div className="meter-chart-axis">
							<span>{formatTimestamp(readings[0].timestamp, period)}</span>
							<span>{formatTimestamp(readings[Math.floor(readings.length / 2)].timestamp, period)}</span>
							<span>{formatTimestamp(readings[readings.length - 1].timestamp, period)}</span>
							<span>kWh</span>
						</div>
					</>
				)}
			</section>
			<section className="meter-reading-card">
				<div className="meter-reading-head">
					<h2>Reading history</h2>
					<span>{data?.readings.totalCount ?? 0} records</span>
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
