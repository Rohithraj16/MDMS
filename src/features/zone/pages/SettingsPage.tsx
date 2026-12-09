import { useEffect, useState, type FormEvent } from "react";
import { useToast } from "../../../components/common/ToastContext";
import { getErrorMessage } from "../../../services/http";
import PageHeader from "../../../shared/components/PageHeader";
import { useActiveZoneId } from "../hooks/useActiveZoneId";
import { getZoneSettings, updateZoneSettings } from "../services/zoneApi";
import type { ZoneSettingsDto } from "../types/Zone";
import "./SettingsPage.css";

interface ZoneSettingsFormState {
	highConsumption: string;
	lowConsumption: string;
	readingFrequency: string;
	inactiveDays: string;
	alertNotificationsEnabled: string;
}

function toFormState(settings: ZoneSettingsDto): ZoneSettingsFormState {
	return {
		highConsumption: settings.highConsumption?.toString() ?? "100",
		lowConsumption: settings.lowConsumptionThresholdKwh?.toString() ?? "1",
		readingFrequency: settings.abnormalReadingFrequencyMinutes?.toString() ?? "180",
		inactiveDays: settings.inactiveMeterDays?.toString() ?? "3",
		alertNotificationsEnabled:
			settings.alertNotificationsEnabled === false ? "disabled" : "enabled",
	};
}

function ZoneSettingsForm({
	zoneId,
	settings,
	onSaved,
}: {
	zoneId: string;
	settings: ZoneSettingsDto;
	onSaved: (updated: ZoneSettingsDto) => void;
}) {
	const [form, setForm] = useState(() => toFormState(settings));
	const [error, setError] = useState("");
	const [isSaving, setIsSaving] = useState(false);
	const { error: toastError, success: toastSuccess } = useToast();

	function updateForm(values: Partial<ZoneSettingsFormState>) {
		setForm((current) => ({ ...current, ...values }));
		setError("");
	}

	async function handleSubmit(event: FormEvent<HTMLFormElement>) {
		event.preventDefault();
		const highConsumption = Number(form.highConsumption);
		const lowConsumption = Number(form.lowConsumption);
		const readingFrequency = Number(form.readingFrequency);
		const inactiveDays = Number(form.inactiveDays);
		const alertsEnabled = form.alertNotificationsEnabled !== "disabled";

		if (!Number.isFinite(highConsumption) || highConsumption <= 0 || highConsumption > 1_000_000) {
			const message = "High consumption threshold must be between 0.01 and 1,000,000 kWh/day.";
			setError(message);
			toastError(message);
			return;
		}
		if (!Number.isFinite(lowConsumption) || lowConsumption < 0 || lowConsumption >= highConsumption) {
			const message = "Low consumption must be non-negative and lower than the high consumption threshold.";
			setError(message);
			toastError(message);
			return;
		}
		if (!Number.isInteger(readingFrequency) || readingFrequency < 1 || readingFrequency > 43_200) {
			const message = "Abnormal reading gap must be between 1 and 43,200 minutes.";
			setError(message);
			toastError(message);
			return;
		}
		if (!Number.isInteger(inactiveDays) || inactiveDays < 1 || inactiveDays > 365) {
			const message = "Inactive meter duration must be between 1 and 365 days.";
			setError(message);
			toastError(message);
			return;
		}

		setError("");
		setIsSaving(true);
		try {
			const updated = await updateZoneSettings({
				zoneId,
				highConsumptionThresholdKwh: highConsumption,
				lowConsumptionThresholdKwh: lowConsumption,
				abnormalReadingFrequencyMinutes: readingFrequency,
				inactiveMeterDays: inactiveDays,
				lowVoltageThresholdVolts: settings.lowVoltageThresholdVolts ?? 200,
				highVoltageThresholdVolts: settings.highVoltageThresholdVolts ?? 250,
				emailNotificationsEnabled: alertsEnabled,
				smsNotificationsEnabled: false,
				inAppNotificationsEnabled: alertsEnabled,
				defaultTariffCategory: settings.defaultTariffCategory ?? null,
			});
			onSaved(updated);
			toastSuccess("Zone alert thresholds and notification preference saved.");
		} catch (saveError: unknown) {
			const message = getErrorMessage(saveError);
			setError(message);
			toastError(message);
		} finally {
			setIsSaving(false);
		}
	}

	return (
		<form
			className="zone-settings__form"
			onSubmit={(event) => void handleSubmit(event)}
		>
			<fieldset className="zone-settings__fieldset">
				<legend>Consumption Alerts</legend>
				<p className="zone-settings__help">
					Thresholds evaluated by the alert engine on incoming daily meter readings.
				</p>
				<div className="zone-settings__thresholds">
					<label className="zone-settings__field">
						<span>High consumption threshold (kWh/day)</span>
						<input
							type="number"
							min="0.1"
							max="1000000"
							step="0.1"
							value={form.highConsumption}
							onChange={(event) => updateForm({ highConsumption: event.target.value })}
						/>
						<small>Triggers Warning (or Critical at 2x) when daily usage rate exceeds this limit.</small>
					</label>
					<label className="zone-settings__field">
						<span>Low consumption threshold (kWh/day)</span>
						<input
							type="number"
							min="0"
							step="0.1"
							value={form.lowConsumption}
							onChange={(event) => updateForm({ lowConsumption: event.target.value })}
						/>
						<small>Triggers a Warning alert when active meter daily usage drops below this rate.</small>
					</label>
				</div>
			</fieldset>

			<fieldset className="zone-settings__fieldset">
				<legend>Meter Health Monitoring</legend>
				<p className="zone-settings__help">
					Detects delayed reading transmissions and silent meters in your zone.
				</p>
				<div className="zone-settings__thresholds">
					<label className="zone-settings__field">
						<span>Abnormal reading gap (minutes)</span>
						<input
							type="number"
							min="1"
							max="43200"
							step="1"
							value={form.readingFrequency}
							onChange={(event) => updateForm({ readingFrequency: event.target.value })}
						/>
						<small>Flags delayed transmissions when consecutive readings arrive further apart than this interval.</small>
					</label>
					<label className="zone-settings__field">
						<span>Inactive meter duration (days)</span>
						<input
							type="number"
							min="1"
							max="365"
							step="1"
							value={form.inactiveDays}
							onChange={(event) => updateForm({ inactiveDays: event.target.value })}
						/>
						<small>Scheduled health job raises a Critical Inactive Meter alert after this many silent days.</small>
					</label>
				</div>
			</fieldset>

			<fieldset className="zone-settings__fieldset">
				<legend>Notification Preferences</legend>
				<p className="zone-settings__help">
					Controls whether automated meter alerts dispatch zone and customer notifications.
				</p>
				<div className="zone-settings__thresholds">
					<label className="zone-settings__field">
						<span>Zone alert notifications</span>
						<select
							value={form.alertNotificationsEnabled}
							onChange={(event) =>
								updateForm({ alertNotificationsEnabled: event.target.value })
							}
						>
							<option value="enabled">Enabled (In-app & Email per user settings)</option>
							<option value="disabled">Disabled (Log alerts without dispatching notifications)</option>
						</select>
					</label>
				</div>
			</fieldset>

			{error && <p className="zone-settings__error" role="alert">{error}</p>}
			<button className="zone-settings__save" type="submit" disabled={isSaving}>
				{isSaving ? "Saving…" : "Save settings"}
			</button>
		</form>
	);
}

export default function SettingsPage() {
	const zoneId = useActiveZoneId();
	const [settingsResult, setSettingsResult] = useState<{
		zoneId: string;
		data?: ZoneSettingsDto;
		error?: string;
	} | null>(null);

	useEffect(() => {
		if (!zoneId) return;
		const controller = new AbortController();
		getZoneSettings(zoneId, controller.signal)
			.then((data) => {
				if (!controller.signal.aborted) {
					setSettingsResult({ zoneId, data });
				}
			})
			.catch((requestError: unknown) => {
				if (!controller.signal.aborted) {
					setSettingsResult({
						zoneId,
						error: getErrorMessage(requestError),
					});
				}
			});
		return () => controller.abort();
	}, [zoneId]);

	const settings =
		settingsResult?.zoneId === zoneId ? (settingsResult.data ?? null) : null;
	const settingsError =
		settingsResult?.zoneId === zoneId ? (settingsResult.error ?? "") : "";
	const isLoading = Boolean(zoneId) && settingsResult?.zoneId !== zoneId;

	return (
		<section className="zone-settings">
			<PageHeader
				title="Zone Settings"
				subtitle="Configure automated alert thresholds and notification preferences for your assigned zone."
			/>

			{!zoneId ? (
				<p className="zone-settings__error" role="alert">
					A signed-in zone-admin account is required to load settings.
				</p>
			) : isLoading ? (
				<p className="zone-settings__state" role="status">Loading zone settings…</p>
			) : settingsError ? (
				<p className="zone-settings__error" role="alert">{settingsError}</p>
			) : settings ? (
				<ZoneSettingsForm
					key={zoneId}
					zoneId={zoneId}
					settings={settings}
					onSaved={(updated) => setSettingsResult({ zoneId, data: updated })}
				/>
			) : (
				<p className="zone-settings__state">No settings are available for this zone.</p>
			)}
		</section>
	);
}
