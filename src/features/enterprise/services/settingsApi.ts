import http from "../../../services/http";
import type { EnterpriseSettingsDto } from "../types/Enterprise";

export async function getEnterpriseSettings(
  signal?: AbortSignal,
): Promise<EnterpriseSettingsDto> {
  const { data } = await http.get<EnterpriseSettingsDto>(
    "/api/settings/enterprise",
    { signal },
  );
  return data;
}
