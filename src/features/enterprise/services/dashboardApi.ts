import http from "../../../services/http";
import type { EnterpriseDashboardDto } from "../types/Enterprise";

export async function getEnterpriseDashboard(
  signal?: AbortSignal,
): Promise<EnterpriseDashboardDto> {
  const { data } = await http.get<EnterpriseDashboardDto>(
    "/api/dashboard/enterprise",
    { signal },
  );
  return data;
}
