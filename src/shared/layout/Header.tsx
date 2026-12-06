import { useCallback, useEffect, useRef, useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { useAuth } from "../../context";
import { getErrorMessage } from "../../services/http";
import {
	getLatestNotifications,
	getUnreadNotificationCount,
	markAllNotificationsRead,
	markNotificationRead,
	NOTIFICATIONS_CHANGED_EVENT,
	type NotificationItemDto,
} from "../../services/notificationsService";
import { ROLE_LABELS } from "./menuConfig";
import ThemeToggle from "../theme/ThemeToggle";
import { useDevSession } from "../session/DevSession";

interface HeaderProps {
	menuOpen: boolean;
	onToggleMenu: () => void;
}

function formatNotificationType(type: NotificationItemDto["type"]): string {
	if (typeof type === "string") return type;
	if (type === 0) return "Billing";
	if (type === 1) return "MeterAlert";
	return "System";
}

export default function Header({ menuOpen, onToggleMenu }: HeaderProps) {
	const navigate = useNavigate();
	const { user, logout } = useAuth();
	const { session: devSession, clearSession: clearDevSession } = useDevSession();
	const [unreadCount, setUnreadCount] = useState(0);
	const [bellOpen, setBellOpen] = useState(false);
	const [latest, setLatest] = useState<NotificationItemDto[]>([]);
	const [loadingBell, setLoadingBell] = useState(false);
	const [bellError, setBellError] = useState("");
	const [busyAction, setBusyAction] = useState(false);
	const bellContainerRef = useRef<HTMLDivElement | null>(null);

	const devRoleLabels = {
		"end-user": ROLE_LABELS.EndUser,
		zone: ROLE_LABELS.ZoneAdmin,
		enterprise: ROLE_LABELS.Enterprise,
	} as const;
	const roleLabel = devSession
		? devRoleLabels[devSession.role]
		: user
			? ROLE_LABELS[user.role]
			: null;
	const alertsPath =
		devSession?.role === "enterprise" || user?.role === "Enterprise"
			? "/enterprise/alerts"
			: devSession?.role === "zone" || user?.role === "ZoneAdmin"
				? "/zone/alerts"
				: "/user/alerts";

	const refreshUnreadCount = useCallback(async (signal?: AbortSignal) => {
		try {
			const count = await getUnreadNotificationCount(signal);
			setUnreadCount(count);
		} catch {
			// Ignore transient/canceled unread badge errors
		}
	}, []);

	const loadLatest = useCallback(async () => {
		setLoadingBell(true);
		setBellError("");
		try {
			const [items, count] = await Promise.all([
				getLatestNotifications(5),
				getUnreadNotificationCount(),
			]);
			setLatest(items);
			setUnreadCount(count);
		} catch (error: unknown) {
			setBellError(getErrorMessage(error));
		} finally {
			setLoadingBell(false);
		}
	}, []);

	useEffect(() => {
		if (!user && !devSession) return;
		const controller = new AbortController();
		void refreshUnreadCount(controller.signal);

		const handleChanged = () => {
			void refreshUnreadCount();
			if (bellOpen) {
				void loadLatest();
			}
		};
		window.addEventListener(NOTIFICATIONS_CHANGED_EVENT, handleChanged);
		return () => {
			controller.abort();
			window.removeEventListener(NOTIFICATIONS_CHANGED_EVENT, handleChanged);
		};
	}, [bellOpen, devSession, loadLatest, refreshUnreadCount, user]);

	useEffect(() => {
		if (!bellOpen) return;
		const handleOutside = (event: MouseEvent) => {
			if (bellContainerRef.current && !bellContainerRef.current.contains(event.target as Node)) {
				setBellOpen(false);
			}
		};
		document.addEventListener("mousedown", handleOutside);
		return () => document.removeEventListener("mousedown", handleOutside);
	}, [bellOpen]);

	async function handleMarkRead(id: string) {
		setBusyAction(true);
		setBellError("");
		try {
			await markNotificationRead(id);
			await loadLatest();
		} catch (error: unknown) {
			setBellError(getErrorMessage(error));
		} finally {
			setBusyAction(false);
		}
	}

	async function handleMarkAllRead() {
		setBusyAction(true);
		setBellError("");
		try {
			await markAllNotificationsRead();
			await loadLatest();
		} catch (error: unknown) {
			setBellError(getErrorMessage(error));
		} finally {
			setBusyAction(false);
		}
	}

	const displayName = user?.name || (devSession ? devRoleLabels[devSession.role] : "Account");
	const initials = displayName
		.split(/\s+/)
		.filter(Boolean)
		.slice(0, 2)
		.map((part) => part[0]?.toUpperCase() ?? "")
		.join("") || "U";

	return (
		<header className="app-header">
			<button
				type="button"
				className="app-header__menu"
				onClick={onToggleMenu}
				aria-label={menuOpen ? "Close menu" : "Open menu"}
				aria-expanded={menuOpen}
			>
				☰
			</button>
			<div className="app-header__title-group">
				<span className="app-header__title">Meter Data Management System</span>
			</div>
			<div className="app-header__right">
				{roleLabel && <span className="app-header__badge">{roleLabel}</span>}
				<div className="app-header__bell-wrap" ref={bellContainerRef}>
					<button
						type="button"
						className="app-header__bell-btn"
						aria-label={`Notifications (${unreadCount} unread)`}
						aria-expanded={bellOpen}
						onClick={() => {
							const next = !bellOpen;
							setBellOpen(next);
							if (next) {
								void loadLatest();
							}
						}}
					>
						<svg
							width="17"
							height="17"
							viewBox="0 0 24 24"
							fill="none"
							stroke="currentColor"
							strokeWidth="2"
							strokeLinecap="round"
							strokeLinejoin="round"
							aria-hidden="true"
						>
							<path d="M6 8a6 6 0 0 1 12 0c0 7 3 9 3 9H3s3-2 3-9" />
							<path d="M10.3 21a1.94 1.94 0 0 0 3.4 0" />
						</svg>
						{unreadCount > 0 && (
							<span className="app-header__bell-count">{unreadCount > 99 ? "99+" : unreadCount}</span>
						)}
					</button>
					{bellOpen && (
						<div className="app-header__bell-menu" role="dialog" aria-label="Latest notifications">
							<div className="app-header__bell-head">
								<strong>Notifications</strong>
								<button
									type="button"
									className="app-header__bell-markall"
									onClick={() => void handleMarkAllRead()}
									disabled={busyAction || unreadCount === 0}
								>
									Mark all read
								</button>
							</div>
							{loadingBell ? (
								<p className="app-header__bell-state" role="status">Loading notifications…</p>
							) : bellError ? (
								<p className="app-header__bell-error" role="alert">{bellError}</p>
							) : latest.length === 0 ? (
								<p className="app-header__bell-state">No notifications yet.</p>
							) : (
								<ul className="app-header__bell-list">
									{latest.map((item) => (
										<li
											key={item.id}
											className={`app-header__bell-item${item.isRead ? "" : " is-unread"}`}
										>
											<div className="app-header__bell-item-body">
												<span className="app-header__bell-type">{formatNotificationType(item.type)}</span>
												<p>{item.message}</p>
												<time dateTime={item.createdAt}>
													{new Date(item.createdAt).toLocaleString("en-IN", {
														day: "numeric",
														month: "short",
														hour: "2-digit",
														minute: "2-digit",
													})}
												</time>
											</div>
											{!item.isRead && (
												<button
													type="button"
													className="app-header__bell-readbtn"
													onClick={() => void handleMarkRead(item.id)}
													disabled={busyAction}
												>
													Mark read
												</button>
											)}
										</li>
									))}
								</ul>
							)}
							<div className="app-header__bell-foot">
								<Link to={alertsPath} onClick={() => setBellOpen(false)}>
									View all alerts & notifications →
								</Link>
							</div>
						</div>
					)}
				</div>
				<ThemeToggle />
				<Link to="/profile" className="app-header__profile-link" aria-label={`Open profile for ${displayName}`}>
					<span className="app-header__avatar" aria-hidden="true">{initials}</span>
					<span className="app-header__profile-name">{displayName}</span>
				</Link>
				<button
					type="button"
					className="app-header__logout"
					onClick={() => {
						try {
							clearDevSession();
						} catch (error) {
							console.error("Could not clear the development session:", error);
						}
						logout();
						navigate("/login", { replace: true });
					}}
				>
					Log out
				</button>
			</div>
		</header>
	);
}
