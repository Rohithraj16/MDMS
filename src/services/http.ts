import axios, { type AxiosError } from "axios";
import { clearAuthSession, getStoredAuthSession } from "./authSession";
import { clearStoredDevSession, getStoredDevSession } from "../shared/session/DevSession";
import { rotateNavEpoch } from "../shared/session/navHistory";

const BASE_URL = (import.meta.env.VITE_API_URL || "http://localhost:5000").replace(/\/+$/, "");
const MUTATING_METHODS = new Set(["post", "put", "patch", "delete"]);
let isRedirectingForAuthorization = false;
let csrfTokenCache: string | null = null;
let csrfFetchPromise: Promise<string | null> | null = null;

function readCookie(name: string): string | null {
	if (typeof document === "undefined") return null;
	const prefix = `${name}=`;
	const cookies = document.cookie ? document.cookie.split("; ") : [];
	for (const entry of cookies) {
		if (entry.startsWith(prefix)) {
			return decodeURIComponent(entry.slice(prefix.length));
		}
	}
	return null;
}

const retriedCsrfConfigs = new WeakSet<object>();

export function setCsrfToken(token: string | null): void {
	csrfTokenCache = token;
}

export async function refreshCsrfToken(): Promise<string | null> {
	csrfTokenCache = null;
	if (typeof window === "undefined") {
		return null;
	}

	if (!csrfFetchPromise) {
		csrfFetchPromise = axios
			.get<{ csrfToken?: string }>(`${BASE_URL}/api/auth/csrf`, {
				withCredentials: true,
				timeout: 5000,
			})
			.then(({ data }) => {
				const token = data?.csrfToken || readCookie("XSRF-TOKEN") || null;
				csrfTokenCache = token;
				return token;
			})
			.catch(() => null)
			.finally(() => {
				csrfFetchPromise = null;
			});
	}

	return csrfFetchPromise;
}

export async function ensureCsrfToken(): Promise<string | null> {
	const fromCookie = readCookie("XSRF-TOKEN");
	if (fromCookie) {
		csrfTokenCache = fromCookie;
		return fromCookie;
	}
	if (csrfTokenCache) {
		return csrfTokenCache;
	}
	return refreshCsrfToken();
}

const AUTH_PUBLIC_PATHS = new Set([
	"/login",
	"/forgot-password",
	"/reset-password",
	"/setup-account",
	"/session-expired",
]);

function redirectForAuthorization(path: string): void {
	if (
		typeof window === "undefined" ||
		window.location.pathname === path ||
		AUTH_PUBLIC_PATHS.has(window.location.pathname) ||
		isRedirectingForAuthorization
	) {
		return;
	}

	isRedirectingForAuthorization = true;
	rotateNavEpoch();
	window.location.replace(path);
}

const http = axios.create({
	baseURL: BASE_URL,
	timeout: 10000,
	withCredentials: true,
	headers: {
		"Content-Type": "application/json",
	},
});

http.interceptors.request.use(async (config) => {
	const method = (config.method ?? "get").toLowerCase();
	const devSession = getStoredDevSession();
	const hasExplicitAuth = config.headers.has("Authorization");

	if (config.url !== "/api/auth/login" && !hasExplicitAuth) {
		if (devSession?.token) {
			config.headers.set("Authorization", `Bearer ${devSession.token}`);
		} else {
			const session = getStoredAuthSession();
			if (session?.token) {
				config.headers.set("Authorization", `Bearer ${session.token}`);
			}
		}
	}

	if (MUTATING_METHODS.has(method) && !config.headers.has("Authorization")) {
		const csrfToken = await ensureCsrfToken();
		if (csrfToken) {
			config.headers.set("X-CSRF-TOKEN", csrfToken);
		}
	}

	return config;
});

// Turns any error into a readable message that pages can show in a toast or error state
export function getErrorMessage(error: unknown): string {
	if (axios.isAxiosError(error)) {
		const responseData: unknown = error.response?.data;
		if (typeof responseData === "string" && responseData.trim()) {
			return responseData;
		}
		if (typeof responseData === "object" && responseData !== null) {
			const problem = responseData as Record<string, unknown>;
			const detail = typeof problem.detail === "string" && problem.detail.trim()
				? problem.detail
				: null;
			const title = typeof problem.title === "string" ? problem.title : null;
			const traceId = typeof problem.traceId === "string" ? problem.traceId : null;
			if (detail && detail !== title) return detail;
			if (title && traceId) return `${title} (Trace ID: ${traceId})`;
			if (title) return title;
			if (traceId) return `Request failed (Trace ID: ${traceId})`;
			if (typeof problem.message === "string" && problem.message.trim()) {
				return problem.message;
			}
		}
		if (error.code === "ECONNABORTED")
			return "The request timed out. Please try again.";
		if (!error.response)
			return "Cannot reach the API server. Is the ASP.NET Core API running?";
		if (error.response.status === 429)
			return "Too many requests. Please wait a moment and try again.";
		if (error.response.status === 404)
			return "The requested data was not found.";
		if (error.response.status === 409)
			return "This value conflicts with an existing record.";
		if (error.response.status === 400)
			return "Please check the provided information and try again.";
		if (error.response.status >= 500)
			return "Server error. Please try again later.";
	}
	return "Something went wrong. Please try again.";
}

http.interceptors.response.use(
	(response) => response,
	async (error: AxiosError) => {
		const config = error.config;
		if (
			error.response?.status === 403 &&
			config &&
			!retriedCsrfConfigs.has(config) &&
			MUTATING_METHODS.has((config.method ?? "get").toLowerCase()) &&
			!config.headers.has("Authorization")
		) {
			const responseData: unknown = error.response.data;
			const detail =
				typeof responseData === "object" &&
				responseData !== null &&
				"detail" in responseData &&
				typeof responseData.detail === "string"
					? responseData.detail
					: "";
			if (detail.toLowerCase().includes("csrf")) {
				retriedCsrfConfigs.add(config);
				const freshToken = await refreshCsrfToken();
				if (freshToken) {
					config.headers.set("X-CSRF-TOKEN", freshToken);
					return http(config);
				}
			}
		}

		if (error.response?.status === 401) {
			const url = error.config?.url ?? "";
			const isAuthEndpoint =
				url.includes("/api/auth/login") ||
				url.includes("/api/auth/logout") ||
				url.includes("/api/auth/forgot-password") ||
				url.includes("/api/auth/reset-password") ||
				url.includes("/api/auth/validate-reset-token") ||
				url.includes("/api/auth/setup-account");

			const authorization = error.config?.headers?.get("Authorization");
			const bearerToken =
				typeof authorization === "string" && authorization.startsWith("Bearer ")
					? authorization.slice("Bearer ".length)
					: null;

			const hadAuthSession = Boolean(getStoredAuthSession());
			const hadDevSession = Boolean(getStoredDevSession());

			if (hadAuthSession && (!bearerToken || getStoredAuthSession()?.token === bearerToken)) {
				clearAuthSession();
			}
			if (bearerToken && getStoredDevSession()?.token === bearerToken) {
				try {
					clearStoredDevSession();
				} catch (storageError) {
					console.error("Could not clear the stored development session:", storageError);
				}
			}

			if (!isAuthEndpoint && (bearerToken || hadAuthSession || hadDevSession)) {
				redirectForAuthorization("/session-expired");
			}
		}

		if (!axios.isCancel(error)) {
			console.error("API error:", error.message);
		}
		return Promise.reject(error);
	},
);

export default http;
