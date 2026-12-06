import { Link, useNavigate } from "react-router-dom";
import { useState } from "react";
import PageHeader from "../../../shared/components/PageHeader";
import StatCard from "../../../shared/components/StatCard";
import StatusBadge from "../../../shared/components/StatusBadge";
import { AnalyticsBarChart } from "../../../shared/components/AnalyticsCharts";
import type { ConsumptionRange } from "../../../types/consumption";
import EnterpriseZoneMap from "../components/EnterpriseZoneMap";
import { getEnterpriseConsumption, getEnterpriseDashboard } from "../services/dashboardApi";
import { getEnterpriseMap } from "../services/enterpriseApi";
import { useApiRequest } from "../hooks/useApiRequest";
import "./DashboardPage.css";

function formatTimestamp(value: string): string {
  return new Date(value).toLocaleString("en-IN");
}

export default function DashboardPage() {
  const navigate = useNavigate();
  const [range, setRange] = useState<ConsumptionRange>("month");
  const request = useApiRequest("enterprise-dashboard", (signal) =>
    getEnterpriseDashboard(signal),
  );
  const consumptionRequest = useApiRequest(
    `enterprise-consumption:${range}`,
    (signal) => getEnterpriseConsumption(range, signal),
  );
  const mapRequest = useApiRequest("enterprise-map", (signal) =>
    getEnterpriseMap(signal),
  );
  const dashboard = request.data;
  const mapZones = mapRequest.data ?? [];

  return (
    <div className="enterprise-dashboard">
      <PageHeader
        title="Enterprise Dashboard"
        subtitle="Monitor overall meter performance and activity across the enterprise."
        actions={
          <span className="dashboard-updated">
            <span className="dashboard-live-dot" />
            Month-to-date
          </span>
        }
      />

      {request.isLoading ? (
        <p role="status">Loading enterprise dashboard…</p>
      ) : request.error ? (
        <div role="alert">
          <p>{request.error}</p>
          <button type="button" onClick={request.retry}>Try again</button>
        </div>
      ) : dashboard ? (
        <>
          <section className="dashboard-stats" aria-label="Enterprise metrics">
            <StatCard
              label="Total Zones"
              value={dashboard.totalZones.toLocaleString("en-IN")}
              description="Registered operational zones"
              icon="🌐"
              accent="blue"
              to="/enterprise/zones"
            />
            <StatCard
              label="Total Meters"
              value={dashboard.totalMeters.toLocaleString("en-IN")}
              description="Meters across all zones"
              icon="⚡"
              accent="green"
              to="/enterprise/meters"
            />
            <StatCard
              label="Critical Alerts"
              value={dashboard.criticalAlertCount.toLocaleString("en-IN")}
              description="Unresolved critical alerts"
              icon="⚠️"
              accent="red"
              to="/enterprise/alerts"
            />
          </section>

          <section className="dashboard-panel consumption-panel">
            <div className="dashboard-panel__header">
              <div>
                <h2>Consumption by Zone</h2>
                <p>Measured month-to-date energy consumption</p>
              </div>
            </div>

            {dashboard.consumptionPerZone.length === 0 ? (
              <p role="status">No zone consumption data is available.</p>
            ) : (
              <AnalyticsBarChart
                title="Measured month-to-date energy consumption"
                labels={dashboard.consumptionPerZone.map((zone) => zone.zoneName)}
                datasets={[
                  {
                    label: "Zone total",
                    values: dashboard.consumptionPerZone.map(
                      (zone) => zone.totalConsumptionKwh,
                    ),
                    color: "#2563eb",
                  },
                ]}
                unit="kWh"
                xAxisLabel="Zone"
              />
            )}

            <div className="chart-footnote">
              Month-to-date total consumption · kWh
            </div>
          </section>

          <section className="dashboard-panel">
            <div className="dashboard-panel__header">
              <div>
                <h2>Enterprise Consumption Trend</h2>
                <p>Backend-reported consumption for the selected range</p>
              </div>
              <label>
                <span className="visually-hidden">Consumption range</span>
                <select
                  aria-label="Consumption range"
                  value={range}
                  onChange={(event) =>
                    setRange(event.target.value as ConsumptionRange)
                  }
                >
                  <option value="day">Day</option>
                  <option value="week">Week</option>
                  <option value="month">Month</option>
                  <option value="year">Year</option>
                </select>
              </label>
            </div>
            {consumptionRequest.isLoading ? (
              <p role="status">Loading consumption trend…</p>
            ) : consumptionRequest.error ? (
              <div role="alert">
                <p>{consumptionRequest.error}</p>
                <button type="button" onClick={consumptionRequest.retry}>
                  Try again
                </button>
              </div>
            ) : consumptionRequest.data?.length ? (
              <AnalyticsBarChart
                title={`${range[0].toUpperCase()}${range.slice(1)} enterprise consumption`}
                labels={consumptionRequest.data.map((point) => point.label)}
                datasets={[
                  {
                    label: "Consumption",
                    values: consumptionRequest.data.map((point) => point.valueKwh),
                    color: "#0f766e",
                  },
                ]}
                unit="kWh"
              />
            ) : (
              <p role="status">No enterprise consumption is available for this range.</p>
            )}
          </section>

          <section className="dashboard-panel">
            <div className="dashboard-panel__header">
              <div>
                <h2>Zone Map Telemetry</h2>
                <p>
                  Interactive OpenStreetMap view with API-persisted zone coordinates, customer counts, monthly consumption and critical alerts.
                </p>
              </div>
            </div>
            {mapRequest.isLoading ? (
              <p role="status">Loading zone coordinates…</p>
            ) : mapRequest.error ? (
              <div role="alert">
                <p>{mapRequest.error}</p>
                <button type="button" onClick={mapRequest.retry}>
                  Try again
                </button>
              </div>
            ) : mapZones.length === 0 ? (
              <p>No zones available.</p>
            ) : (
              <>
                <EnterpriseZoneMap
                  zones={mapZones}
                  onSelectZone={(zoneId) => navigate(`/enterprise/zones/${encodeURIComponent(zoneId)}`)}
                />
                <div style={{ overflowX: "auto", marginTop: "14px" }}>
                  <table style={{ width: "100%", borderCollapse: "collapse", fontSize: "0.9rem" }}>
                    <thead>
                      <tr>
                        <th style={{ textAlign: "left", padding: "8px" }}>Zone</th>
                        <th style={{ textAlign: "left", padding: "8px" }}>Coordinates</th>
                        <th style={{ textAlign: "right", padding: "8px" }}>Customers</th>
                        <th style={{ textAlign: "right", padding: "8px" }}>Month Usage (kWh)</th>
                        <th style={{ textAlign: "right", padding: "8px" }}>Critical Alerts</th>
                      </tr>
                    </thead>
                    <tbody>
                      {mapZones.map((mz) => (
                        <tr key={mz.zoneId} style={{ borderTop: "1px solid var(--border-color, #e5e7eb)" }}>
                          <td style={{ padding: "8px" }}>{mz.zoneName}</td>
                          <td style={{ padding: "8px" }}>
                            {mz.latitude !== null && mz.longitude !== null
                              ? `${mz.latitude.toFixed(4)}, ${mz.longitude.toFixed(4)}`
                              : "No coordinates"}
                          </td>
                          <td style={{ textAlign: "right", padding: "8px" }}>{mz.customerCount}</td>
                          <td style={{ textAlign: "right", padding: "8px" }}>
                            {mz.currentMonthConsumptionKwh.toLocaleString("en-IN", { maximumFractionDigits: 2 })}
                          </td>
                          <td style={{ textAlign: "right", padding: "8px" }}>{mz.criticalAlertCount}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              </>
            )}
          </section>

          <section className="dashboard-panel alerts-panel">
            <div className="dashboard-panel__header">
              <div>
                <h2>Recent Critical Alerts</h2>
                <p>Critical events that may need attention</p>
              </div>
              <Link to="/enterprise/alerts" className="dashboard-view-all">
                View all alerts →
              </Link>
            </div>

            {dashboard.recentCriticalAlerts.length === 0 ? (
              <p role="status">No recent critical alerts.</p>
            ) : (
              <div className="dashboard-alert-list">
                {dashboard.recentCriticalAlerts.map((alert) => (
                  <div className="dashboard-alert" key={alert.id}>
                    <div className="dashboard-alert__icon">!</div>
                    <div className="dashboard-alert__content">
                      <h3>Critical alert for meter {alert.meterNumber}</h3>
                      <p>{alert.zoneName} Zone</p>
                    </div>
                    <div className="dashboard-alert__meta">
                      <StatusBadge label="Critical" tone="danger" />
                      <span className="alert-time">
                        {formatTimestamp(alert.createdAt)}
                      </span>
                    </div>
                  </div>
                ))}
              </div>
            )}
          </section>
        </>
      ) : (
        <p role="status">No enterprise dashboard data is available.</p>
      )}
    </div>
  );
}
