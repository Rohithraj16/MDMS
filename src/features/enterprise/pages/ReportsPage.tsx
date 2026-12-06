import { useState } from "react";
import { useToast } from "../../../components/common/ToastContext";
import { getErrorMessage } from "../../../services/http";
import PageHeader from "../../../shared/components/PageHeader";
import StatCard from "../../../shared/components/StatCard";
import { AnalyticsBarChart } from "../../../shared/components/AnalyticsCharts";
import { useApiRequest } from "../hooks/useApiRequest";
import {
  exportEnterpriseComparisonCsv,
  exportEnterpriseComparisonPdf,
  getEnterpriseComparisonReport,
} from "../services/enterpriseApi";
import type { ZoneComparisonPeriod } from "../types/Enterprise";
import "./ReportsPage.css";

const periods: ZoneComparisonPeriod[] = ["Week", "Month", "Year"];
const formatNumber = (value: number) =>
  new Intl.NumberFormat("en-IN", { maximumFractionDigits: 2 }).format(value);

export default function ReportsPage() {
  const { error: toastError, success: toastSuccess } = useToast();
  const [period, setPeriod] = useState<ZoneComparisonPeriod>("Week");
  const [downloading, setDownloading] = useState(false);

  const apiPeriod = period.toLowerCase() as "week" | "month" | "year";
  const request = useApiRequest(`enterprise-comparison:${apiPeriod}`, (signal) =>
    getEnterpriseComparisonReport(apiPeriod, signal),
  );
  const report = request.data;
  const zones = report?.zones ?? [];

  async function handleExport(format: "csv" | "pdf") {
    setDownloading(true);
    try {
      if (format === "csv") {
        await exportEnterpriseComparisonCsv(apiPeriod);
        toastSuccess("Enterprise comparison CSV exported.");
      } else {
        await exportEnterpriseComparisonPdf(apiPeriod);
        toastSuccess("Enterprise comparison PDF exported.");
      }
    } catch (err: unknown) {
      toastError(getErrorMessage(err));
    } finally {
      setDownloading(false);
    }
  }

  return (
    <div className="reports-page">
      <PageHeader
        title="Reports & Analytics"
        subtitle="Compare measured energy consumption across enterprise zones."
        actions={
          <div style={{ display: "flex", gap: "8px", flexWrap: "wrap" }}>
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
              Export PDF
            </button>
          </div>
        }
      />

      <section className="reports-period-section">
        <div>
          <h2>Consumption Overview</h2>
          <p>Server-calculated totals for the selected period.</p>
        </div>
        <div className="reports-period-toggle" aria-label="Report period">
          {periods.map((item) => (
            <button
              key={item}
              type="button"
              className={period === item ? "active" : ""}
              onClick={() => setPeriod(item)}
              aria-pressed={period === item}
            >
              {item}
            </button>
          ))}
        </div>
      </section>

      {request.isLoading ? (
        <p role="status">Loading zone comparison…</p>
      ) : request.error ? (
        <div role="alert">
          <p>{request.error}</p>
          <button type="button" onClick={request.retry}>Try again</button>
        </div>
      ) : report ? (
        <>
          <section className="dashboard-stats" style={{ marginBottom: "18px" }}>
            <StatCard
              label="Total Consumption"
              value={`${formatNumber(report.totalConsumptionKwh)} kWh`}
              description={`${report.fromDate} to ${report.toDate}`}
              icon="⚡"
              accent="blue"
            />
            <StatCard
              label="Previous Period"
              value={`${formatNumber(report.previousTotalConsumptionKwh)} kWh`}
              description="Prior period comparison"
              icon="📊"
              accent="orange"
            />
            <StatCard
              label="Average Per Zone"
              value={`${formatNumber(report.averageZoneConsumptionKwh)} kWh`}
              description={`Highest: ${report.highestZoneName ?? "None"}`}
              icon="🏢"
              accent="green"
            />
          </section>

          <section className="reports-chart-card">
            <div className="reports-chart-header">
              <div>
                <h2>Zone-wise Consumption Comparison</h2>
                <p>{period} consumption vs previous period · Values in kWh</p>
              </div>
            </div>

            {zones.length === 0 ? (
              <p role="status">No zone readings are available for this period.</p>
            ) : (
              <AnalyticsBarChart
                title={`${period} zone consumption comparison`}
                labels={zones.map((zone) => zone.zoneName)}
                datasets={[
                  {
                    label: "Current period",
                    values: zones.map((zone) => zone.currentConsumptionKwh),
                    color: "#2563eb",
                  },
                  {
                    label: "Previous period",
                    values: zones.map((zone) => zone.previousConsumptionKwh),
                    color: "#94a3b8",
                  },
                ]}
                unit="kWh"
                xAxisLabel="Zone"
              />
            )}
          </section>

          <section className="reports-table-card">
            <div className="reports-table-header">
              <div>
                <h2>Zone Consumption Details</h2>
                <p>Comparison returned by the reports API.</p>
              </div>
              <span className="reports-period-label">{period} Report</span>
            </div>
            {zones.length === 0 ? (
              <p role="status">No zone comparison records are available.</p>
            ) : (
              <table className="data-table">
                <thead>
                  <tr>
                    <th scope="col">Zone</th>
                    <th scope="col">Current Consumption (kWh)</th>
                    <th scope="col">Previous Consumption (kWh)</th>
                    <th scope="col">Change</th>
                  </tr>
                </thead>
                <tbody>
                  {zones.map((zone) => (
                    <tr key={zone.zoneId}>
                      <td>{zone.zoneName}</td>
                      <td>{formatNumber(zone.currentConsumptionKwh)}</td>
                      <td>{formatNumber(zone.previousConsumptionKwh)}</td>
                      <td>
                        {zone.changePercent === null
                          ? "N/A"
                          : `${zone.changePercent >= 0 ? "+" : ""}${zone.changePercent.toFixed(1)}%`}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
          </section>
        </>
      ) : null}
    </div>
  );
}
