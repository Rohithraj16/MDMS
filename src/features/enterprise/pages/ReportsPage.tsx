import { useEffect, useMemo, useState } from "react";
import { useToast } from "../../../components/common/ToastContext";
import { getErrorMessage } from "../../../services/http";
import DataTable, { type DataTableColumn } from "../../../shared/components/DataTable";
import PageHeader from "../../../shared/components/PageHeader";
import StatCard from "../../../shared/components/StatCard";
import {
	exportEnterpriseComparisonCsv,
	exportEnterpriseComparisonPdf,
	getEnterpriseComparisonReport,
	type EnterpriseComparisonReportDto,
} from "../services/enterpriseApi";
import "./ReportsPage.css";

type Period = "week" | "month" | "year";

type ZoneReportRow = {
	zoneId: string;
	zone: string;
	currentConsumption: number;
	previousConsumption: number;
	change: string;
};

const formatNumber = (value: number) =>
	new Intl.NumberFormat("en-IN", { maximumFractionDigits: 2 }).format(value);

export default function ReportsPage() {
	const { error: toastError, success: toastSuccess } = useToast();
	const [period, setPeriod] = useState<Period>("month");
	const [report, setReport] = useState<EnterpriseComparisonReportDto | null>(null);
	const [loading, setLoading] = useState(true);
	const [error, setError] = useState("");
	const [downloading, setDownloading] = useState(false);

	useEffect(() => {
		const controller = new AbortController();
		setLoading(true);
		setError("");
		getEnterpriseComparisonReport(period, controller.signal)
			.then((data) => {
				if (!controller.signal.aborted) {
					setReport(data);
				}
			})
			.catch((err: unknown) => {
				if (!controller.signal.aborted) {
					setError(getErrorMessage(err));
				}
			})
			.finally(() => {
				if (!controller.signal.aborted) {
					setLoading(false);
				}
			});
		return () => controller.abort();
	}, [period]);

	const rows = useMemo<ZoneReportRow[]>(() => {
		if (!report) return [];
		return report.zones.map((z) => ({
			zoneId: z.zoneId,
			zone: z.zoneName,
			currentConsumption: z.currentConsumptionKwh,
			previousConsumption: z.previousConsumptionKwh,
			change:
				z.changePercent === null
					? "N/A"
					: `${z.changePercent >= 0 ? "+" : ""}${z.changePercent.toFixed(1)}%`,
		}));
	}, [report]);

	const maxConsumption = Math.max(
		1,
		...rows.map((zone) => Math.max(zone.currentConsumption, zone.previousConsumption)),
	);

	const columns = useMemo<DataTableColumn<ZoneReportRow>[]>(
		() => [
			{ key: "zone", header: "Zone", sortable: true },
			{
				key: "currentConsumption",
				header: "Current Consumption (kWh)",
				sortable: true,
				render: (r) => formatNumber(r.currentConsumption),
			},
			{
				key: "previousConsumption",
				header: "Previous Consumption (kWh)",
				sortable: true,
				render: (r) => formatNumber(r.previousConsumption),
			},
			{ key: "change", header: "Change", sortable: true },
		],
		[],
	);

	async function handleExport(format: "csv" | "pdf") {
		setDownloading(true);
		try {
			if (format === "csv") {
				await exportEnterpriseComparisonCsv(period);
				toastSuccess("Enterprise comparison CSV downloaded.");
			} else {
				await exportEnterpriseComparisonPdf(period);
				toastSuccess("Enterprise comparison PDF downloaded.");
			}
		} catch (err: unknown) {
			toastError(getErrorMessage(err));
		} finally {
			setDownloading(false);
		}
	}

	const percentageChange = report?.periodChangePercent ?? null;

	return (
		<div className="reports-page">
			<PageHeader
				title="Reports & Analytics"
				subtitle="Compare energy consumption and monitor performance across zones."
				actions={
					<div style={{ display: "flex", gap: "8px", flexWrap: "wrap" }}>
						<button
							type="button"
							disabled={loading || !report || downloading}
							onClick={() => void handleExport("csv")}
						>
							Export CSV
						</button>
						<button
							type="button"
							disabled={loading || !report || downloading}
							onClick={() => void handleExport("pdf")}
						>
							Download PDF
						</button>
					</div>
				}
			/>

			<section className="reports-period-section">
				<div>
					<h2>Consumption Overview</h2>
					<p>
						{report ? `${report.fromDate} to ${report.toDate}` : "Compare consumption with the previous period."}
					</p>
				</div>

				<div className="reports-period-toggle" aria-label="Report period">
					{(
						[
							{ id: "week", label: "Week" },
							{ id: "month", label: "Month" },
							{ id: "year", label: "Year" },
						] as { id: Period; label: string }[]
					).map((item) => (
						<button
							key={item.id}
							type="button"
							className={period === item.id ? "active" : ""}
							onClick={() => setPeriod(item.id)}
							aria-pressed={period === item.id}
						>
							{item.label}
						</button>
					))}
				</div>
			</section>

			{error && (
				<p role="alert" style={{ color: "var(--danger-text, #b91c1c)" }}>
					{error}
				</p>
			)}

			{loading ? (
				<p role="status">Loading enterprise comparison report…</p>
			) : report ? (
				<>
					<section className="reports-stats-grid">
						<StatCard
							label="Total Consumption"
							value={`${formatNumber(report.totalConsumptionKwh)} kWh`}
							description={`Across ${report.zones.length} zones`}
							icon="⚡"
							accent="blue"
						/>

						<StatCard
							label="Average Zone Consumption"
							value={`${formatNumber(report.averageZoneConsumptionKwh)} kWh`}
							description={`Average per zone · ${period}`}
							icon="📊"
							accent="green"
						/>

						<StatCard
							label="Highest Consumption"
							value={`${formatNumber(report.highestZoneConsumptionKwh)} kWh`}
							description={report.highestZoneName ?? "—"}
							icon="📈"
							accent="orange"
						/>

						<StatCard
							label="Period Change"
							value={
								percentageChange === null
									? "N/A"
									: `${percentageChange >= 0 ? "+" : ""}${percentageChange.toFixed(1)}%`
							}
							description="Compared with previous period"
							icon="↗"
							accent={percentageChange !== null && percentageChange > 0 ? "red" : "green"}
						/>
					</section>

					<section className="reports-chart-card">
						<div className="reports-chart-header">
							<div>
								<h2>Zone-wise Consumption Comparison</h2>
								<p>Current period vs previous period · Values in kWh</p>
							</div>

							<div className="reports-chart-legend">
								<span>
									<i className="legend-current" /> Current period
								</span>
								<span>
									<i className="legend-previous" /> Previous period
								</span>
							</div>
						</div>

						{rows.length === 0 ? (
							<p>No zone consumption data recorded.</p>
						) : (
							<div className="reports-chart">
								{rows.map((zone) => {
									const currentHeight = (zone.currentConsumption / maxConsumption) * 100;
									const previousHeight = (zone.previousConsumption / maxConsumption) * 100;

									return (
										<div className="reports-chart-group" key={zone.zoneId}>
											<div className="reports-bars">
												<div className="reports-bar-column">
													<span className="reports-bar-value">
														{formatNumber(zone.currentConsumption)}
													</span>
													<div
														className="reports-bar current-bar"
														style={{ height: `${currentHeight}%` }}
														title={`Current: ${formatNumber(zone.currentConsumption)} kWh`}
													/>
												</div>

												<div className="reports-bar-column">
													<span className="reports-bar-value">
														{formatNumber(zone.previousConsumption)}
													</span>
													<div
														className="reports-bar previous-bar"
														style={{ height: `${previousHeight}%` }}
														title={`Previous: ${formatNumber(zone.previousConsumption)} kWh`}
													/>
												</div>
											</div>

											<span className="reports-zone-label">{zone.zone}</span>
										</div>
									);
								})}
							</div>
						)}
					</section>

					<section className="reports-table-card">
						<div className="reports-table-header">
							<div>
								<h2>Zone Consumption Details</h2>
								<p>Detailed comparison for the selected period.</p>
							</div>
							<span className="reports-period-label">{report.period} Report</span>
						</div>

						<DataTable
							data={rows}
							columns={columns}
							getRowKey={(row) => row.zoneId}
							pageSize={10}
						/>
					</section>
				</>
			) : null}
		</div>
	);
}
