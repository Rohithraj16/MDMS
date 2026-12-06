import { useAuth } from "../../../context";
import { useDevSession } from "../../../shared/session/DevSession";

export function useActiveZoneId(): string | null {
	const { session } = useDevSession();
	const { user } = useAuth();

	if (session) {
		return session.role === "zone" ? session.zoneId : null;
	}

	return user?.role === "ZoneAdmin" ? user.zoneId : null;
}
