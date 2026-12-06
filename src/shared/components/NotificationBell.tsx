import { useCallback, useEffect, useRef, useState } from "react";
import { getErrorMessage } from "../../services/http";
import {
	getNotifications,
	getUnreadNotificationCount,
	markAllNotificationsRead,
	markNotificationRead,
	NOTIFICATIONS_CHANGED_EVENT,
} from "../../services/notificationsService";
import type {
	NotificationDto,
	NotificationType,
} from "../../types/notifications";
import { useActiveUserId } from "../hooks/useActiveUserId";
import "./NotificationBell.css";

interface UnreadCountResult {
	userId: string;
	count: number | null;
	error: string;
}

const notificationTypeLabel: Record<NotificationType, string> = {
	0: "Billing",
	1: "Meter alert",
	2: "System",
};

function formatTimestamp(value: string): string {
	return new Date(value).toLocaleString("en-IN", {
		day: "numeric",
		month: "short",
		hour: "numeric",
		minute: "2-digit",
	});
}

function NotificationRow({
	notification,
	busyId,
	onMarkRead,
}: {
	notification: NotificationDto;
	busyId: string | null;
	onMarkRead: (id: string) => void;
}) {
	return (
		<li className={`notification-bell__item${notification.isRead ? "" : " is-unread"}`}>
			<div className="notification-bell__item-heading">
				<strong>{notificationTypeLabel[notification.type]}</strong>
				<span className="notification-bell__status">
					{notification.isRead ? "Read" : "Unread"}
				</span>
			</div>
			<p>{notification.message}</p>
			<time dateTime={notification.createdAt}>
				{formatTimestamp(notification.createdAt)}
			</time>
			{!notification.isRead && (
				<button
					type="button"
					className="notification-bell__mark"
					disabled={busyId === notification.id}
					onClick={() => onMarkRead(notification.id)}
				>
					{busyId === notification.id ? "Marking…" : "Mark as read"}
				</button>
			)}
		</li>
	);
}

export default function NotificationBell() {
	const { userId, error: identityError, isLoading: isResolvingIdentity } =
		useActiveUserId();
	const rootRef = useRef<HTMLDivElement>(null);
	const [isOpen, setIsOpen] = useState(false);
	const [countResult, setCountResult] = useState<UnreadCountResult | null>(null);
	const [notifications, setNotifications] = useState<NotificationDto[]>([]);
	const [loadedUserId, setLoadedUserId] = useState<string | null>(null);
	const [listError, setListError] = useState("");
	const [isLoadingList, setIsLoadingList] = useState(false);
	const [isRefreshing, setIsRefreshing] = useState(false);
	const [busyId, setBusyId] = useState<string | null>(null);
	const [markingAll, setMarkingAll] = useState(false);

	useEffect(() => {
		if (!userId) return;

		const controller = new AbortController();
		void getUnreadNotificationCount(userId, controller.signal)
			.then((count) => setCountResult({ userId, count, error: "" }))
			.catch((error: unknown) => {
				if (!controller.signal.aborted) {
					setCountResult({
						userId,
						count: null,
						error: getErrorMessage(error),
					});
				}
			});
		return () => controller.abort();
	}, [userId]);

	const loadLatest = useCallback(
		async (refreshCount = false) => {
			if (!userId) return;
			setIsLoadingList(true);
			setListError("");
			if (refreshCount) {
				setIsRefreshing(true);
			}

			try {
				const pageRequest = getNotifications(userId, {
					page: 1,
					pageSize: 5,
				});
				const countRequest = refreshCount
					? getUnreadNotificationCount(userId)
					: Promise.resolve<number | null>(null);
				const [page, count] = await Promise.all([pageRequest, countRequest]);
				setNotifications(page.items);
				setLoadedUserId(userId);
				if (count !== null) setCountResult({ userId, count, error: "" });
			} catch (error) {
				const message = getErrorMessage(error);
				setListError(message);
				if (refreshCount) setCountResult({ userId, count: null, error: message });
			} finally {
				setIsLoadingList(false);
				setIsRefreshing(false);
			}
		},
		[userId],
	);

	useEffect(() => {
		if (!isOpen) return;
		const handlePointerDown = (event: PointerEvent) => {
			if (!rootRef.current?.contains(event.target as Node)) setIsOpen(false);
		};
		const handleKeyDown = (event: KeyboardEvent) => {
			if (event.key === "Escape") setIsOpen(false);
		};
		document.addEventListener("pointerdown", handlePointerDown);
		window.addEventListener("keydown", handleKeyDown);
		return () => {
			document.removeEventListener("pointerdown", handlePointerDown);
			window.removeEventListener("keydown", handleKeyDown);
		};
	}, [isOpen]);

	useEffect(() => {
		if (!userId) return;
		const onChanged = () => {
			void loadLatest(true);
		};
		window.addEventListener(NOTIFICATIONS_CHANGED_EVENT, onChanged);
		return () => window.removeEventListener(NOTIFICATIONS_CHANGED_EVENT, onChanged);
	}, [loadLatest, userId]);

	async function handleMarkRead(id: string) {
		setBusyId(id);
		setListError("");
		try {
			await markNotificationRead(id);
			await loadLatest(true);
		} catch (error: unknown) {
			setListError(getErrorMessage(error));
		} finally {
			setBusyId(null);
		}
	}

	async function handleMarkAllRead() {
		setMarkingAll(true);
		setListError("");
		try {
			await markAllNotificationsRead();
			await loadLatest(true);
		} catch (error: unknown) {
			setListError(getErrorMessage(error));
		} finally {
			setMarkingAll(false);
		}
	}

	const unreadCount =
		countResult?.userId === userId ? countResult.count : null;
	const countError =
		countResult?.userId === userId ? countResult.error : "";
	const displayCount =
		unreadCount !== null && unreadCount > 99 ? "99+" : unreadCount;

	function toggleOpen() {
		const nextOpen = !isOpen;
		setIsOpen(nextOpen);
		if (nextOpen && userId && loadedUserId !== userId && !isLoadingList) {
			void loadLatest();
		}
	}

	return (
		<div className="notification-bell" ref={rootRef}>
			<button
				type="button"
				className="notification-bell__trigger"
				aria-label={
					unreadCount
						? `Notifications, ${unreadCount} unread`
						: "Notifications"
				}
				aria-expanded={isOpen}
				aria-haspopup="dialog"
				onClick={toggleOpen}
			>
				<svg
					aria-hidden="true"
					viewBox="0 0 24 24"
					fill="none"
					stroke="currentColor"
					strokeWidth="1.8"
					strokeLinecap="round"
					strokeLinejoin="round"
				>
					<path d="M18 8a6 6 0 0 0-12 0c0 7-3 7-3 9h18c0-2-3-2-3-9" />
					<path d="M10 21h4" />
				</svg>
				{unreadCount !== null && unreadCount > 0 && (
					<span className="notification-bell__count">{displayCount}</span>
				)}
			</button>
			{isOpen && (
				<section
					className="notification-bell__panel"
					role="dialog"
					aria-label="Latest notifications"
				>
					<div className="notification-bell__header">
						<div>
							<h2>Notifications</h2>
							<span>
								{unreadCount === null
									? "Unread count unavailable"
									: `${unreadCount} unread`}
							</span>
						</div>
						<div className="notification-bell__actions">
							<button
								type="button"
								onClick={() => void loadLatest(true)}
								disabled={!userId || isRefreshing || isLoadingList}
							>
								{isRefreshing ? "Refreshing…" : "Refresh"}
							</button>
							<button
								type="button"
								disabled={!userId || markingAll || !unreadCount}
								onClick={() => void handleMarkAllRead()}
							>
								{markingAll ? "Marking…" : "Mark all as read"}
							</button>
						</div>
					</div>

					{isResolvingIdentity ? (
						<p className="notification-bell__state" role="status">
							Loading account…
						</p>
					) : identityError ? (
						<p className="notification-bell__error" role="alert">
							{identityError}
						</p>
					) : !userId ? (
						<p className="notification-bell__state" role="status">
							Notification account is unavailable.
						</p>
					) : isLoadingList && loadedUserId !== userId ? (
						<p className="notification-bell__state" role="status">
							Loading notifications…
						</p>
					) : listError ? (
						<div className="notification-bell__error" role="alert">
							<p>{listError}</p>
							<button type="button" onClick={() => void loadLatest(true)}>
								Try again
							</button>
						</div>
					) : notifications.length === 0 ? (
						<p className="notification-bell__state" role="status">
							No notifications yet.
						</p>
					) : (
						<ul className="notification-bell__list">
							{notifications.map((notification) => (
								<NotificationRow
									key={notification.id}
									notification={notification}
									busyId={busyId}
									onMarkRead={(id) => void handleMarkRead(id)}
								/>
							))}
						</ul>
					)}

					{countError && (
						<p className="notification-bell__error" role="alert">
							Unread count: {countError}
						</p>
					)}
				</section>
			)}
		</div>
	);
}
