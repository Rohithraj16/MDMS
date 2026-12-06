/* eslint-disable react-refresh/only-export-components -- This module intentionally exports the session provider and related APIs. */
import { createContext, useCallback, useContext, useEffect, useMemo, useState } from "react";
import type { ReactNode } from "react";

export type DevRole = "end-user" | "zone" | "enterprise";

export type DevSession =
	| { role: "end-user"; userId: string; token: string; expiresAt: string }
	| { role: "zone"; zoneId: string; userId?: string; token: string; expiresAt: string }
	| { role: "enterprise"; userId?: string; token: string; expiresAt: string };

interface DevSessionContextValue {
	session: DevSession | null;
	setSession: (session: DevSession) => void;
	clearSession: () => void;
}

interface DevSessionProviderProps {
	children: ReactNode;
}

export const DEV_SESSION_KEY = "mdms_dev_session";
const DEV_SESSION_CHANGED_EVENT = "mdms:dev-session-changed";
let legacyDevStorageState: "pending" | "cleared" | "failed" = "pending";

const DevSessionContext = createContext<DevSessionContextValue | null>(null);

function clearLegacyDevSession(): boolean {
	if (legacyDevStorageState === "cleared") return true;
	if (legacyDevStorageState === "failed") return false;

	try {
		window.localStorage.removeItem(DEV_SESSION_KEY);
		legacyDevStorageState = "cleared";
		return true;
	} catch {
		legacyDevStorageState = "failed";
		console.error("Could not remove the legacy development session.");
		return false;
	}
}

function isDevSession(value: unknown): value is DevSession {
	if (typeof value !== "object" || value === null) return false;
	const session = value as Record<string, unknown>;
	if (
		typeof session.token !== "string" ||
		session.token.length === 0 ||
		typeof session.expiresAt !== "string" ||
		!Number.isFinite(Date.parse(session.expiresAt))
	) {
		return false;
	}

	switch (session.role) {
		case "end-user":
			return typeof session.userId === "string" && session.userId.length > 0;
		case "zone":
			return (
				typeof session.zoneId === "string" &&
				session.zoneId.length > 0 &&
				(session.userId === undefined ||
					(typeof session.userId === "string" && session.userId.length > 0))
			);
		case "enterprise":
			return (
				session.userId === undefined ||
				(typeof session.userId === "string" && session.userId.length > 0)
			);
		default:
			return false;
	}
}

function notifySessionChanged(): void {
	window.dispatchEvent(new Event(DEV_SESSION_CHANGED_EVENT));
}

export function getStoredDevSession(): DevSession | null {
	if (typeof window === "undefined") return null;
	if (!clearLegacyDevSession()) return null;

	try {
		const storedSession = window.sessionStorage.getItem(DEV_SESSION_KEY);
		if (!storedSession) return null;

		const parsed: unknown = JSON.parse(storedSession);
		if (!isDevSession(parsed) || Date.parse(parsed.expiresAt) <= Date.now()) {
			clearStoredDevSession();
			return null;
		}

		return parsed;
	} catch (error) {
		console.error("Could not read the development session:", error);
		return null;
	}
}

export function storeDevSession(session: DevSession): void {
	if (!clearLegacyDevSession()) {
		throw new Error("Could not safely store the development session.");
	}
	window.sessionStorage.setItem(DEV_SESSION_KEY, JSON.stringify(session));
	notifySessionChanged();
}

export function clearStoredDevSession(): void {
	if (typeof window === "undefined") return;
	try {
		window.sessionStorage.removeItem(DEV_SESSION_KEY);
	} catch {
		console.error("Could not clear the development session.");
	}
	try {
		window.localStorage.removeItem(DEV_SESSION_KEY);
		legacyDevStorageState = "cleared";
	} catch {
		console.error("Could not clear the legacy development session.");
	}
	notifySessionChanged();
}

export function DevSessionProvider({ children }: DevSessionProviderProps) {
	const [session, setSessionState] = useState<DevSession | null>(getStoredDevSession);

	useEffect(() => {
		const syncSession = () => setSessionState(getStoredDevSession());
		const handleStorage = (event: StorageEvent) => {
			if (event.key === null || event.key === DEV_SESSION_KEY) syncSession();
		};

		window.addEventListener(DEV_SESSION_CHANGED_EVENT, syncSession);
		window.addEventListener("storage", handleStorage);
		return () => {
			window.removeEventListener(DEV_SESSION_CHANGED_EVENT, syncSession);
			window.removeEventListener("storage", handleStorage);
		};
	}, []);

	const setSession = useCallback((nextSession: DevSession) => {
		storeDevSession(nextSession);
		setSessionState(nextSession);
	}, []);

	const clearSession = useCallback(() => {
		try {
			clearStoredDevSession();
		} finally {
			setSessionState(null);
		}
	}, []);

	const value = useMemo(
		() => ({ session, setSession, clearSession }),
		[session, setSession, clearSession],
	);

	return <DevSessionContext.Provider value={value}>{children}</DevSessionContext.Provider>;
}

export function useDevSession(): DevSessionContextValue {
	const context = useContext(DevSessionContext);
	if (!context) throw new Error("useDevSession must be used within a DevSessionProvider.");
	return context;
}
