import { useCallback, useEffect, useState } from "react";
import { getErrorMessage } from "../../../services/http";
import { useActiveCustomerId } from "./useActiveCustomerId";
import { getConsumption, getEndUserDashboard } from "../services/dashboardService";
import type { DashboardData, Period } from "../types/dashboard";

export function useDashboard(period: Period) {
	const userId = useActiveCustomerId();
	const [data, setData] = useState<DashboardData | null>(null);
	const [error, setError] = useState("");
	const [loadedKey, setLoadedKey] = useState("");
	const [attempt, setAttempt] = useState(0);

	const activeKey = userId ? `${userId}:${period}` : "";

	useEffect(() => {
		if (!userId) return;
		const controller = new AbortController();
		Promise.all([
			getEndUserDashboard(userId, controller.signal),
			getConsumption(userId, period, controller.signal),
		])
			.then(([dashboard, consumption]) => {
				if (controller.signal.aborted) return;
				setData({
					userName: dashboard.userName,
					zoneName: dashboard.zoneName,
					currentConsumption: dashboard.currentConsumptionKwh,
					currentMonthConsumption: dashboard.currentMonthConsumptionKwh ?? 0,
					currentBill: dashboard.thisMonthBillAmount,
					nextDueDate: dashboard.thisMonthBillDueDate,
					activeMeters: dashboard.activeMeterCount,
					unreadNotifications: dashboard.unreadAlertCount,
					openMeterAlerts: dashboard.openMeterAlertCount ?? 0,
					openSupportTickets: dashboard.openSupportTicketCount ?? 0,
					outstandingBalance: dashboard.outstandingBalance,
					lastPaymentAmount: dashboard.lastPaymentAmount,
					lastPaymentPaidOn: dashboard.lastPaymentPaidOn,
					latestReadingValue: dashboard.latestReadingValue ?? null,
					dataSourceMeterNumber: dashboard.dataSourceMeterNumber,
					lastSyncedAt: dashboard.lastSyncedTime,
					meters: dashboard.meters ?? [],
					recentBills: dashboard.recentBills ?? [],
					recentPayments: dashboard.recentPayments ?? [],
					recentNotifications: dashboard.recentNotifications ?? [],
					recentAlerts: dashboard.recentAlerts ?? [],
					consumption,
				});
				setError("");
				setLoadedKey(activeKey);
			})
			.catch((err) => {
				if (!controller.signal.aborted) {
					setError(getErrorMessage(err));
					setLoadedKey(activeKey);
				}
			});

		return () => controller.abort();
	}, [activeKey, attempt, period, userId]);

	useEffect(() => {
		if (!userId) return;
		const timer = window.setInterval(() => setAttempt((value) => value + 1), 10_000);
		return () => window.clearInterval(timer);
	}, [userId]);

	const retry = useCallback(() => setAttempt((n) => n + 1), []);

	const loading = Boolean(userId) && data === null && loadedKey !== activeKey;
	const resolvedError = !userId
		? "A signed-in end-user account is required to load dashboard data."
		: error;

	return { data, loading, error: resolvedError, retry };
}
