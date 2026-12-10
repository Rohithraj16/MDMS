const apiBaseUrl = (process.env.MDMS_API_URL || "http://localhost:5000").replace(/\/$/, "");
const email = process.env.MDMS_ENTERPRISE_EMAIL;
const password = process.env.MDMS_ENTERPRISE_PASSWORD;

if (!email || !password) {
	console.error("Set MDMS_ENTERPRISE_EMAIL and MDMS_ENTERPRISE_PASSWORD for an Enterprise Admin account.");
	process.exit(2);
}

async function request(path, options = {}) {
	const response = await fetch(`${apiBaseUrl}${path}`, {
		...options,
		headers: { "Content-Type": "application/json", ...options.headers },
	});
	const body = await response.json().catch(() => ({}));
	if (!response.ok) throw new Error(body.detail || body.title || `API request failed (${response.status}).`);
	return body;
}

try {
	const session = await request("/api/auth/login", {
		method: "POST",
		body: JSON.stringify({ email, password, role: "enterprise_admin" }),
	});
	if (session.role !== "Enterprise") throw new Error("The supplied account must have the Enterprise role.");
	const result = await request("/api/settings/enterprise/retention-cleanup", {
		method: "POST",
		headers: { Authorization: `Bearer ${session.token}` },
	});
	console.log(`Removed readings=${result.meterReadingsRemoved}, notifications=${result.notificationsRemoved}, deliveries=${result.notificationDeliveriesRemoved}, audit entries=${result.auditEntriesRemoved}.`);
} catch (error) {
	console.error(error instanceof Error ? error.message : "Retention cleanup failed.");
	process.exitCode = 1;
}
