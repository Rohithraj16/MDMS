import http from "../../../services/http";
import type {
  ZoneComparisonDto,
  ZoneComparisonPeriod,
} from "../types/Enterprise";

export async function getZoneComparison(
  period: ZoneComparisonPeriod,
  signal?: AbortSignal,
): Promise<ZoneComparisonDto[]> {
  const { data } = await http.get<ZoneComparisonDto[]>(
    "/api/reports/zone-comparison",
    { params: { period }, signal },
  );
  return data;
}
