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
	lowVoltage: string;
	highVoltage: string;
	alertNotificationsEnabled: string;
	smsNotificationsEnabled: boolean;
	inAppNotificationsEnabled: boolean;
	defaultTariffCategory: string;
}

function toFormState(settings: ZoneSettingsDto): ZoneSettingsFormState {
	return {
		highConsumption: settings.highConsumption?.toString() ?? "100",
		lowVoltage: settings.lowVoltageThresholdVolts?.toString() ?? "200",
		highVoltage: settings.highVoltageThresholdVolts?.toString() ?? "250",
		alertNotificationsEnabled:
			(settings.emailNotificationsEnabled ?? settings.alertNotificationsEnabled) === false
				? "disabled"
				: "enabled",
		smsNotificationsEnabled: settings.smsNotificationsEnabled ?? false,
		inAppNotificationsEnabled:
			settings.inAppNotificationsEnabled ?? settings.alertNotificationsEnabled ?? true,
		defaultTariffCategory:
			settings.defaultTariffCategory === null
				? ""
				: String(settings.defaultTariffCategory),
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
		const lowVoltage = Number(form.lowVoltage);
		const highVoltage = Number(form.highVoltage);
		const tariffCategory =
			form.defaultTariffCategory === "" ? null : Number(form.defaultTariffCategory);

		if (!Number.isFinite(highConsumption) || highConsumption <= 0) {
			const message = "High consumption threshold must be a positive number.";
			setError(message);
			toastError(message);
			return;
		}
		if (!Number.isFinite(lowVoltage) || lowVoltage <= 0 || !Number.isFinite(highVoltage) || highVoltage <= lowVoltage) {
			const message = "High voltage must be greater than low voltage (> 0).";
			setError(message);
			toastError(message);
			return;
		}
		if (tariffCategory !== null && ![0, 1, 2, 3].includes(tariffCategory)) {
			const message = "Select a valid default tariff category.";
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
				lowVoltageThresholdVolts: lowVoltage,
				highVoltageThresholdVolts: highVoltage,
				emailNotificationsEnabled: form.alertNotificationsEnabled !== "disabled",
				smsNotificationsEnabled: form.smsNotificationsEnabled,
				inAppNotificationsEnabled: form.inAppNotificationsEnabled,
				defaultTariffCategory: tariffCategory,
			});
			onSaved(updated);
			toastSuccess("Zone settings saved.");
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
				<legend>Zone thresholds & notifications</legend>
				<p className="zone-settings__help">
					Configure alert thresholds and notification defaults for this zone.
				</p>
				<div className="zone-settings__thresholds">
					<label className="zone-settings__field">
						<span>High consumption threshold (kWh)</span>
						<input
							type="number"
							min="0.1"
							step="0.1"
							value={form.highConsumption}
							onChange={(event) => updateForm({ highConsumption: event.target.value })}
						/>
					</label>
					<label className="zone-settings__field">
						<span>Low voltage threshold (V)</span>
						<input
							type="number"
							min="1"
							step="1"
							value={form.lowVoltage}
							onChange={(event) => updateForm({ lowVoltage: event.target.value })}
						/>
					</label>
					<label className="zone-settings__field">
						<span>High voltage threshold (V)</span>
						<input
							type="number"
							min="1"
							step="1"
							value={form.highVoltage}
							onChange={(event) => updateForm({ highVoltage: event.target.value })}
						/>
					</label>
					<label className="zone-settings__field">
						<span>Email alert notifications</span>
						<select
							value={form.alertNotificationsEnabled}
							onChange={(event) =>
								updateForm({ alertNotificationsEnabled: event.target.value })
							}
						>
							<option value="enabled">Enabled</option>
							<option value="disabled">Disabled</option>
						</select>
					</label>
					<label className="zone-settings__field">
						<span>Default tariff category</span>
						<select
							value={form.defaultTariffCategory}
							onChange={(event) =>
								updateForm({ defaultTariffCategory: event.target.value })
							}
						>
							<option value="">Not configured</option>
							<option value="0">Residential</option>
							<option value="1">Commercial</option>
							<option value="2">Industrial</option>
							<option value="3">Agricultural</option>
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
				subtitle="Configure alert thresholds and defaults for your assigned zone."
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
