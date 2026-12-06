import { useEffect, useState } from "react";
import { useAuth } from "../../context";
import { getMe } from "../../services/authService";
import { getErrorMessage } from "../../services/http";
import { useDevSession } from "../session/DevSession";

interface ResolvedIdentity {
	token: string;
	userId: string | null;
	error: string;
}

export function useActiveUserId() {
	const { user } = useAuth();
	const { session } = useDevSession();
	const sessionToken = session?.token ?? null;
	const storedSessionUserId =
		session && "userId" in session ? session.userId : null;
	const [resolvedIdentity, setResolvedIdentity] =
		useState<ResolvedIdentity | null>(null);

	useEffect(() => {
		if (!sessionToken || storedSessionUserId) {
			return;
		}

		let isActive = true;
		void getMe(sessionToken)
			.then((profile) => {
				if (isActive) {
					setResolvedIdentity({
						token: sessionToken,
						userId: profile.id,
						error: "",
					});
				}
			})
			.catch((error: unknown) => {
				if (isActive) {
					setResolvedIdentity({
						token: sessionToken,
						userId: null,
						error: getErrorMessage(error),
					});
				}
			});

		return () => {
			isActive = false;
		};
	}, [sessionToken, storedSessionUserId]);

	if (storedSessionUserId) {
		return { userId: storedSessionUserId, error: "", isLoading: false };
	}

	if (sessionToken) {
		const identity =
			resolvedIdentity?.token === sessionToken ? resolvedIdentity : null;
		return {
			userId: identity?.userId ?? null,
			error: identity?.error ?? "",
			isLoading: !identity,
		};
	}

	return { userId: user?.id ?? null, error: "", isLoading: false };
}
