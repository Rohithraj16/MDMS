import { useEffect, useState } from "react";
import { useToast } from "../../../components/common/ToastContext";
import { getErrorMessage } from "../../../services/http";
import PageHeader from "../../../shared/components/PageHeader";
import StatCard from "../../../shared/components/StatCard";
import { AnalyticsBarChart } from "../../../shared/components/AnalyticsCharts";
import { useActiveZoneId } from "../hooks/useActiveZoneId";
import AddMeterDialog from "../components/AddMeterDialog";
import {
	exportZoneReportCsv,
	getZoneConsumption,
	getZoneDashboard,
} from "../services/zoneApi";
import type { ConsumptionPointDto, ConsumptionRange } from "../../../types/consumption";
import type { DashboardPeriod, ZoneDashboardDto } from "../types/Zone";
import "./DashboardPage.css";

const DASHBOARD_SUMMARY_PERIOD: DashboardPeriod = "monthly";

const numberFormatter = new Intl.NumberFormat("en-IN", {
	maximumFractionDigits: 2,
});

function formatIsoDate(date: Date): string {
	const year = date.getUTCFullYear();
	const month = String(date.getUTCMonth() + 1).padStart(2, "0");
	const day = String(date.getUTCDate()).padStart(2, "0");
	return `${year}-${month}-${day}`;
}

export default function DashboardPage() {
	const { error: toastError, success: toastSuccess } = useToast();
	const zoneId = useActiveZoneId();
	const [range, setRange] = useState<ConsumptionRange>("week");
	const [dashboardAttempt, setDashboardAttempt] = useState(0);
	const [dashboardResult, setDashboardResult] = useState<{
		key: string;
		data?: ZoneDashboardDto;
		error?: string;
	}>({ key: "" });
	const [consumptionResult, setConsumptionResult] = useState<{
		key: string;
		data?: ConsumptionPointDto[];
		error?: string;
	}>({ key: "" });
	const [consumptionAttempt, setConsumptionAttempt] = useState(0);
	const [isAddMeterOpen, setIsAddMeterOpen] = useState(false);
	const [isExporting, setIsExporting] = useState(false);

	const dashboardRequestKey =
		zoneId === null ? "" : `${zoneId}-${DASHBOARD_SUMMARY_PERIOD}-${dashboardAttempt}`;
	const dashboard =
		dashboardResult.key === dashboardRequestKey
			? (dashboardResult.data ?? null)
			: null;
	const isLoadingDashboard =
		zoneId !== null && dashboardResult.key !== dashboardRequestKey;
	const loadError = zoneId === null
		? "A signed-in zone-admin account is required to load this dashboard."
		: dashboardResult.key === dashboardRequestKey
			? (dashboardResult.error ?? "")
			: "";

	useEffect(() => {
		if (!zoneId) return;
		const controller = new AbortController();
		getZoneDashboard(zoneId, DASHBOARD_SUMMARY_PERIOD, controller.signal)
			.then((data) => {
				if (!controller.signal.aborted) {
					setDashboardResult({ key: dashboardRequestKey, data });
				}
			})
			.catch((err: unknown) => {
				if (!controller.signal.aborted) {
					setDashboardResult({
						key: dashboardRequestKey,
						error: getErrorMessage(err),
					});
				}
			});
		return () => controller.abort();
	}, [dashboardRequestKey, zoneId]);

	const consumptionRequestKey =
		zoneId === null ? "" : `${zoneId}-${range}-${consumptionAttempt}`;
	const consumption =
		consumptionResult.key === consumptionRequestKey
			? (consumptionResult.data ?? [])
			: [];
	const isLoadingConsumption =
		zoneId !== null && consumptionResult.key !== consumptionRequestKey;
	const consumptionError =
		zoneId !== null && consumptionResult.key === consumptionRequestKey
			? (consumptionResult.error ?? "")
			: "";

	useEffect(() => {
		if (!zoneId) return;
		const controller = new AbortController();
		getZoneConsumption(zoneId, range, controller.signal)
			.then((data) => {
				if (!controller.signal.aborted) {
					setConsumptionResult({ key: consumptionRequestKey, data });
				}
			})
			.catch((err: unknown) => {
				if (!controller.signal.aborted) {
					setConsumptionResult({
						key: consumptionRequestKey,
						error: getErrorMessage(err),
					});
				}
			});
		return () => controller.abort();
	}, [consumptionAttempt, consumptionRequestKey, range, zoneId]);

	async function generateReport() {
		if (!dashboard) return;
		setIsExporting(true);
		try {
			const now = new Date();
			const to = formatIsoDate(now);
			const fromDate = new Date(now);
			if (range === "week") {
				fromDate.setUTCDate(fromDate.getUTCDate() - 6);
			} else if (range === "month") {
				fromDate.setUTCDate(1);
			} else if (range === "year") {
				fromDate.setUTCMonth(0, 1);
			}
			await exportZoneReportCsv(dashboard.zoneId, formatIsoDate(fromDate), to);
			toastSuccess("Zone consumption report CSV downloaded.");
		} catch (error: unknown) {
			toastError(getErrorMessage(error));
		} finally {
			setIsExporting(false);
		}
	}

	const statsLoading = isLoadingDashboard;
	const statsUnavailable = Boolean(loadError);

	return (
		<div className="zone-dashboard">
			<PageHeader
				title="Zone Dashboard"
				subtitle="Monitor meter activity, usage, and pending alerts for your assigned zone."
				actions={
					<div className="zone-dashboard__actions">
						<button
							className="zone-dashboard__button zone-dashboard__button--secondary"
							type="button"
							onClick={() => setIsAddMeterOpen(true)}
							disabled={zoneId === null}
						>
							Add Meter
						</button>
						<button
							className="zone-dashboard__button zone-dashboard__button--primary"
							type="button"
							onClick={() => void generateReport()}
							disabled={!dashboard || isLoadingDashboard || isExporting}
						>
							{isExporting ? "Exporting…" : "Generate Report"}
						</button>
					</div>
				}
			/>

			{loadError && <p className="zone-dashboard__error" role="alert">{loadError}</p>}

			<section className="zone-dashboard__stats" aria-label="Zone metrics">
				<StatCard
					label="Active Meters"
					value={
						statsLoading
							? "…"
							: statsUnavailable
								? "—"
								: (dashboard?.activeMeters ?? 0)
					}
					description="Currently active in this zone"
					icon="⚡"
					accent="blue"
				/>
				<StatCard
					label="Average Daily Usage"
					value={
						statsLoading
							? "…"
							: statsUnavailable
								? "—"
								: dashboard?.averageDailyUsageKwh === null ||
									  dashboard?.averageDailyUsageKwh === undefined
									? "—"
									: `${numberFormatter.format(dashboard.averageDailyUsageKwh)} kWh`
					}
					description="This month's average per active meter"
					icon="📊"
					accent="green"
				/>
				<StatCard
					label="Pending Alerts"
					value={
						statsLoading
							? "…"
							: statsUnavailable
								? "—"
								: (dashboard?.pendingAlerts ?? 0)
					}
					description="Alerts that need attention"
					icon="⚠️"
					accent="red"
				/>
			</section>

			<section className="zone-dashboard__panel">
				<div className="zone-dashboard__panel-header">
					<div>
						<h2>Consumption</h2>
						<p>
							{dashboard?.zoneName ?? "Your assigned zone"} usage
							{dashboard?.dataThrough
								? ` through ${new Date(`${dashboard.dataThrough}T00:00:00`).toLocaleDateString()}`
								: ""}
						</p>
					</div>
					<label className="zone-dashboard__period-picker">
						<span className="zone-dashboard__sr-only">Consumption period</span>
						<select
							aria-label="Consumption period"
							value={range}
							onChange={(event) => setRange(event.target.value as ConsumptionRange)}
						>
							<option value="day">Day</option>
							<option value="week">Week</option>
							<option value="month">Month</option>
							<option value="year">Year</option>
						</select>
					</label>
				</div>

				{isLoadingConsumption ? (
					<p className="zone-dashboard__status" role="status">
						Loading consumption…
					</p>
				) : consumptionError ? (
					<div className="zone-dashboard__error" role="alert">
						<span>{consumptionError}</span>
						<button type="button" onClick={() => setConsumptionAttempt((attempt) => attempt + 1)}>
							Try again
						</button>
					</div>
				) : consumption.length > 0 ? (
					<AnalyticsBarChart
						title={`${range[0].toUpperCase()}${range.slice(1)} consumption`}
						labels={consumption.map((point) => point.label)}
						datasets={[
							{
								label: "Consumption",
								values: consumption.map((point) => point.valueKwh),
								color: "#2563eb",
							},
						]}
						unit="kWh"
					/>
				) : (
					<p className="zone-dashboard__status">
						No meter-reading history is available for this zone.
					</p>
				)}
			</section>

			{isAddMeterOpen && zoneId && (
				<AddMeterDialog
					isOpen
					zoneId={zoneId}
					zoneName={dashboard?.zoneName}
					onClose={() => setIsAddMeterOpen(false)}
					onCreated={() => {
						setIsAddMeterOpen(false);
						setDashboardAttempt((a) => a + 1);
						setConsumptionAttempt((a) => a + 1);
					}}
				/>
			)}
		</div>
	);
}
