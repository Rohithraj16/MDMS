import axios, { type AxiosError } from "axios";
import { clearAuthSession, getStoredAuthSession } from "./authSession";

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
		if (
			typeof responseData === "object" &&
			responseData !== null &&
			"message" in responseData &&
			typeof responseData.message === "string" &&
			responseData.message.trim()
		) {
			return responseData.message;
		}
		if (
			typeof responseData === "object" &&
			responseData !== null &&
			"detail" in responseData &&
			typeof responseData.detail === "string" &&
			responseData.detail.trim()
		) {
			return responseData.detail;
		}
		if (
			typeof responseData === "object" &&
			responseData !== null &&
			"title" in responseData &&
			typeof responseData.title === "string"
		) {
			return responseData.title;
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
			try {
				clearAuthSession();
			} catch (storageError) {
				console.error("Could not clear the stored authentication session:", storageError);
			}

			redirectForAuthorization("/login");
		}
		if (error.response?.status === 403) {
			redirectForAuthorization("/access-denied");
		}

		if (!axios.isCancel(error)) {
			console.error("API error:", error.message);
		}
		return Promise.reject(error);
	},
);

export default http;
