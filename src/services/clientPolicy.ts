import http from "./http";

export interface ClientPolicy {
	currency: string;
	timeZone: string;
	defaultLanguage: string;
	dateFormat: string;
	autoLogoutMinutes: number;
}

let policy: ClientPolicy = {
	currency: "INR",
	timeZone: "Asia/Kolkata",
	defaultLanguage: "en",
	dateFormat: "dd/MM/yyyy",
	autoLogoutMinutes: 30,
};

export async function loadClientPolicy(signal?: AbortSignal): Promise<ClientPolicy> {
	const { data } = await http.get<Partial<ClientPolicy>>("/api/settings/client-policy", { signal });
	policy = {
		currency: data.currency ?? "INR",
		timeZone: data.timeZone ?? "Asia/Kolkata",
		defaultLanguage: data.defaultLanguage ?? "en",
		dateFormat: data.dateFormat ?? "dd/MM/yyyy",
		autoLogoutMinutes: data.autoLogoutMinutes ?? 30,
	};
	return policy;
}

export function getClientPolicy(): ClientPolicy { return policy; }

export function formatMoney(amount: number): string {
	return new Intl.NumberFormat(locale(), { style: "currency", currency: policy.currency, minimumFractionDigits: 2 }).format(amount);
}

export function formatDate(value: string | Date): string {
	const parts = new Intl.DateTimeFormat(locale(), {
		timeZone: policy.timeZone, day: "2-digit", month: "2-digit", year: "numeric",
	}).formatToParts(value instanceof Date ? value : new Date(value));
	const part = (type: string) => parts.find((item) => item.type === type)?.value ?? "";
	const values: Record<string, string> = { dd: part("day"), MM: part("month"), yyyy: part("year") };
	return policy.dateFormat.replace(/dd|MM|yyyy/g, (key) => values[key] ?? key);
}

export function formatDateTime(value: string | Date): string {
	return new Intl.DateTimeFormat(locale(), {
		timeZone: policy.timeZone, dateStyle: "medium", timeStyle: "short",
	}).format(value instanceof Date ? value : new Date(value));
}

export function formatMonth(value: string): string {
	const [year, month] = value.slice(0, 7).split("-").map(Number);
	return new Intl.DateTimeFormat(locale(), {
		month: "long", year: "numeric", timeZone: policy.timeZone,
	}).format(new Date(Date.UTC(year, month - 1, 15, 12)));
}

function locale(): string {
	return policy.defaultLanguage === "en" ? "en-IN" : policy.defaultLanguage;
}
