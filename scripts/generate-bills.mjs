const apiBaseUrl = (process.env.MDMS_API_URL || "http://localhost:5000").replace(/\/$/, "");
const email = process.env.MDMS_ENTERPRISE_EMAIL;
const password = process.env.MDMS_ENTERPRISE_PASSWORD;
const billingMonth = process.env.BILLING_MONTH;

if (!email || !password || !/^\d{4}-(0[1-9]|1[0-2])$/.test(billingMonth || "")) {
	console.error("Set MDMS_ENTERPRISE_EMAIL, MDMS_ENTERPRISE_PASSWORD and BILLING_MONTH=YYYY-MM.");
	process.exit(2);
}

async function request(path, options = {}) {
	const response = await fetch(`${apiBaseUrl}${path}`, {
		...options,
		headers: { "Content-Type": "application/json", ...options.headers },
	});
	const body = await response.json().catch(() => ({}));
	if (!response.ok) {
		throw new Error(body.detail || body.title || `API request failed (${response.status}).`);
	}
	return body;
}

try {
	const session = await request("/api/auth/login", {
		method: "POST",
		body: JSON.stringify({ email, password, role: "enterprise_admin" }),
	});
	if (session.role !== "Enterprise") {
		throw new Error("The supplied account must have the Enterprise role.");
	}
	const result = await request("/api/bills/generate", {
		method: "POST",
		headers: { Authorization: `Bearer ${session.token}` },
		body: JSON.stringify({ billingMonth: `${billingMonth}-01` }),
	});
	console.log(`Billing month: ${billingMonth}`);
	console.log(`Generated: ${result.generatedCount}; already existed: ${result.existingCount}; skipped: ${result.skippedMeters.length}`);
	for (const meter of result.skippedMeters) {
		console.log(`Skipped ${meter.meterNumber} (${meter.meterId}): ${meter.reason}`);
	}
} catch (error) {
	console.error(error instanceof Error ? error.message : "Bill generation failed.");
	process.exitCode = 1;
}
