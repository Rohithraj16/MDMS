import { Link } from "react-router-dom";
import { useState } from "react";
import PageHeader from "../../../shared/components/PageHeader";
import StatCard from "../../../shared/components/StatCard";
import StatusBadge from "../../../shared/components/StatusBadge";
import { AnalyticsBarChart } from "../../../shared/components/AnalyticsCharts";
import type { ConsumptionRange } from "../../../types/consumption";
import { getEnterpriseConsumption, getEnterpriseDashboard } from "../services/dashboardApi";
import { useApiRequest } from "../hooks/useApiRequest";
import "./DashboardPage.css";

function formatTimestamp(value: string): string {
  return new Date(value).toLocaleString("en-IN");
}

export default function DashboardPage() {
  const [range, setRange] = useState<ConsumptionRange>("month");
  const request = useApiRequest("enterprise-dashboard", (signal) =>
    getEnterpriseDashboard(signal),
  );
  const consumptionRequest = useApiRequest(
    `enterprise-consumption:${range}`,
    (signal) => getEnterpriseConsumption(range, signal),
  );
  const dashboard = request.data;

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
