import { useDevSession } from "../../../shared/session/DevSession";

export function useActiveZoneId(): string | null {
	const { session } = useDevSession();
	return session?.role === "zone" ? session.zoneId : null;
}
