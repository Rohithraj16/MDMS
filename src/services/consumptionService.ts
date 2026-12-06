import http from "./http";
import type {
  ConsumptionPointDto,
  ConsumptionRange,
  ConsumptionScope,
} from "../types/consumption";

export async function getScopedConsumption(
  scope: ConsumptionScope,
  id: string | undefined,
  range: ConsumptionRange,
  signal?: AbortSignal,
): Promise<ConsumptionPointDto[]> {
  const { data } = await http.get<ConsumptionPointDto[]>(
    "/api/dashboard/consumption",
    { params: { scope, id, range }, signal },
  );
  return data;
}
