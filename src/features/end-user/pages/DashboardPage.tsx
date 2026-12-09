import { useState } from "react";
import { Link } from "react-router-dom";
import { useAuth } from "../../../context";
import PageHeader from "../../../shared/components/PageHeader";
import StatusBadge, { type StatusBadgeTone } from "../../../shared/components/StatusBadge";
import ConsumptionChart from "../components/ConsumptionChart";
import PeriodSelector from "../components/PeriodSelector";
import StatCard from "../components/statCard";
import { useDashboard } from "../hooks/useDashboard";
import type { Period } from "../types/dashboard";
import { formatDate, formatDateTime, formatMoney, formatMonth } from "../../../services/clientPolicy";
import "./DashboardPage.css";

function getTimeGreeting(): string {
	const hour = new Date().getHours();
	if (hour < 12) return "Good morning";
	if (hour < 17) return "Good afternoon";
	return "Good evening";
}

const meterStatusLabel: Record<0 | 1 | 2 | 3, string> = {
	0: "Active",
	1: "Inactive",
	2: "Faulty",
	3: "Retired",
};

const meterStatusTone: Record<0 | 1 | 2 | 3, StatusBadgeTone> = {
	0: "active",
	1: "inactive",
	2: "danger",
	3: "neutral",
};

const billStatusLabel: Record<0 | 1 | 2, string> = {
	0: "Pending",
	1: "Paid",
	2: "Overdue",
};

const billStatusTone: Record<0 | 1 | 2, StatusBadgeTone> = {
	0: "warning",
	1: "success",
	2: "danger",
};

export default function DashboardPage() {
	const { user } = useAuth();
	const [period, setPeriod] = useState<Period>("week");
	const [selectedMeterId, setSelectedMeterId] = useState<string>("");
	const { data, loading, error, retry } = useDashboard(period);

	const today = formatDate(new Date());
	const displayName = data?.userName || user?.name || "Customer";
	const nextUnpaidBill = data?.recentBills.find((b) => b.status !== 1) ?? null;
	const meters = data?.meters ?? [];
	const activeMeter =
		(selectedMeterId ? meters.find((m) => m.id === selectedMeterId) : undefined) ??
		meters[0] ??
		null;

	return (
		<div>
			<PageHeader
				title="Dashboard"
				subtitle={
					data?.zoneName
						? `${data.zoneName} Zone · Overview of your electricity usage, bills, and meters`
						: "Overview of your electricity usage, bills, and meters"
				}
			/>

			<section className="welcome-banner">
				<h2>
					{getTimeGreeting()}, {displayName}!
				</h2>
				<p>
					{today}
					{data?.lastSyncedAt
						? ` · Last reading synced ${formatDateTime(data.lastSyncedAt)}${
								data.dataSourceMeterNumber ? ` (${data.dataSourceMeterNumber})` : ""
							}`
						: data
							? " · No synced meter readings yet"
							: ""}
				</p>
			</section>

			{error && (
				<div className="dash-error" role="alert">
					<span>{error}</span>
					<button type="button" onClick={retry}>
						Try again
					</button>
				</div>
			)}

			<section className="stat-grid" aria-busy={loading && !data} aria-label="Account summary metrics">
				<StatCard
					label="Current bill"
					value={
						data
							? data.currentBill === null
								? "—"
								: formatMoney(data.currentBill)
							: "..."
					}
					hint={
						data?.lastPaymentAmount != null
							? `Last paid ${formatMoney(data.lastPaymentAmount)}${
									data.lastPaymentPaidOn ? ` on ${formatDate(data.lastPaymentPaidOn)}` : ""
								}`
							: undefined
					}
				/>
				<StatCard
					label="Outstanding balance"
					value={data ? formatMoney(data.outstandingBalance) : "..."}
					hint={
						nextUnpaidBill
							? `Includes ${formatMonth(nextUnpaidBill.billingMonth)} bill`
							: data
								? "All bills settled"
								: undefined
					}
				/>
				<StatCard
					label="Next due date"
					value={
						data
							? data.nextDueDate
								? formatDate(data.nextDueDate)
								: "—"
							: "..."
					}
					hint={nextUnpaidBill ? "Payment due" : undefined}
				/>
				<StatCard
					label="Current month consumption"
					value={
						data
							? `${data.currentMonthConsumption.toLocaleString("en-IN", { maximumFractionDigits: 2 })} kWh`
							: "..."
					}
					hint={
						data?.latestReadingValue != null
							? `Latest reading: ${data.latestReadingValue.toLocaleString("en-IN", { maximumFractionDigits: 2 })} kWh`
							: data?.currentConsumption != null
								? `Today: ${data.currentConsumption.toLocaleString("en-IN", { maximumFractionDigits: 2 })} kWh`
								: undefined
					}
				/>
			</section>

			<section className="dash-card">
				<div className="dash-card__head">
					<h2>Consumption overview</h2>
					<PeriodSelector value={period} onChange={setPeriod} />
				</div>
				{loading && !data ? (
					<p className="chart-empty" role="status">Loading...</p>
				) : error && !data ? (
					<p className="chart-empty" role="alert">{error}</p>
				) : data ? (
					<ConsumptionChart points={data.consumption} />
				) : (
					<p className="chart-empty" role="status">No consumption data is available.</p>
				)}
			</section>

			{data && (
				<div className="user-dash-panels">
					<section className="dash-card">
						<div className="dash-card__head">
							<h2>My meters ({data.meters.length} of 2 assigned)</h2>
							<Link
								to={
									activeMeter
										? `/user/meter-data?meterId=${encodeURIComponent(activeMeter.id)}`
										: "/user/meter-data"
								}
							>
								Meter data →
							</Link>
						</div>
						{data.meters.length === 0 ? (
							<p>No meters are currently assigned to your account.</p>
						) : (
							<>
								{data.meters.length >= 2 && activeMeter && (
									<div style={{ marginBottom: "10px", display: "flex", alignItems: "center", gap: "8px", flexWrap: "wrap" }}>
										<label htmlFor="enduser-meter-selector" style={{ fontSize: "0.82rem", color: "var(--text-secondary)", fontWeight: 600 }}>
											Focus meter:
										</label>
										<select
											id="enduser-meter-selector"
											aria-label="Select assigned meter"
											value={activeMeter.id}
											onChange={(e) => setSelectedMeterId(e.target.value)}
											style={{
												minHeight: "34px",
												padding: "4px 10px",
												borderRadius: "8px",
												border: "1px solid var(--control-border)",
												background: "var(--surface-background)",
												color: "var(--text-primary)",
											}}
										>
											{data.meters.map((m) => (
												<option key={m.id} value={m.id}>
													{m.meterNumber} ({meterStatusLabel[m.status]})
												</option>
											))}
										</select>
									</div>
								)}
								<ul className="user-dash-list">
									{data.meters.map((meter) => (
										<li
											key={meter.id}
											className="user-dash-list__item"
											style={
												activeMeter?.id === meter.id && data.meters.length > 1
													? { borderLeft: "3px solid var(--accent-color)", paddingLeft: "10px" }
													: undefined
											}
										>
											<div>
												<Link to={`/user/meter-data?meterId=${encodeURIComponent(meter.id)}`}>
													<strong>{meter.meterNumber}</strong>
												</Link>
												<div>
													{meter.lastReading.toLocaleString("en-IN", { maximumFractionDigits: 2 })} kWh
													{meter.lastReadingAt ? ` · ${formatDateTime(meter.lastReadingAt)}` : ""}
												</div>
												{meter.deactivatedReason && <small>Reason: {meter.deactivatedReason}</small>}
											</div>
											<StatusBadge label={meterStatusLabel[meter.status]} tone={meterStatusTone[meter.status]} />
										</li>
									))}
								</ul>
							</>
						)}
					</section>

					<section className="dash-card">
						<div className="dash-card__head">
							<h2>Recent bills</h2>
							<Link to="/user/bills">All bills →</Link>
						</div>
						{data.recentBills.length === 0 ? (
							<p>No bills generated yet.</p>
						) : (
							<ul className="user-dash-list">
								{data.recentBills.map((bill) => (
									<li key={bill.id} className="user-dash-list__item">
										<div>
											<Link to={`/user/bills/${bill.id}`}>
												<strong>{formatMonth(bill.billingMonth)}</strong>
											</Link>
											<div>
												{formatMoney(bill.amount)} · Due {formatDate(bill.dueDate)}
											</div>
										</div>
										<div style={{ display: "flex", alignItems: "center", gap: 8 }}>
											<StatusBadge label={billStatusLabel[bill.status]} tone={billStatusTone[bill.status]} />
											{bill.status !== 1 && (
												<Link to={`/user/bills/${bill.id}/pay`} className="user-dash-pay-link">
													Pay
												</Link>
											)}
										</div>
									</li>
								))}
							</ul>
						)}
					</section>

					<section className="dash-card">
						<div className="dash-card__head">
							<h2>Recent payments</h2>
							<Link to="/user/payments">Payment history →</Link>
						</div>
						{data.recentPayments.length === 0 ? (
							<p>No payment transactions yet.</p>
						) : (
							<ul className="user-dash-list">
								{data.recentPayments.map((payment) => (
									<li key={payment.id} className="user-dash-list__item">
										<div>
											<strong>{formatMoney(payment.amount)}</strong> · {formatMonth(payment.billingMonth)}
											<div>{formatDateTime(payment.createdAt)}</div>
										</div>
										<StatusBadge
											label={payment.status === 0 ? "Succeeded" : "Failed"}
											tone={payment.status === 0 ? "success" : "danger"}
										/>
									</li>
								))}
							</ul>
						)}
					</section>

					<section className="dash-card">
						<div className="dash-card__head">
							<h2>
								Alerts & notifications ({data.unreadNotifications} unread · {data.openMeterAlerts} active)
							</h2>
							<Link to="/user/alerts">View alerts →</Link>
						</div>
						{data.recentNotifications.length === 0 && data.recentAlerts.length === 0 ? (
							<p>All caught up — no unread notifications or alerts.</p>
						) : (
							<ul className="user-dash-list">
								{data.recentAlerts.slice(0, 3).map((alert) => (
									<li key={alert.id} className="user-dash-list__item">
										<div>
											<strong>Meter {alert.meterNumber} alert</strong>
											<div>{alert.details ?? "Threshold triggered"}</div>
										</div>
										<StatusBadge
											label={alert.severity === 2 ? "Critical" : alert.severity === 1 ? "Warning" : "Info"}
											tone={alert.severity === 2 ? "danger" : alert.severity === 1 ? "warning" : "neutral"}
										/>
									</li>
								))}
								{data.recentNotifications.slice(0, 3).map((notif) => (
									<li key={notif.id} className="user-dash-list__item">
										<div>
											<span>{notif.message}</span>
											<div>{formatDateTime(notif.createdAt)}</div>
										</div>
										<StatusBadge label={notif.isRead ? "Read" : "Unread"} tone={notif.isRead ? "neutral" : "active"} />
									</li>
								))}
							</ul>
						)}
					</section>
				</div>
			)}

			<section className="dash-card">
				<h2>Quick actions</h2>
				<div className="quick-actions">
					{nextUnpaidBill ? (
						<Link to={`/user/bills/${nextUnpaidBill.id}/pay`} className="quick-actions__btn quick-actions__btn--primary">
							Pay Bill ({formatMoney(nextUnpaidBill.amount)})
						</Link>
					) : (
						<Link to="/user/bills" className="quick-actions__btn quick-actions__btn--primary">
							Pay Bill
						</Link>
					)}
					<Link to="/user/bills" className="quick-actions__btn">
						View Bills
					</Link>
					<Link
						to={
							activeMeter
								? `/user/meter-data?meterId=${encodeURIComponent(activeMeter.id)}`
								: "/user/meter-data"
						}
						className="quick-actions__btn"
					>
						Meter Details
					</Link>
					<Link to="/user/payments" className="quick-actions__btn">
						Payment History
					</Link>
					<Link to="/user/support" className="quick-actions__btn">
						Contact Support{data?.openSupportTickets ? ` (${data.openSupportTickets})` : ""}
					</Link>
				</div>
			</section>
		</div>
	);
}
