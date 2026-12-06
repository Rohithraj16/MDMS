import http from "../../../services/http";
import { getScopedConsumption } from "../../../services/consumptionService";
import type {
	ConsumptionPointDto,
	ConsumptionRange,
} from "../../../types/consumption";
import type { PagedResultDto } from "../types/common";
import type {
	AlertDto,
	AlertStatusFilter,
	CustomerDetailsDto,
	CustomerListItemDto,
	DashboardPeriod,
	ZoneDashboardDto,
	ZoneSettingsDto,
	ZoneTrendDto,
} from "../types/Zone";

export async function getCustomers(
	zoneId: string,
	page = 1,
	pageSize = 100,
	signal?: AbortSignal,
): Promise<PagedResultDto<CustomerListItemDto>> {
	const { data } = await http.get<PagedResultDto<CustomerListItemDto>>(
		"/api/customers",
		{
			params: { zoneId, page, pageSize },
			signal,
		},
	);
	return data;
}

export async function getCustomerDetails(
	customerId: string,
	signal?: AbortSignal,
): Promise<CustomerDetailsDto> {
	const { data } = await http.get<CustomerDetailsDto>(
		`/api/customers/${encodeURIComponent(customerId)}`,
		{ signal },
	);
	return data;
}

export async function getZoneDashboard(
	zoneId: string,
	period: DashboardPeriod,
	signal?: AbortSignal,
): Promise<ZoneDashboardDto> {
	const { data } = await http.get<ZoneDashboardDto>(
		`/api/zones/${encodeURIComponent(zoneId)}/dashboard`,
		{ params: { period }, signal },
	);
	return data;
}

export async function getZoneTrend(
	zoneId: string,
	from: string,
	to: string,
	meterId?: string,
	signal?: AbortSignal,
): Promise<ZoneTrendDto> {
	const { data } = await http.get<ZoneTrendDto>("/api/reports/zone-trend", {
		params: { zoneId, from, to, meterId: meterId || undefined },
		signal,
	});
	return data;
}

export async function getZoneAlerts(
	zoneId: string,
	status?: AlertStatusFilter,
	signal?: AbortSignal,
): Promise<PagedResultDto<AlertDto>> {
	const { data } = await http.get<PagedResultDto<AlertDto>>("/api/alerts", {
		params: { zoneId, page: 1, pageSize: 100, status },
		signal,
	});
	return data;
}

export async function getZoneSettings(
	zoneId: string,
	signal?: AbortSignal,
): Promise<ZoneSettingsDto> {
	const { data } = await http.get<ZoneSettingsDto>("/api/settings/zone", {
		params: { zoneId },
		signal,
	});
	return data;
}

export async function getZoneConsumption(
	zoneId: string,
	range: ConsumptionRange,
	signal?: AbortSignal,
): Promise<ConsumptionPointDto[]> {
	return getScopedConsumption("zone", zoneId, range, signal);
}
