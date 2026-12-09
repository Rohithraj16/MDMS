const apiBaseUrl = (process.env.MDMS_API_URL || "http://localhost:5000").replace(/\/$/, "");
const confirmation = process.env.MDMS_DEMO_PREPARE;

if (confirmation !== "YES") {
	console.error("This development-only script creates a new demo meter and readings. Set MDMS_DEMO_PREPARE=YES to continue.");
	process.exit(2);
}

const apiUrl = new URL(apiBaseUrl);
if (!["localhost", "127.0.0.1", "::1"].includes(apiUrl.hostname)) {
	console.error("Demo preparation is restricted to a local API URL.");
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
	// This token endpoint exists only in Development. A non-development API returns 404.
	const enterprise = await request("/api/dev-auth/bootstrap", {
		method: "POST",
		body: JSON.stringify({ role: "enterprise" }),
	});
	const headers = { Authorization: `Bearer ${enterprise.accessToken}` };
	const month = new Date().toISOString().slice(0, 7);
	const customers = await request("/api/customers?page=1&pageSize=100&search=end.user.one%40mdms.example.test", { headers });
	const customer = customers.items.find((item) => item.email.toLowerCase() === "end.user.one@mdms.example.test");
	if (!customer?.zoneId) throw new Error("The seeded demo customer or zone is not available.");

	const meterNumber = `PHASE3-DEMO-${month.replace("-", "")}-${crypto.randomUUID().slice(0, 8)}`;
	const meter = await request("/api/meters", {
		method: "POST",
		headers,
		body: JSON.stringify({
			meterNumber,
			customerId: customer.id,
			zoneId: customer.zoneId,
			status: 0,
			tariffCategory: 0,
		}),
	});

	const firstAt = new Date(Date.now() + 1_000);
	await request(`/api/meters/${meter.id}/readings`, {
		method: "POST",
		headers,
		body: JSON.stringify({ value: 0, timestamp: firstAt.toISOString() }),
	});
	await new Promise((resolve) => setTimeout(resolve, 1_100));
	const usageAt = new Date(Date.now() + 1_000);
	await request(`/api/meters/${meter.id}/readings`, {
		method: "POST",
		headers,
		body: JSON.stringify({ value: 256, timestamp: usageAt.toISOString() }),
	});

	const generation = await request("/api/bills/generate", {
		method: "POST",
		headers,
		body: JSON.stringify({ billingMonth: `${month}-01` }),
	});
	if (generation.generatedCount !== 1) {
		throw new Error(`Expected one demo bill for ${meterNumber}, got ${generation.generatedCount}. The meter and live readings were retained for inspection.`);
	}
	const repeat = await request("/api/bills/generate", {
		method: "POST",
		headers,
		body: JSON.stringify({ billingMonth: `${month}-01` }),
	});
	if (repeat.generatedCount !== 0 || repeat.existingCount < 1) {
		throw new Error("The repeat generation did not report the demo bill as existing.");
	}

	console.log(`Prepared ${meterNumber} for ${month}; the meter was installed now and both readings have current UTC timestamps.`);
	console.log(`Generated one bill; repeated generation created none. Demo customer: ${customer.email}.`);
} catch (error) {
	console.error(error instanceof Error ? error.message : "Demo billing preparation failed.");
	process.exitCode = 1;
}
