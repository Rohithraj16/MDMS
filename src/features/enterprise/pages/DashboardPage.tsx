import { Link, useNavigate } from "react-router-dom";
import { useEffect, useState } from "react";
import { useAuth } from "../../../context";
import { formatDate, formatDateTime, formatMoney } from "../../../services/clientPolicy";
import { AnalyticsBarChart } from "../../../shared/components/AnalyticsCharts";
import PageHeader from "../../../shared/components/PageHeader";
import StatCard from "../../../shared/components/StatCard";
import StatusBadge from "../../../shared/components/StatusBadge";
import type { ConsumptionRange } from "../../../types/consumption";
import EnterpriseZoneMap from "../components/EnterpriseZoneMap";
import { useApiRequest } from "../hooks/useApiRequest";
import { getEnterpriseConsumption, getEnterpriseDashboard } from "../services/dashboardApi";
import { getEnterpriseMap } from "../services/enterpriseApi";
import "./DashboardPage.css";

function getTimeGreeting(): string {
  const hour = new Date().getHours();
  if (hour < 12) return "Good morning";
  if (hour < 17) return "Good afternoon";
  return "Good evening";
}

export default function DashboardPage() {
  const navigate = useNavigate();
  const { user } = useAuth();
  const [range, setRange] = useState<ConsumptionRange>("month");

  const request = useApiRequest(
    `enterprise-dashboard:${range}`,
    (signal) => getEnterpriseDashboard(range, signal),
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
  const refreshDashboard = request.retry;
  const refreshConsumption = consumptionRequest.retry;
  const refreshMap = mapRequest.retry;

  useEffect(() => {
    const timer = window.setInterval(() => {
      refreshDashboard();
      refreshConsumption();
      refreshMap();
    }, 10_000);
    return () => window.clearInterval(timer);
  }, [refreshDashboard, refreshConsumption, refreshMap]);

  const adminDisplayName = dashboard?.adminName?.trim() || user?.name?.trim() || "Enterprise Admin";
  const syncedLabel = dashboard?.lastSyncedAt
    ? formatDateTime(dashboard.lastSyncedAt)
    : request.lastSyncedAt
      ? formatDateTime(request.lastSyncedAt)
      : null;

  const zonePerformance = dashboard?.zonePerformance ?? [];
  const overdueCustomers = dashboard?.overdueCustomers ?? [];
  const recentActivity = dashboard?.recentActivity ?? [];

  return (
    <div className="enterprise-dashboard">
      <PageHeader
        title={`${getTimeGreeting()}, ${adminDisplayName}!`}
        subtitle="Enterprise Command Center — monitor grid telemetry, billing collections, approvals, support tickets, and zone performance."
        actions={
          <span className="dashboard-updated">
            <span className="dashboard-live-dot" />
            {syncedLabel ? `Synced ${syncedLabel}` : "Updating"}
          </span>
        }
      />

      {request.isLoading && !dashboard ? (
        <p role="status">Loading enterprise dashboard…</p>
      ) : request.error && !dashboard ? (
        <div role="alert">
          <p>{request.error}</p>
          <button type="button" onClick={request.retry}>Try again</button>
        </div>
      ) : dashboard ? (
        <>
          <section className="dashboard-stats enterprise-dashboard-stats" aria-label="Enterprise metrics">
            <StatCard
              label="Total Consumption"
              value={`${dashboard.totalConsumptionKwh.toLocaleString("en-IN", { maximumFractionDigits: 2 })} kWh`}
              description={`Measured usage (${range})`}
              icon="⚡"
              accent="green"
            />
            <StatCard
              label="Total Customers"
              value={(dashboard.totalCustomers ?? 0).toLocaleString("en-IN")}
              description="Active consumer accounts"
              icon="👥"
              accent="blue"
              to="/enterprise/users"
            />
            <StatCard
              label="Total Zones"
              value={dashboard.totalZones.toLocaleString("en-IN")}
              description="Operational service zones"
              icon="🌐"
              accent="blue"
              to="/enterprise/zones"
            />
            <StatCard
              label="Meters Online"
              value={`${(dashboard.activeMeters ?? dashboard.totalMeters).toLocaleString("en-IN")} / ${dashboard.totalMeters.toLocaleString("en-IN")}`}
              description="Active of total meters"
              icon="📟"
              accent="green"
              to="/enterprise/meters"
            />
            <StatCard
              label="Bills Issued"
              value={dashboard.totalBills.toLocaleString("en-IN")}
              description="Manage billing & PDFs"
              icon="🧾"
              accent="blue"
              to="/enterprise/billing"
            />
            <StatCard
              label="Outstanding Balance"
              value={formatMoney(dashboard.outstandingAmount)}
              description={`${(dashboard.overdueCustomerCount ?? 0).toLocaleString("en-IN")} overdue customer(s)`}
              icon="⏳"
              accent="red"
              to="/enterprise/billing"
            />
            <StatCard
              label="Payments Received"
              value={formatMoney(dashboard.successfulPaymentsAmount)}
              description={`${dashboard.paymentCount} paid · ${(dashboard.collectionRatePercent ?? 0).toFixed(1)}% collection`}
              icon="✓"
              accent="green"
              to="/enterprise/billing"
            />
            <StatCard
              label="Pending Approvals"
              value={(dashboard.pendingApprovalCount ?? 0).toLocaleString("en-IN")}
              description="Profile update requests"
              icon="📝"
              accent="orange"
              to="/enterprise/approvals"
            />
            <StatCard
              label="Open Support Tickets"
              value={(dashboard.openSupportTicketCount ?? 0).toLocaleString("en-IN")}
              description="Active customer & zone tickets"
              icon="💬"
              accent="blue"
              to="/enterprise/support"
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

          <nav className="enterprise-dashboard__quick-actions" aria-label="Enterprise quick actions">
            <Link to="/enterprise/zones" className="enterprise-dashboard__quick-link">Manage Zones →</Link>
            <Link to="/enterprise/users" className="enterprise-dashboard__quick-link">Users &amp; Admins →</Link>
            <Link to="/enterprise/meters" className="enterprise-dashboard__quick-link">Manage Meters →</Link>
            <Link to="/enterprise/billing" className="enterprise-dashboard__quick-link">Billing &amp; Generation →</Link>
            <Link to="/enterprise/approvals" className="enterprise-dashboard__quick-link">Approval Center →</Link>
            <Link to="/enterprise/support" className="enterprise-dashboard__quick-link">Support Tickets →</Link>
          </nav>

          <section className="dashboard-panel consumption-panel">
            <div className="dashboard-panel__header">
              <div>
                <h2>Consumption by Zone</h2>
                <p>Measured energy consumption by operational zone</p>
              </div>
            </div>

            {dashboard.consumptionPerZone.length === 0 ? (
              <p role="status">No zone consumption data is available.</p>
            ) : (
              <AnalyticsBarChart
                title="Measured energy consumption by zone"
                labels={dashboard.consumptionPerZone.map((zone) => zone.zoneName)}
                datasets={[
                  {
                    label: "Zone total",
                    values: dashboard.consumptionPerZone.map(
                      (zone) => zone.totalConsumptionKwh,
                    ),
                  },
                ]}
                unit="kWh"
                xAxisLabel="Zone"
              />
            )}

            <div className="chart-footnote">
              Selected range ({range}) total consumption · kWh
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
                  className="dashboard-period-select"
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
            {consumptionRequest.isLoading && !consumptionRequest.data ? (
              <p role="status">Loading consumption trend…</p>
            ) : consumptionRequest.error && !consumptionRequest.data ? (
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
                  },
                ]}
                unit="kWh"
              />
            ) : (
              <p role="status">No enterprise consumption is available for this range.</p>
            )}
          </section>

          <section className="dashboard-panel" aria-labelledby="ent-zone-perf-heading">
            <div className="dashboard-panel__header">
              <div>
                <h2 id="ent-zone-perf-heading">Zone Performance &amp; Billing Comparison</h2>
                <p>Consumption, billed revenue, collections, and critical alerts by zone.</p>
              </div>
              <Link to="/enterprise/reports" className="dashboard-view-all">
                Open comparison reports →
              </Link>
            </div>

            {zonePerformance.length === 0 ? (
              <p role="status">No zone performance metrics available.</p>
            ) : (
              <div className="enterprise-dashboard-table-wrap">
                <table className="enterprise-dashboard-table">
                  <thead>
                    <tr>
                      <th>Zone</th>
                      <th className="is-num">Customers</th>
                      <th className="is-num">Meters (Active)</th>
                      <th className="is-num">Usage (kWh)</th>
                      <th className="is-num">Billed</th>
                      <th className="is-num">Collected</th>
                      <th className="is-num">Rate</th>
                      <th className="is-num">Critical Alerts</th>
                    </tr>
                  </thead>
                  <tbody>
                    {zonePerformance.map((zp) => (
                      <tr key={zp.zoneId}>
                        <td>
                          <Link
                            to={`/enterprise/zones/${encodeURIComponent(zp.zoneId)}`}
                            className="dashboard-view-all"
                          >
                            {zp.zoneName}
                          </Link>
                        </td>
                        <td className="is-num">{zp.customerCount}</td>
                        <td className="is-num">
                          {zp.activeMeterCount} / {zp.meterCount}
                        </td>
                        <td className="is-num">
                          {zp.consumptionKwh.toLocaleString("en-IN", { maximumFractionDigits: 2 })}
                        </td>
                        <td className="is-num">{formatMoney(zp.billedAmount)}</td>
                        <td className="is-num">{formatMoney(zp.collectedAmount)}</td>
                        <td className="is-num">{zp.collectionRatePercent.toFixed(1)}%</td>
                        <td className="is-num">{zp.criticalAlertCount}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </section>

          <div className="enterprise-dashboard-split">
            <section className="dashboard-panel" aria-labelledby="ent-overdue-heading">
              <div className="dashboard-panel__header">
                <div>
                  <h2 id="ent-overdue-heading">Overdue Customers</h2>
                  <p>Consumers with past-due unpaid balances</p>
                </div>
                <Link to="/enterprise/billing" className="dashboard-view-all">
                  Manage billing →
                </Link>
              </div>
              {overdueCustomers.length === 0 ? (
                <p role="status">No overdue customer balances.</p>
              ) : (
                <div className="enterprise-dashboard-table-wrap">
                  <table className="enterprise-dashboard-table">
                    <thead>
                      <tr>
                        <th>Customer</th>
                        <th className="is-num">Overdue Bills</th>
                        <th className="is-num">Balance</th>
                        <th>Earliest Due</th>
                      </tr>
                    </thead>
                    <tbody>
                      {overdueCustomers.map((c) => (
                        <tr key={c.customerId}>
                          <td>
                            <div className="enterprise-dashboard-cell-stack">
                              <strong>{c.customerName}</strong>
                              <span>{c.email}</span>
                            </div>
                          </td>
                          <td className="is-num">{c.overdueBillCount}</td>
                          <td className="is-num">
                            <strong>{formatMoney(c.overdueAmount)}</strong>
                          </td>
                          <td>{formatDate(c.earliestDueDate)}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}
            </section>

            <section className="dashboard-panel" aria-labelledby="ent-activity-heading">
              <div className="dashboard-panel__header">
                <div>
                  <h2 id="ent-activity-heading">Recent Enterprise Activity</h2>
                  <p>Latest security, approval, and operational audit actions</p>
                </div>
                <Link to="/enterprise/audit-logs" className="dashboard-view-all">
                  Audit logs →
                </Link>
              </div>
              {recentActivity.length === 0 ? (
                <p role="status">No recent activity logged.</p>
              ) : (
                <div className="dashboard-alert-list">
                  {recentActivity.map((item) => (
                    <div className="dashboard-alert" key={item.id}>
                      <div className="dashboard-alert__content">
                        <h3>{item.action}</h3>
                        <p>
                          {item.actorName} · {item.resource}
                        </p>
                      </div>
                      <div className="dashboard-alert__meta">
                        <StatusBadge
                          label={item.status === 0 ? "Success" : "Failure"}
                          tone={item.status === 0 ? "success" : "danger"}
                        />
                        <span className="alert-time">{formatDateTime(item.timestamp)}</span>
                      </div>
                    </div>
                  ))}
                </div>
              )}
            </section>
          </div>

          <section className="dashboard-panel">
            <div className="dashboard-panel__header">
              <div>
                <h2>Zone Map Telemetry</h2>
                <p>
                  Interactive OpenStreetMap view with API-persisted zone coordinates, customer counts, monthly consumption and critical alerts.
                </p>
              </div>
            </div>
            {mapRequest.isLoading && !mapRequest.data ? (
              <p role="status">Loading zone coordinates…</p>
            ) : mapRequest.error && !mapRequest.data ? (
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
                <div className="enterprise-dashboard-table-wrap">
                  <table className="enterprise-dashboard-table">
                    <thead>
                      <tr>
                        <th>Zone</th>
                        <th>Coordinates</th>
                        <th className="is-num">Customers</th>
                        <th className="is-num">Month Usage (kWh)</th>
                        <th className="is-num">Critical Alerts</th>
                      </tr>
                    </thead>
                    <tbody>
                      {mapZones.map((mz) => (
                        <tr key={mz.zoneId}>
                          <td>{mz.zoneName}</td>
                          <td>
                            {mz.latitude !== null && mz.longitude !== null
                              ? `${mz.latitude.toFixed(4)}, ${mz.longitude.toFixed(4)}`
                              : "No coordinates"}
                          </td>
                          <td className="is-num">{mz.customerCount}</td>
                          <td className="is-num">
                            {mz.currentMonthConsumptionKwh.toLocaleString("en-IN", { maximumFractionDigits: 2 })}
                          </td>
                          <td className="is-num">{mz.criticalAlertCount}</td>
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
                        {formatDateTime(alert.createdAt)}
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
