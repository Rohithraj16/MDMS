import { useEffect, useState } from "react";
import { getErrorMessage } from "../../../services/http";
import DataTable, { type DataTableColumn } from "../../../shared/components/DataTable";
import PageHeader from "../../../shared/components/PageHeader";
import StatCard from "../../../shared/components/StatCard";
import { useActiveZoneId } from "../hooks/useActiveZoneId";
import { getMeters } from "../services/metersApi";
import { getZoneTrend } from "../services/zoneApi";
import type { MeterListItemDto } from "../types/Meter";
import type { PagedResultDto } from "../types/common";
import type { MeterUsageSummaryDto, ZoneTrendDto } from "../types/Zone";
import "./ReportsPage.css";

function localDate(value: Date): string {
	const year = value.getFullYear();
	const month = String(value.getMonth() + 1).padStart(2, "0");
	const day = String(value.getDate()).padStart(2, "0");
	return `${year}-${month}-${day}`;
}

function formatKwh(value: number | null): string {
	return value === null
		? "—"
		: `${value.toLocaleString("en-IN", { maximumFractionDigits: 2 })} kWh`;
}

const meterColumns: DataTableColumn<MeterUsageSummaryDto>[] = [
	{ key: "meterNumber", header: "Meter number" },
	{
		key: "totalKwh",
		header: "Total usage",
		render: (meter) => formatKwh(meter.totalKwh),
	},
	{
		key: "averageDailyKwh",
		header: "Daily average",
		render: (meter) => formatKwh(meter.averageDailyKwh),
	},
	{
		key: "peakDailyKwh",
		header: "Peak daily usage",
		render: (meter) => formatKwh(meter.peakDailyKwh),
	},
];

export default function ReportsPage() {
	const zoneId = useActiveZoneId();
	const [metersResult, setMetersResult] = useState<{
		zoneId: string;
		data?: PagedResultDto<MeterListItemDto>;
		error?: string;
	} | null>(null);
	const [meterId, setMeterId] = useState("");
	const [toDate, setToDate] = useState(() => localDate(new Date()));
	const [fromDate, setFromDate] = useState(() => {
		const date = new Date();
		date.setDate(date.getDate() - 6);
		return localDate(date);
	});
	const [reportResult, setReportResult] = useState<{
		key: string;
		data?: ZoneTrendDto;
		error?: string;
	}>({ key: "" });

	useEffect(() => {
		if (!zoneId) return;
		const controller = new AbortController();
		getMeters({ zoneId, page: 1, pageSize: 100 }, controller.signal)
			.then((data) => {
				if (!controller.signal.aborted) {
					setMetersResult({ zoneId, data });
				}
			})
			.catch((error: unknown) => {
				if (!controller.signal.aborted) {
					setMetersResult({ zoneId, error: getErrorMessage(error) });
				}
			});
		return () => controller.abort();
	}, [zoneId]);

	const rangeError =
		fromDate && toDate && fromDate > toDate
			? "The start date must be on or before the end date."
			: "";
	const reportKey =
		zoneId && fromDate && toDate && !rangeError
			? `${zoneId}-${fromDate}-${toDate}-${meterId}`
			: "";
	const report =
		reportResult.key === reportKey ? (reportResult.data ?? null) : null;
	const reportError =
		reportResult.key === reportKey ? (reportResult.error ?? "") : "";
	const isLoadingReport = Boolean(reportKey) && reportResult.key !== reportKey;
	const meters = metersResult?.zoneId === zoneId
		? (metersResult.data?.items ?? []).filter((meter) => meter.zoneId === zoneId)
		: [];
	const metersError =
		metersResult?.zoneId === zoneId ? (metersResult.error ?? "") : "";
	const totalUsageKwh =
		report?.dailyUsage.reduce((total, point) => total + point.consumptionKwh, 0) ?? 0;
	const averageDailyUsageKwh = report?.meterSummaries.length
		? report.meterSummaries.reduce((total, meter) => total + meter.averageDailyKwh, 0)
			/ report.meterSummaries.length
		: null;
	const maximumUsage = Math.max(
		0,
		...(report?.dailyUsage.map((point) => point.consumptionKwh) ?? []),
	);

	useEffect(() => {
		if (!reportKey || !zoneId) return;
		const controller = new AbortController();
		getZoneTrend(zoneId, fromDate, toDate, meterId || undefined, controller.signal)
			.then((data) => {
				if (!controller.signal.aborted) {
					setReportResult({ key: reportKey, data });
				}
			})
			.catch((error: unknown) => {
				if (!controller.signal.aborted) {
					setReportResult({ key: reportKey, error: getErrorMessage(error) });
				}
			});
		return () => controller.abort();
	}, [fromDate, meterId, reportKey, toDate, zoneId]);

	return (
		<section className="zone-reports">
			<PageHeader
				title="Zone Reports & Analytics"
				subtitle="Explore meter consumption and usage trends for your assigned zone."
			/>

			{!zoneId && (
				<p className="zone-reports__error" role="alert">
					A signed-in zone-admin account is required to load reports.
				</p>
			)}
			<section className="zone-reports__filters" aria-label="Report filters">
				<label>
					<span>From date</span>
					<input
						type="date"
						aria-label="Report start date"
						value={fromDate}
						max={toDate || undefined}
						onChange={(event) => setFromDate(event.target.value)}
					/>
				</label>
				<label>
					<span>To date</span>
					<input
						type="date"
						aria-label="Report end date"
						value={toDate}
						min={fromDate || undefined}
						onChange={(event) => setToDate(event.target.value)}
					/>
				</label>
				<label>
					<span>Meter</span>
					<select
						aria-label="Filter by meter"
						value={meterId}
						onChange={(event) => setMeterId(event.target.value)}
						disabled={!meters.length}
					>
						<option value="">All meters</option>
						{meters.map((meter) => (
							<option key={meter.id} value={meter.id}>{meter.meterNumber}</option>
						))}
					</select>
				</label>
			</section>

			{metersError && <p className="zone-reports__error" role="alert">{metersError}</p>}
			{rangeError && <p className="zone-reports__error" role="alert">{rangeError}</p>}
			{reportError && <p className="zone-reports__error" role="alert">{reportError}</p>}

			{!zoneId ? null : isLoadingReport ? (
				<p className="zone-reports__state" role="status">Loading report…</p>
			) : report ? (
				<>
					<section className="zone-reports__summary" aria-label="Report summary">
						<StatCard
							label="Total usage"
							value={formatKwh(totalUsageKwh)}
							description={`${fromDate} to ${toDate}`}
							accent="blue"
						/>
						<StatCard
							label="Average daily usage per meter"
							value={formatKwh(averageDailyUsageKwh)}
							description="Average from the meter summaries"
							accent="green"
						/>
						<StatCard
							label="Meters included"
							value={String(report.meterSummaries.length)}
							description={`Zone ${zoneId}`}
							accent="orange"
						/>
					</section>

					<section className="zone-reports__panel" aria-label="Usage trend">
						<div className="zone-reports__panel-heading">
							<div>
								<h2>Daily usage trend</h2>
								<p>{fromDate} to {toDate}</p>
							</div>
						</div>
						{report.dailyUsage.length === 0 ? (
							<p className="zone-reports__state">No readings for this date range.</p>
						) : (
							<div className="zone-reports__chart" role="img" aria-label="Daily meter usage trend in kilowatt-hours">
								{report.dailyUsage.map((point) => {
									const percent = maximumUsage === 0
										? 0
										: (point.consumptionKwh / maximumUsage) * 100;
									return (
										<div className="zone-reports__bar-column" key={point.date}>
											<strong>{point.consumptionKwh.toLocaleString("en-IN", { maximumFractionDigits: 1 })}</strong>
											<div className="zone-reports__bar-track">
												<div
													className="zone-reports__bar"
													style={{ height: `${percent}%` }}
													title={`${point.date}: ${formatKwh(point.consumptionKwh)}`}
												/>
											</div>
											<span>{point.date.slice(5)}</span>
										</div>
									);
								})}
							</div>
						)}
					</section>

					<section className="zone-reports__panel">
						<div className="zone-reports__panel-heading">
							<div>
								<h2>Meter summary</h2>
								<p>Consumption totals for each meter in this report.</p>
							</div>
						</div>
						{report.meterSummaries.length > 0 ? (
							<DataTable
								data={report.meterSummaries}
								columns={meterColumns}
								getRowKey={(meter) => meter.meterId}
								pageSize={10}
							/>
						) : (
							<p className="zone-reports__state">No meter summaries are available.</p>
						)}
					</section>
				</>
			) : rangeError || reportError ? null : (
				<p className="zone-reports__state" role="status">Select a date range to view a report.</p>
			)}
		</section>
	);
}
