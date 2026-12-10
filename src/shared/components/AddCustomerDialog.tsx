import { useState, type FormEvent } from "react";
import { useToast } from "../../components/common/ToastContext";
import { getErrorMessage } from "../../services/http";
import Modal from "../pages/Modal";
import http from "../../services/http";
import type { CustomerDetailsDto } from "../../features/zone/types/Zone";

interface ZoneOption {
	id: string;
	name: string;
}

interface AddCustomerDialogProps {
	isOpen: boolean;
	fixedZoneId?: string | null;
	fixedZoneName?: string | null;
	zones?: ZoneOption[];
	onClose: () => void;
	onCreated: (customer: CustomerDetailsDto) => void;
}

export default function AddCustomerDialog({
	isOpen,
	fixedZoneId,
	fixedZoneName,
	zones = [],
	onClose,
	onCreated,
}: AddCustomerDialogProps) {
	const { success: toastSuccess, error: toastError } = useToast();
	const [name, setName] = useState("");
	const [email, setEmail] = useState("");
	const [phone, setPhone] = useState("");
	const [zoneId, setZoneId] = useState(fixedZoneId ?? zones[0]?.id ?? "");
	const [meterNumber, setMeterNumber] = useState("");
	const [tariffCategory, setTariffCategory] = useState("0");
	const [error, setError] = useState("");
	const [isSaving, setIsSaving] = useState(false);

	const effectiveZoneId = fixedZoneId ?? (zoneId || zones[0]?.id || "");

	async function handleSubmit(event: FormEvent<HTMLFormElement>) {
		event.preventDefault();
		if (isSaving) return;

		const trimmedName = name.trim();
		const trimmedEmail = email.trim();
		const trimmedPhone = phone.trim();
		const trimmedMeter = meterNumber.trim();

		if (trimmedName.length < 2) {
			setError("Customer full name must be at least 2 characters.");
			return;
		}
		if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(trimmedEmail)) {
			setError("Enter a valid email address.");
			return;
		}
		if (!/^\+?[0-9\s()-]{6,20}$/.test(trimmedPhone)) {
			setError("Enter a valid phone number.");
			return;
		}
		if (!effectiveZoneId) {
			setError("Select an active zone for this customer.");
			return;
		}
		if (trimmedMeter && trimmedMeter.length < 3) {
			setError("Initial meter number must be at least 3 characters.");
			return;
		}

		setError("");
		setIsSaving(true);
		try {
			const payload: Record<string, unknown> = {
				name: trimmedName,
				email: trimmedEmail,
				phone: trimmedPhone,
				zoneId: effectiveZoneId,
			};
			if (trimmedMeter) {
				payload.meterNumber = trimmedMeter;
				payload.tariffCategory = Number(tariffCategory);
			}
			const { data } = await http.post<CustomerDetailsDto>("/api/customers", payload);
			toastSuccess(`Customer ${data.name} created successfully.`);
			setName("");
			setEmail("");
			setPhone("");
			setMeterNumber("");
			onCreated(data);
		} catch (err: unknown) {
			const message = getErrorMessage(err);
			setError(message);
			toastError(message);
		} finally {
			setIsSaving(false);
		}
	}

	return (
		<Modal
			isOpen={isOpen}
			onClose={() => !isSaving && onClose()}
			title="Add Customer"
		>
			<form onSubmit={(e) => void handleSubmit(e)} style={{ display: "grid", gap: 12 }}>
				<label style={{ display: "grid", gap: 4, fontSize: "0.86rem" }}>
					<span>Full name</span>
					<input
						type="text"
						required
						minLength={2}
						maxLength={200}
						value={name}
						onChange={(e) => setName(e.target.value)}
						placeholder="e.g. Priya Sharma"
						style={{ padding: "8px 10px", borderRadius: 8, border: "1px solid var(--control-border)", background: "var(--surface-background)", color: "var(--text-primary)" }}
					/>
				</label>
				<label style={{ display: "grid", gap: 4, fontSize: "0.86rem" }}>
					<span>Email address</span>
					<input
						type="email"
						required
						maxLength={320}
						value={email}
						onChange={(e) => setEmail(e.target.value)}
						placeholder="customer@example.com"
						style={{ padding: "8px 10px", borderRadius: 8, border: "1px solid var(--control-border)", background: "var(--surface-background)", color: "var(--text-primary)" }}
					/>
				</label>
				<label style={{ display: "grid", gap: 4, fontSize: "0.86rem" }}>
					<span>Phone number</span>
					<input
						type="tel"
						required
						minLength={6}
						maxLength={32}
						value={phone}
						onChange={(e) => setPhone(e.target.value)}
						placeholder="+919876543210"
						style={{ padding: "8px 10px", borderRadius: 8, border: "1px solid var(--control-border)", background: "var(--surface-background)", color: "var(--text-primary)" }}
					/>
				</label>
				{fixedZoneId ? (
					<label style={{ display: "grid", gap: 4, fontSize: "0.86rem" }}>
						<span>Assigned zone</span>
						<input
							type="text"
							disabled
							value={fixedZoneName ? `${fixedZoneName} Zone` : "Assigned Zone"}
							style={{ padding: "8px 10px", borderRadius: 8, border: "1px solid var(--border-color)", background: "var(--surface-muted)", color: "var(--text-secondary)" }}
						/>
					</label>
				) : (
					<label style={{ display: "grid", gap: 4, fontSize: "0.86rem" }}>
						<span>Active zone</span>
						<select
							required
							value={effectiveZoneId}
							onChange={(e) => setZoneId(e.target.value)}
							style={{ padding: "8px 10px", borderRadius: 8, border: "1px solid var(--control-border)", background: "var(--surface-background)", color: "var(--text-primary)" }}
						>
							<option value="">Select a zone</option>
							{zones.map((z) => (
								<option key={z.id} value={z.id}>
									{z.name}
								</option>
							))}
						</select>
					</label>
				)}
				<label style={{ display: "grid", gap: 4, fontSize: "0.86rem" }}>
					<span>Initial meter number (optional)</span>
					<input
						type="text"
						maxLength={100}
						value={meterNumber}
						onChange={(e) => setMeterNumber(e.target.value)}
						placeholder="e.g. MTR-NEW-001"
						style={{ padding: "8px 10px", borderRadius: 8, border: "1px solid var(--control-border)", background: "var(--surface-background)", color: "var(--text-primary)" }}
					/>
				</label>
				{meterNumber.trim() && (
					<label style={{ display: "grid", gap: 4, fontSize: "0.86rem" }}>
						<span>Initial meter tariff category</span>
						<select
							value={tariffCategory}
							onChange={(e) => setTariffCategory(e.target.value)}
							style={{ padding: "8px 10px", borderRadius: 8, border: "1px solid var(--control-border)", background: "var(--surface-background)", color: "var(--text-primary)" }}
						>
							<option value="0">Residential</option>
							<option value="1">Commercial</option>
							<option value="2">Industrial</option>
							<option value="3">Agricultural</option>
						</select>
					</label>
				)}
				{error && <p role="alert" style={{ margin: 0, color: "var(--danger-text)", fontSize: "0.85rem" }}>{error}</p>}
				<div className="modal__footer">
					<button type="button" onClick={onClose} disabled={isSaving}>Cancel</button>
					<button
						type="submit"
						disabled={isSaving}
						style={{ padding: "0.5rem 1rem", borderRadius: 8, border: 0, background: "var(--accent-color)", color: "var(--accent-foreground)", fontWeight: 600, cursor: "pointer" }}
					>
						{isSaving ? "Creating customer…" : "Create Customer"}
					</button>
				</div>
			</form>
		</Modal>
	);
}
