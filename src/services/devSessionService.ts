import http from "./http";
import type { DevRole, DevSession } from "../shared/session/DevSession";

interface DevelopmentBootstrapResponse {
	accessToken: string;
	expiresAt: string;
}

interface PagedResult<T> {
	items: T[];
}

interface IdItem {
	id: string;
}

export async function createDevSession(role: DevRole): Promise<DevSession> {
	const { data: bootstrap } = await http.post<DevelopmentBootstrapResponse>(
		"/api/dev-auth/bootstrap",
		{ role },
	);
	const headers = { Authorization: `Bearer ${bootstrap.accessToken}` };

	if (role === "end-user") {
		const { data } = await http.get<PagedResult<IdItem>>("/api/customers", {
			headers,
			params: { page: 1, pageSize: 1 },
		});
		const customer = data.items[0];
		if (!customer) throw new Error("The API returned no seeded customers.");
		return {
			role,
			userId: customer.id,
			token: bootstrap.accessToken,
			expiresAt: bootstrap.expiresAt,
		};
	}

	if (role === "zone") {
		const { data } = await http.get<PagedResult<IdItem>>("/api/zones", {
			headers,
			params: { page: 1, pageSize: 1 },
		});
		const zone = data.items[0];
		if (!zone) throw new Error("The API returned no seeded zones.");
		return {
			role,
			zoneId: zone.id,
			token: bootstrap.accessToken,
			expiresAt: bootstrap.expiresAt,
		};
	}

	return {
		role,
		token: bootstrap.accessToken,
		expiresAt: bootstrap.expiresAt,
	};
}
