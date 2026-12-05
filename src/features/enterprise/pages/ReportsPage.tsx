import { useState } from "react";
import PageHeader from "../../../shared/components/PageHeader";
import StatCard from "../../../shared/components/StatCard";
import { useApiRequest } from "../hooks/useApiRequest";
import { getZoneComparison } from "../services/reportsApi";
import type { ZoneComparisonDto, ZoneComparisonPeriod } from "../types/Enterprise";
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
  const totalConsumption = zones.reduce(
    (total, zone) => total + zone.totalConsumptionKwh,
    0,
  );
  const averageConsumption =
    zones.length > 0 ? totalConsumption / zones.length : 0;
  const highestZone = zones.reduce<ZoneComparisonDto | null>(
    (highest, zone) =>
      highest === null || zone.totalConsumptionKwh > highest.totalConsumptionKwh
        ? zone
        : highest,
    null,
  );
  const maxConsumption = Math.max(
    0,
    averageConsumption,
    ...zones.map((zone) => zone.totalConsumptionKwh),
  );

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
          <section className="reports-stats-grid">
            <StatCard
              label="Total Consumption"
              value={`${formatNumber(totalConsumption)} kWh`}
              description={`Across ${zones.length} zones · ${period}`}
              icon="⚡"
              accent="blue"
            />
            <StatCard
              label="Average Zone Consumption"
              value={`${formatNumber(averageConsumption)} kWh`}
              description={`Average per zone · ${period}`}
              icon="📊"
              accent="green"
            />
            <StatCard
              label="Highest Consumption"
              value={
                highestZone
                  ? `${formatNumber(highestZone.totalConsumptionKwh)} kWh`
                  : "—"
              }
              description={highestZone?.zoneName ?? "No measured readings"}
              icon="📈"
              accent="orange"
            />
          </section>

          <section className="reports-chart-card">
            <div className="reports-chart-header">
              <div>
                <h2>Zone-wise Consumption Comparison</h2>
                <p>{period} total vs. average zone total · Values in kWh</p>
              </div>
              <div className="reports-chart-legend">
                <span><i className="legend-current" /> Zone total</span>
                <span><i className="legend-previous" /> Average zone total</span>
              </div>
            </div>

            {zones.length === 0 ? (
              <p role="status">No zone readings are available for this period.</p>
            ) : (
              <div className="reports-chart">
                {zones.map((zone) => {
                  const zoneHeight = maxConsumption
                    ? (zone.totalConsumptionKwh / maxConsumption) * 100
                    : 0;
                  const averageHeight = maxConsumption
                    ? (averageConsumption / maxConsumption) * 100
                    : 0;
                  return (
                    <div className="reports-chart-group" key={zone.zoneId}>
                      <div className="reports-bars">
                        <div className="reports-bar-column">
                          <span className="reports-bar-value">
                            {formatNumber(zone.totalConsumptionKwh)}
                          </span>
                          <div
                            className="reports-bar current-bar"
                            style={{ height: `${zoneHeight}%` }}
                            title={`${zone.zoneName}: ${formatNumber(zone.totalConsumptionKwh)} kWh`}
                          />
                        </div>
                        <div className="reports-bar-column">
                          <span className="reports-bar-value">
                            {formatNumber(averageConsumption)}
                          </span>
                          <div
                            className="reports-bar previous-bar"
                            style={{ height: `${averageHeight}%` }}
                            title={`Average zone total: ${formatNumber(averageConsumption)} kWh`}
                          />
                        </div>
                      </div>
                      <span className="reports-zone-label">{zone.zoneName}</span>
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
