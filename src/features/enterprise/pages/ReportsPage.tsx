import { useState } from "react";
import PageHeader from "../../../shared/components/PageHeader";
import { AnalyticsBarChart } from "../../../shared/components/AnalyticsCharts";
import { useApiRequest } from "../hooks/useApiRequest";
import { getZoneComparison } from "../services/reportsApi";
import type { ZoneComparisonPeriod } from "../types/Enterprise";
import "./ReportsPage.css";

const periods: ZoneComparisonPeriod[] = ["Week", "Month", "Year"];
const formatNumber = (value: number) =>
  new Intl.NumberFormat("en-IN", { maximumFractionDigits: 2 }).format(value);

export default function ReportsPage() {
  const [period, setPeriod] = useState<ZoneComparisonPeriod>("Week");
  const request = useApiRequest(`zone-comparison:${period}`, (signal) =>
    getZoneComparison(period, signal),
  );
  const zones = request.data ?? [];

  return (
    <div className="reports-page">
      <PageHeader
        title="Reports & Analytics"
        subtitle="Compare measured energy consumption across enterprise zones."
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
      ) : (
        <>
          <section className="reports-chart-card">
            <div className="reports-chart-header">
              <div>
                <h2>Zone-wise Consumption Comparison</h2>
                <p>{period} consumption returned by the reports API · Values in kWh</p>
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
                    label: "Zone total",
                    values: zones.map((zone) => zone.totalConsumptionKwh),
                    color: "#2563eb",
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
                    <th scope="col">Total Consumption (kWh)</th>
                  </tr>
                </thead>
                <tbody>
                  {zones.map((zone) => (
                    <tr key={zone.zoneId}>
                      <td>{zone.zoneName}</td>
                      <td>{formatNumber(zone.totalConsumptionKwh)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
          </section>
        </>
      )}
    </div>
  );
}
