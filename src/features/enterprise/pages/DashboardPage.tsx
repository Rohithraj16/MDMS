import { Link } from "react-router-dom";
import PageHeader from "../../../shared/components/PageHeader";
import StatCard from "../../../shared/components/StatCard";
import StatusBadge from "../../../shared/components/StatusBadge";
import { getEnterpriseDashboard } from "../services/dashboardApi";
import { useApiRequest } from "../hooks/useApiRequest";
import "./DashboardPage.css";

const numberFormatter = new Intl.NumberFormat("en-IN", {
  maximumFractionDigits: 2,
});

function formatTimestamp(value: string): string {
  return new Date(value).toLocaleString("en-IN");
}

export default function DashboardPage() {
  const request = useApiRequest("enterprise-dashboard", (signal) =>
    getEnterpriseDashboard(signal),
  );
  const dashboard = request.data;
  const maxConsumption = Math.max(
    0,
    ...(dashboard?.consumptionPerZone.map((zone) => zone.totalConsumptionKwh) ??
      []),
  );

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
              <div className="consumption-chart">
                {dashboard.consumptionPerZone.map((zone) => (
                  <div className="consumption-row" key={zone.zoneId}>
                    <span className="consumption-zone">{zone.zoneName}</span>
                    <div className="consumption-track">
                      <div
                        className="consumption-bar consumption-bar--blue"
                        style={{
                          width: maxConsumption
                            ? `${(zone.totalConsumptionKwh / maxConsumption) * 100}%`
                            : "0%",
                        }}
                      />
                    </div>
                    <span className="consumption-value">
                      {numberFormatter.format(zone.totalConsumptionKwh)} kWh
                    </span>
                  </div>
                ))}
              </div>
            )}

            <div className="chart-footnote">
              Month-to-date total consumption · kWh
            </div>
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
