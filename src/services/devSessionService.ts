import http from "./http";
import { getMe } from "./authService";
import type { DevRole, DevSession } from "../shared/session/DevSession";

interface DevelopmentBootstrapResponse {
	accessToken: string;
	expiresAt: string;
}

export async function createDevSession(role: DevRole): Promise<DevSession> {
	const { data: bootstrap } = await http.post<DevelopmentBootstrapResponse>(
		"/api/dev-auth/bootstrap",
		{ role },
	);
	const user = await getMe(bootstrap.accessToken);

	if (role === "end-user") {
		if (user.role !== "EndUser") {
			throw new Error("The development API returned an account with the wrong role.");
		}
		return {
			role,
			userId: user.id,
			token: bootstrap.accessToken,
			expiresAt: bootstrap.expiresAt,
		};
	}

	if (role === "zone") {
		if (user.role !== "ZoneAdmin" || !user.zoneId) {
			throw new Error("The development API returned no assigned zone.");
		}
		return {
			role,
			zoneId: user.zoneId,
			userId: user.id,
			token: bootstrap.accessToken,
			expiresAt: bootstrap.expiresAt,
		};
	}

	if (user.role !== "Enterprise") {
		throw new Error("The development API returned an account with the wrong role.");
	}
	return {
		role,
		userId: user.id,
		token: bootstrap.accessToken,
		expiresAt: bootstrap.expiresAt,
	};
}
