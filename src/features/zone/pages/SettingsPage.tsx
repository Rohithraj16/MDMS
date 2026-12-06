import { useEffect, useState } from "react";
import type { FormEvent } from "react";
import { useToast } from "../../../components/common/ToastContext";
import { getErrorMessage } from "../../../services/http";
import PageHeader from "../../../shared/components/PageHeader";
import { useActiveZoneId } from "../hooks/useActiveZoneId";
import { getZoneSettings } from "../services/zoneApi";
import type { ZoneSettingsDto } from "../types/Zone";
import "./SettingsPage.css";

interface ZoneSettingsFormState {
	highConsumption: string;
	alertNotificationsEnabled: string;
	defaultTariffCategory: string;
}

function toFormState(settings: ZoneSettingsDto): ZoneSettingsFormState {
	return {
		highConsumption: settings.highConsumption?.toString() ?? "",
		alertNotificationsEnabled:
			settings.alertNotificationsEnabled === null
				? ""
				: settings.alertNotificationsEnabled
					? "enabled"
					: "disabled",
		defaultTariffCategory:
			settings.defaultTariffCategory === null
				? ""
				: String(settings.defaultTariffCategory),
	};
}

function ZoneSettingsForm({ settings }: { settings: ZoneSettingsDto }) {
	const [form, setForm] = useState(() => toFormState(settings));
	const [error, setError] = useState("");
	const { error: toastError, success: toastSuccess } = useToast();

	function updateForm(values: Partial<ZoneSettingsFormState>) {
		setForm((current) => ({ ...current, ...values }));
		setError("");
	}

	function handleSubmit(event: FormEvent<HTMLFormElement>) {
		event.preventDefault();
		const highConsumption =
			form.highConsumption === "" ? null : Number(form.highConsumption);
		const tariffCategory =
			form.defaultTariffCategory === "" ? null : Number(form.defaultTariffCategory);

		if (
			highConsumption !== null
			&& (!Number.isFinite(highConsumption) || highConsumption <= 0)
		) {
			const message = "High consumption threshold must be a positive number.";
			setError(message);
			toastError(message);
			return;
		}
		if (
			tariffCategory !== null
			&& ![0, 1, 2, 3].includes(tariffCategory)
		) {
			const message = "Select a valid default tariff category.";
			setError(message);
			toastError(message);
			return;
		}

		setError("");
		toastSuccess("Settings validated. Changes are not saved in read-only Phase 1.");
	}

	return (
		<form
			className="zone-settings__form"
			onSubmit={(event) => handleSubmit(event)}
		>
			<fieldset className="zone-settings__fieldset">
				<legend>Supported zone settings</legend>
				<p className="zone-settings__help">
					Review and validate these values. Settings are read-only in Phase 1.
				</p>
				<div className="zone-settings__thresholds">
					<label className="zone-settings__field">
						<span>High consumption threshold (kWh)</span>
						<input
							type="number"
							min="0"
							step="0.1"
							value={form.highConsumption}
							onChange={(event) =>
								updateForm({ highConsumption: event.target.value })
							}
						/>
					</label>
					<label className="zone-settings__field">
						<span>Alert notifications</span>
						<select
							value={form.alertNotificationsEnabled}
							onChange={(event) =>
								updateForm({
									alertNotificationsEnabled: event.target.value,
								})
							}
						>
							<option value="">Not configured</option>
							<option value="enabled">Enabled</option>
							<option value="disabled">Disabled</option>
						</select>
					</label>
					<label className="zone-settings__field">
						<span>Default tariff category</span>
						<select
							value={form.defaultTariffCategory}
							onChange={(event) =>
								updateForm({
									defaultTariffCategory: event.target.value,
								})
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

			{settings.unsupportedFields.length > 0 && (
				<p className="zone-settings__help">
					Not supported by the current API: {settings.unsupportedFields.join(", ")}.
				</p>
			)}
			{error && <p className="zone-settings__error" role="alert">{error}</p>}
			<button className="zone-settings__save" type="submit">
				Validate settings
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
				subtitle="Review configuration for your assigned zone."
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
				<ZoneSettingsForm key={zoneId} settings={settings} />
			) : (
				<p className="zone-settings__state">No settings are available for this zone.</p>
			)}
		</section>
	);
}
