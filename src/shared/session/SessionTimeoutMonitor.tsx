import { useEffect } from "react";
import { useNavigate } from "react-router-dom";
import { useAuth } from "../../context";
import { loadClientPolicy } from "../../services/clientPolicy";
import { recordLogout } from "../../services/authService";
import { useDevSession } from "./DevSession";
import { rotateNavEpoch } from "./navHistory";

const ACTIVITY_THROTTLE_MS = 10_000;

export default function SessionTimeoutMonitor() {
	const { user, logout } = useAuth();
	const { session: devSession, clearSession: clearDevSession } = useDevSession();
	const navigate = useNavigate();

	const hasActiveSession = Boolean(user || devSession);

	useEffect(() => {
		if (!hasActiveSession) return;
		const controller = new AbortController();
		let timer = 0;
		let timeoutMs = 30 * 60_000;
		let disposed = false;
		let lastActivityAt = 0;

		const expire = () => {
			if (disposed) return;
			disposed = true;
			void recordLogout()
				.catch(() => undefined)
				.finally(() => {
					navigate("/session-expired", { replace: true });
					window.setTimeout(() => {
						rotateNavEpoch();
						clearDevSession();
						logout();
					}, 0);
				});
		};

		const scheduleTimer = () => {
			window.clearTimeout(timer);
			timer = window.setTimeout(expire, timeoutMs);
		};

		const onActivity = (event: Event) => {
			const now = Date.now();
			if (event.type === "mousemove" && now - lastActivityAt < ACTIVITY_THROTTLE_MS) {
				return;
			}
			lastActivityAt = now;
			scheduleTimer();
		};

		const activityEvents: (keyof WindowEventMap)[] = ["pointerdown", "keydown", "touchstart", "mousemove"];
		for (const event of activityEvents) window.addEventListener(event, onActivity, { passive: true });
		void loadClientPolicy(controller.signal)
			.then((settings) => {
				if (!disposed && Number.isFinite(settings.autoLogoutMinutes) && settings.autoLogoutMinutes >= 1) {
					timeoutMs = settings.autoLogoutMinutes * 60_000;
					scheduleTimer();
				}
			})
			.catch(() => undefined);

		scheduleTimer();
		return () => {
			disposed = true;
			controller.abort();
			window.clearTimeout(timer);
			for (const event of activityEvents) window.removeEventListener(event, onActivity);
		};
	}, [clearDevSession, hasActiveSession, logout, navigate]);

	return null;
}
