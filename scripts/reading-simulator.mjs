const apiBaseUrl = (process.env.MDMS_API_URL || "http://localhost:5000").replace(/\/$/, "");
const email = process.env.MDMS_ENTERPRISE_EMAIL;
const password = process.env.MDMS_ENTERPRISE_PASSWORD;
const minimumSeconds = Number(process.env.SIMULATOR_MIN_SECONDS || 10);
const maximumSeconds = Number(process.env.SIMULATOR_MAX_SECONDS || 30);

if (!email || !password || minimumSeconds < 10 || maximumSeconds > 30 || maximumSeconds < minimumSeconds) {
	console.error("Set MDMS_ENTERPRISE_EMAIL and MDMS_ENTERPRISE_PASSWORD; simulator interval must be 1–30 seconds.");
	process.exit(2);
}

let token = "";
let stopRequested = false;
let cycles = 0;
const dailyUseByMeter = new Map();
process.on("SIGINT", () => { stopRequested = true; console.log("Stopping after the current cycle…"); });
process.on("SIGTERM", () => { stopRequested = true; });

async function api(path, options = {}) {
	const response = await fetch(`${apiBaseUrl}${path}`, {
		...options,
		headers: {
			"Content-Type": "application/json",
			...(token ? { Authorization: `Bearer ${token}` } : {}),
			...options.headers,
		},
	});
	const body = await response.json().catch(() => ({}));
	if (response.status === 401) throw new Error("SessionExpired");
	if (!response.ok) throw new Error(body.detail || body.title || `API request failed (${response.status}).`);
	return body;
}

async function signIn() {
	const session = await api("/api/auth/login", { method: "POST", body: JSON.stringify({ email, password, role: "enterprise_admin" }) });
	if (session.role !== "Enterprise") throw new Error("The simulator requires an Enterprise account.");
	token = session.token;
}

async function getActiveMeters() {
	const page = await api("/api/meters?page=1&pageSize=100&status=Active");
	return page.items.filter((meter) => meter.status === 0 || meter.status === "Active");
}

function usageFactor(hour) {
	if (hour >= 6 && hour < 10) return 1.25;
	if (hour >= 10 && hour < 17) return 0.85;
	if (hour >= 17 && hour < 23) return 1.55;
	return 0.55;
}

function nextReading(meter, timestamp) {
	const previousAt = meter.lastReadingAt ? new Date(meter.lastReadingAt).getTime() : timestamp - 20_000;
	const elapsedSeconds = Math.max(10, (timestamp - previousAt) / 1000);
	const dailyKwh = dailyUseByMeter.get(meter.id) ?? (6 + Math.random() * 17);
	dailyUseByMeter.set(meter.id, dailyKwh);
	const localHour = new Date(timestamp).getUTCHours();
	const variation = 0.85 + Math.random() * 0.3;
	let increment = dailyKwh * usageFactor(localHour) * elapsedSeconds / 86_400 * variation;
	if (Math.random() < 0.012) increment *= 8 + Math.random() * 5;
	return Math.max(0, Number(meter.lastReading) + increment);
}

function waitFor(seconds) {
	return new Promise((resolve) => setTimeout(resolve, seconds * 1000));
}

try {
	await signIn();
	let meters = await getActiveMeters();
	if (meters.length === 0) throw new Error("No active meters were returned by the API.");
	console.log(`Reading simulator running for ${meters.length} active meter(s). Press Ctrl+C to stop.`);
	while (!stopRequested) {
		let saved = 0;
		let alertCount = 0;
		const timestamp = Date.now();
		for (const meter of meters) {
			if (stopRequested) break;
			if (Math.random() < 0.025) continue;
			try {
				const value = nextReading(meter, timestamp);
				const result = await api(`/api/meters/${encodeURIComponent(meter.id)}/readings`, {
					method: "POST",
					body: JSON.stringify({ value, timestamp: new Date(timestamp).toISOString() }),
				});
				meter.lastReading = result.reading.value;
				meter.lastReadingAt = result.reading.timestamp;
				saved++;
				alertCount += result.alertsCreated.length;
			} catch (error) {
				if (error instanceof Error && error.message === "SessionExpired") {
					await signIn();
					continue;
				}
				console.error(`Reading for ${meter.meterNumber} was not saved: ${error instanceof Error ? error.message : "unknown error"}`);
			}
			await waitFor(0.05);
		}
		cycles++;
		console.log(`${new Date().toISOString()} saved ${saved} reading(s); ${alertCount} alert(s) raised.`);
		if (cycles % 20 === 0) meters = await getActiveMeters();
		if (!stopRequested) await waitFor(minimumSeconds + Math.random() * (maximumSeconds - minimumSeconds));
	}
} catch (error) {
	console.error(error instanceof Error ? error.message : "Reading simulator failed.");
	process.exitCode = 1;
}
