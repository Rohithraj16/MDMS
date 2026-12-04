import { useCallback, useEffect, useState } from "react";
import { getErrorMessage } from "../../../services/http";
import { useActiveCustomerId } from "./useActiveCustomerId";
import { getConsumption, getEndUserDashboard } from "../services/dashboardService";
import type { DashboardData, Period } from "../types/dashboard";

export function useDashboard(period: Period) {
	const userId = useActiveCustomerId();
	const [requestState, setRequestState] = useState<{
		key: string;
		data: DashboardData | null;
		error: string;
		loading: boolean;
	}>({ key: "", data: null, error: "", loading: true });
	const [attempt, setAttempt] = useState(0);
	const requestKey = `${userId ?? ""}:${period}:${attempt}`;
	const isCurrentRequest = requestState.key === requestKey;
	const data = isCurrentRequest ? requestState.data : null;
	const loading = Boolean(userId) && (!isCurrentRequest || requestState.loading);
	const error = userId
		? isCurrentRequest
			? requestState.error
			: ""
		: "A signed-in end-user account is required to load dashboard data.";

	useEffect(() => {
		const controller = new AbortController();
		if (!userId) {
			return () => {
				controller.abort();
			};
		}

		Promise.all([
			getEndUserDashboard(userId, controller.signal),
			getConsumption(userId, period, controller.signal),
		])
			.then(([dashboard, consumption]) => {
				const currentConsumption =
					period === "day"
						? dashboard.currentConsumptionKwh
						: consumption.length > 0
							? consumption.reduce((total, point) => total + point.valueKwh, 0)
							: null;

				setRequestState({
					key: requestKey,
					data: {
						userName: dashboard.userName,
						currentConsumption,
						currentBill: dashboard.thisMonthBillAmount,
						activeMeters: null,
						unreadAlerts: null,
						consumption,
					},
					error: "",
					loading: false,
				});
			})
			.catch((err) => {
				if (!controller.signal.aborted) {
					setRequestState({
						key: requestKey,
						data: null,
						error: getErrorMessage(err),
						loading: false,
					});
				}
			});
		return () => {
			controller.abort();
		};
	}, [period, attempt, userId, requestKey]);

	const retry = useCallback(() => setAttempt((n) => n + 1), []);

	return { data, loading, error, retry };
}
