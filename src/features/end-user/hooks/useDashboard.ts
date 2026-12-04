import { useCallback, useEffect, useState } from "react";
import { useAuth } from "../../../context/useAuth";
import { getErrorMessage } from "../../../services/http";
import { useDevSession } from "../../../shared/session/DevSession";
import { getDashboard } from "../services/dashboardService";
import type { DashboardData, Period } from "../types/dashboard";

export function useDashboard(period: Period) {
	const { user } = useAuth();
	const { session: devSession } = useDevSession();
	const userId = devSession?.role === "end-user" ? devSession.userId : user?.id ?? null;
	const [data, setData] = useState<DashboardData | null>(null);
	const [loading, setLoading] = useState(true);
	const [error, setError] = useState("");
	const [attempt, setAttempt] = useState(0);

	useEffect(() => {
		let cancelled = false;
		setLoading(Boolean(userId));
		setError("");
		setData(null);
		if (!userId) {
			setError("A signed-in end-user account is required to load dashboard data.");
			return () => {
				cancelled = true;
			};
		}

		setLoading(true);
		getDashboard(userId, period)
			.then((result) => {
				if (!cancelled) setData(result);
			})
			.catch((err) => {
				if (!cancelled) setError(getErrorMessage(err));
			})
			.finally(() => {
				if (!cancelled) setLoading(false);
			});
		return () => {
			cancelled = true;
		};
	}, [period, attempt, userId]);

	const retry = useCallback(() => setAttempt((n) => n + 1), []);

	return { data, loading, error, retry };
}
