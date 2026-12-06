import axios, { type AxiosError } from "axios";
import { clearAuthSession, getStoredAuthSession } from "./authSession";
import { clearStoredDevSession, getStoredDevSession } from "../shared/session/DevSession";

const BASE_URL = import.meta.env.VITE_API_URL || "http://localhost:5247";
let isRedirectingForAuthorization = false;

function redirectForAuthorization(path: string): void {
	if (
		typeof window === "undefined" ||
		window.location.pathname === path ||
		isRedirectingForAuthorization
	) {
		return;
	}

	isRedirectingForAuthorization = true;
	window.location.assign(path);
}

const http = axios.create({
	baseURL: BASE_URL,
	timeout: 10000,
	headers: {
		"Content-Type": "application/json",
	},
});

http.interceptors.request.use((config) => {
	if (config.url === "/api/auth/login") return config;
	if (config.headers.has("Authorization")) return config;

	const devSession = getStoredDevSession();
	if (devSession?.token) {
		config.headers.set("Authorization", `Bearer ${devSession.token}`);
		return config;
	}

	const session = getStoredAuthSession();
	if (session?.token) {
		config.headers.set("Authorization", `Bearer ${session.token}`);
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
			const title = typeof problem.title === "string" ? problem.title : null;
			const traceId = typeof problem.traceId === "string" ? problem.traceId : null;
			if (title && traceId) return `${title} (Trace ID: ${traceId})`;
			if (title) return title;
			if (traceId) return `Request failed (Trace ID: ${traceId})`;
			if (typeof problem.message === "string" && problem.message.trim()) {
				return problem.message;
			}
			if (typeof problem.detail === "string" && problem.detail.trim()) {
				return problem.detail;
			}
		}
		if (error.code === "ECONNABORTED")
			return "The request timed out. Please try again.";
		if (!error.response)
			return "Cannot reach the API server. Is the ASP.NET Core API running?";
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
	(error: AxiosError) => {
		if (error.response?.status === 401) {
			const authorization = error.config?.headers?.get("Authorization");
			const token =
				typeof authorization === "string" && authorization.startsWith("Bearer ")
					? authorization.slice("Bearer ".length)
					: null;

			if (token && getStoredAuthSession()?.token === token) {
				clearAuthSession();
			}
			if (token && getStoredDevSession()?.token === token) {
				try {
					clearStoredDevSession();
				} catch (storageError) {
					console.error("Could not clear the stored development session:", storageError);
				}
			}
			if (token) {
				redirectForAuthorization("/login");
			}
		}
		if (error.response?.status === 403 && error.config?.url !== "/api/auth/login") {
			redirectForAuthorization("/access-denied");
		}

		if (!axios.isCancel(error)) {
			console.error("API error:", error.message);
		}
		return Promise.reject(error);
	},
);

export default http;
