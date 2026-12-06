import { useEffect, useState } from "react";
import { getErrorMessage } from "../../services/http";
import { getNotificationPreferences } from "../../services/notificationsService";
import type {
	NotificationPreferencesDto,
	NotificationType,
} from "../../types/notifications";
import { useActiveUserId } from "../hooks/useActiveUserId";

const notificationTypeLabel: Record<NotificationType, string> = {
	0: "Billing",
	1: "Meter alert",
	2: "System",
};

export default function NotificationPreferencesPanel() {
	const { userId, error: identityError, isLoading: isResolvingIdentity } =
		useActiveUserId();
	const [requestState, setRequestState] = useState<{
		userId: string;
		attempt: number;
		preferences: NotificationPreferencesDto | null;
		error: string;
	}>({ userId: "", attempt: -1, preferences: null, error: "" });
	const [attempt, setAttempt] = useState(0);

	useEffect(() => {
		if (!userId) return;

		const controller = new AbortController();
		void getNotificationPreferences(userId, controller.signal)
			.then((preferences) => {
				if (!controller.signal.aborted) {
					setRequestState({ userId, attempt, preferences, error: "" });
				}
			})
			.catch((requestError: unknown) => {
				if (!controller.signal.aborted) {
					setRequestState({
						userId,
						attempt,
						preferences: null,
						error: getErrorMessage(requestError),
					});
				}
			});
		return () => controller.abort();
	}, [userId, attempt]);

	const matchingState =
		requestState.userId === userId && requestState.attempt === attempt
			? requestState
			: null;

	if (isResolvingIdentity || (userId && !matchingState)) {
		return <p role="status">Loading notification preferences…</p>;
	}

	if (!userId && !isResolvingIdentity) {
		return (
			<p role={identityError ? "alert" : "status"}>
				{identityError || "Notification account is unavailable."}
			</p>
		);
	}

	if (identityError || matchingState?.error) {
		return (
			<div role="alert">
				<p>{identityError || matchingState?.error}</p>
				<button type="button" onClick={() => setAttempt((value) => value + 1)}>
					Try again
				</button>
			</div>
		);
	}

	return (
		<section className="notification-preferences">
			<h2>Notification preferences</h2>
			<p className="profile-description">
				Preferences returned by the notification API. These settings are
				read-only in the current backend contract.
			</p>
			{matchingState?.preferences?.preferences.length ? (
				<ul className="notification-preferences__list">
					{matchingState.preferences.preferences.map((preference) => (
						<li key={preference.type}>
							<span>{notificationTypeLabel[preference.type]}</span>
							<strong>
								{preference.isEnabled ? "Enabled" : "Disabled"}
							</strong>
						</li>
					))}
				</ul>
			) : (
				<p role="status">No notification preferences are configured.</p>
			)}
			<p className="notification-preferences__note">
				Email and SMS delivery preferences cannot be changed here: the current
				API exposes notification-type preferences only and has no update
				operation.
			</p>
		</section>
	);
}
