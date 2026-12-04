import http from "../../../services/http";
import type {
	ConsumptionPointDto,
	EndUserDashboardDto,
	Period,
} from "../types/dashboard";

export async function getEndUserDashboard(
	userId: string,
	signal?: AbortSignal,
): Promise<EndUserDashboardDto> {
	const { data } = await http.get<EndUserDashboardDto>(
		"/api/dashboard/end-user",
		{ params: { userId }, signal },
	);
	return data;
}

export async function getConsumption(
	userId: string,
	range: Period,
	signal?: AbortSignal,
): Promise<ConsumptionPointDto[]> {
	const { data } = await http.get<ConsumptionPointDto[]>(
		"/api/dashboard/consumption",
		{ params: { scope: "user", id: userId, range }, signal },
	);
	return data;
}
