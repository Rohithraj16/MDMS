import { useAuth } from "../../../context";
import { useDevSession } from "../../../shared/session/DevSession";

export function useActiveCustomerId(): string | null {
	const { session } = useDevSession();
	const { user } = useAuth();

	if (session) {
		return session.role === "end-user" ? session.userId : null;
	}

	return user?.role === "EndUser" ? user.id : null;
}
