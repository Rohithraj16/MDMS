import { useEffect, useState } from "react";
import { getErrorMessage } from "../../../services/http";
import EmptyState from "../../../shared/components/EmptyState";
import PageHeader from "../../../shared/components/PageHeader";
import Tabs, { type TabItem } from "../../../shared/components/Tabs";
import { getNotifications } from "../../../services/notificationsService";
import type {
	NotificationDto,
	NotificationFilter,
	NotificationType,
} from "../../../types/notifications";
import { useActiveCustomerId } from "../hooks/useActiveCustomerId";
import "./AlertsPage.css";

const filterTabs: TabItem<NotificationFilter>[] = [
	{ value: "all", label: "All" },
	{ value: "unread", label: "Unread" },
];

const notificationTypeLabel: Record<NotificationType, string> = {
	0: "Billing",
	1: "Meter alert",
	2: "System",
};

function formatDate(value: string) {
	return new Date(value).toLocaleString("en-IN", {
		day: "numeric",
		month: "short",
		year: "numeric",
		hour: "numeric",
		minute: "2-digit",
	});
}

function NotificationItem({ notification }: { notification: NotificationDto }) {
	const type = notificationTypeLabel[notification.type];

	return (
		<li>
			<article className={`notification-card${notification.isRead ? "" : " notification-card--unread"}`}>
				<div className="notification-card__marker" aria-hidden="true">{type.slice(0, 1)}</div>
				<div className="notification-card__body">
					<div className="notification-card__title-row">
						<h2>{type}</h2>
						{!notification.isRead && <span className="notification-unread-label"><i />Unread</span>}
					</div>
					<p>{notification.message}</p>
					<div className="notification-card__meta"><time dateTime={notification.createdAt}>{formatDate(notification.createdAt)}</time></div>
				</div>
			</article>
		</li>
	);
}

export default function AlertsPage() {
	const userId = useActiveCustomerId();
	const [filter, setFilter] = useState<NotificationFilter>("all");
	const [requestState, setRequestState] = useState<{
		key: string;
		notifications: NotificationDto[];
		error: string;
		loading: boolean;
	}>({ key: "", notifications: [], error: "", loading: true });
	const [attempt, setAttempt] = useState(0);
	const requestKey = `${userId ?? ""}:${filter}:${attempt}`;
	const isCurrentRequest = requestState.key === requestKey;
	const notifications = isCurrentRequest ? requestState.notifications : [];
	const loading = Boolean(userId) && (!isCurrentRequest || requestState.loading);
	const error = userId
		? isCurrentRequest
			? requestState.error
			: ""
		: "A signed-in end-user account is required to load notifications.";

	useEffect(() => {
		const controller = new AbortController();
		if (!userId) {
			return () => controller.abort();
		}

		getNotifications(
			userId,
			{ isRead: filter === "unread" ? false : undefined },
			controller.signal,
		)
			.then((result) => {
				setRequestState({
					key: requestKey,
					notifications: result.items,
					error: "",
					loading: false,
				});
			})
			.catch((requestError: unknown) => {
				if (!controller.signal.aborted) {
					setRequestState({
						key: requestKey,
						notifications: [],
						error: getErrorMessage(requestError),
						loading: false,
					});
				}
			});
		return () => controller.abort();
	}, [filter, attempt, requestKey, userId]);

	const unreadCount = filter === "unread"
		? notifications.length
		: notifications.filter((notification) => !notification.isRead).length;

	return (
		<section className="alerts-page">
			<PageHeader title="Alerts and notifications" subtitle="Updates about your bills, payments and meter activity." />
			<div className="alerts-toolbar">
				<Tabs items={filterTabs} value={filter} onChange={setFilter} ariaLabel="Filter notifications" />
				<span className="alerts-unread-count">{unreadCount} unread</span>
			</div>
			{loading ? <p className="alerts-state" role="status">Loading notifications…</p> : error ? (
				<div className="alerts-error" role="alert"><span>{error}</span><button type="button" onClick={() => setAttempt((value) => value + 1)}>Try again</button></div>
			) : notifications.length === 0 ? (
				<EmptyState title={filter === "unread" ? "You’re all caught up" : "No notifications yet"} description={filter === "unread" ? "You have no unread notifications." : "New bill, payment and meter updates will appear here."} />
			) : (
				<ul className="notification-list" aria-label={`${filter === "unread" ? "Unread" : "All"} notifications`}>
					{notifications.map((notification) => <NotificationItem key={notification.id} notification={notification} />)}
				</ul>
			)}
		</section>
	);
}
