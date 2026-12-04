import http from "../../../services/http";
import type { DashboardData, Period } from "../types/dashboard";

interface EndUserDashboardResponse {
	userName: string;
	currentConsumptionKwh: number | null;
	thisMonthBillAmount: number | null;
}

interface ConsumptionPointResponse {
	label: string;
	valueKwh: number;
}

export async function getDashboard(
	userId: string,
	period: Period,
): Promise<DashboardData> {
	const [dashboardResponse, consumptionResponse] = await Promise.all([
		http.get<EndUserDashboardResponse>("/api/dashboard/end-user", {
			params: { userId },
		}),
		http.get<ConsumptionPointResponse[]>("/api/dashboard/consumption", {
			params: { scope: "user", id: userId, range: period },
		}),
	]);

	const consumption = consumptionResponse.data.map((point) => ({
		label: point.label,
		value: point.valueKwh,
	}));
	const currentConsumption =
		period === "day"
			? dashboardResponse.data.currentConsumptionKwh
			: consumption.length > 0
				? consumption.reduce((total, point) => total + point.value, 0)
				: null;

	return {
		userName: dashboardResponse.data.userName,
		currentConsumption,
		currentBill: dashboardResponse.data.thisMonthBillAmount,
		activeMeters: null,
		unreadAlerts: null,
		consumption,
	};
}
