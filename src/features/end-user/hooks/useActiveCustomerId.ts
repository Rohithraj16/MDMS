import { useDevSession } from "../../../shared/session/DevSession";

export function useActiveCustomerId(): string | null {
	const { session } = useDevSession();
	return session?.role === "end-user" ? session.userId : null;
}
