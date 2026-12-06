import http from "../../../services/http";
import { getScopedConsumption } from "../../../services/consumptionService";
import type { EnterpriseDashboardDto } from "../types/Enterprise";
import type {
  ConsumptionPointDto,
  ConsumptionRange,
} from "../../../types/consumption";

export async function getEnterpriseDashboard(
  signal?: AbortSignal,
): Promise<EnterpriseDashboardDto> {
  const { data } = await http.get<EnterpriseDashboardDto>(
    "/api/dashboard/enterprise",
    { signal },
  );
  return data;
}

export async function getEnterpriseConsumption(
  range: ConsumptionRange,
  signal?: AbortSignal,
): Promise<ConsumptionPointDto[]> {
  return getScopedConsumption("enterprise", undefined, range, signal);
}
