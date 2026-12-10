import { useEffect, useState, type FormEvent } from "react";
import { useToast } from "../../../components/common/ToastContext";
import http, { getErrorMessage } from "../../../services/http";
import { getCustomers } from "../services/zoneApi";
import type { CustomerListItemDto } from "../types/Zone";
import "./AddMeterDialog.css";

interface AddMeterDialogProps {
	isOpen: boolean;
	zoneId: string;
	zoneName?: string;
	fixedCustomerId?: string;
	onClose: () => void;
	onCreated?: () => void;
}

const MAX_METERS_PER_END_USER = 2;

export default function AddMeterDialog({
	isOpen,
	zoneId,
	zoneName,
	fixedCustomerId,
	onClose,
	onCreated,
}: AddMeterDialogProps) {
	const { error: toastError, success: toastSuccess } = useToast();
	const [customerResult, setCustomerResult] = useState<{
		queryKey: string;
		items?: CustomerListItemDto[];
		error?: string;
	} | null>(null);
	const [selectedCustomerId, setSelectedCustomerId] = useState(fixedCustomerId ?? "");
	const [meterNumber, setMeterNumber] = useState("");
	const [formError, setFormError] = useState<string | null>(null);
	const [isSubmitting, setIsSubmitting] = useState(false);
	const [openSeq, setOpenSeq] = useState(0);
	const customerQueryKey = `${zoneId ?? ""}:${fixedCustomerId ?? ""}:${openSeq}`;
	const customers =
		customerResult?.queryKey === customerQueryKey
			? (customerResult.items ?? [])
			: [];
	const selectedCustomer = customers.find((c) => c.id === selectedCustomerId) ?? null;
	const isSelectedCustomerAtLimit = (selectedCustomer?.meterCount ?? 0) >= MAX_METERS_PER_END_USER;
	const customerLoadError =
		customerResult?.queryKey === customerQueryKey
			? (customerResult.error ?? null)
			: null;
	const isLoadingCustomers =
		isOpen && customerResult?.queryKey !== customerQueryKey;

	useEffect(() => {
		if (!isOpen) {
			return;
		}

		const controller = new AbortController();
		getCustomers(zoneId, 1, 100, controller.signal)
			.then((result) => {
				if (controller.signal.aborted) {
					return;
				}
				setCustomerResult({ queryKey: customerQueryKey, items: result.items });
				setSelectedCustomerId((current) => {
					if (fixedCustomerId && result.items.some((customer) => customer.id === fixedCustomerId)) {
						return fixedCustomerId;
					}
					if (result.items.some((customer) => customer.id === current)) {
						return current;
					}
					return (
						result.items.find((customer) => customer.meterCount < MAX_METERS_PER_END_USER)?.id ??
						result.items[0]?.id ??
						""
					);
				});
			})
			.catch((error: unknown) => {
				if (!controller.signal.aborted) {
					setCustomerResult({
						queryKey: customerQueryKey,
						error: getErrorMessage(error),
					});
				}
			});

		return () => controller.abort();
	}, [customerQueryKey, fixedCustomerId, isOpen, zoneId]);

	async function handleSubmit(event: FormEvent<HTMLFormElement>) {
		event.preventDefault();
		const trimmedMeterNumber = meterNumber.trim();
		if (trimmedMeterNumber.length < 4 || trimmedMeterNumber.length > 24) {
			const message = "Meter number must be between 4 and 24 characters.";
			setFormError(message);
			toastError(message);
			return;
		}
		const customer = customers.find((item) => item.id === selectedCustomerId);
		if (!customer) {
			const message = "Select a customer in your assigned zone.";
			setFormError(message);
			toastError(message);
			return;
		}
		if (customer.meterCount >= MAX_METERS_PER_END_USER) {
			const message = `${customer.name} already has ${customer.meterCount} of ${MAX_METERS_PER_END_USER} meters assigned. An End User can have at most 2 meters.`;
			setFormError(message);
			toastError(message);
			return;
		}

		setFormError(null);
		setIsSubmitting(true);
		try {
			await http.post("/api/meters", {
				meterNumber: trimmedMeterNumber,
				customerId: customer.id,
				zoneId,
			});
			toastSuccess(`Meter ${trimmedMeterNumber} created for ${customer.name}.`);
			setMeterNumber("");
			setOpenSeq((seq) => seq + 1);
			onCreated?.();
			onClose();
		} catch (err: unknown) {
			const message = getErrorMessage(err);
			setFormError(message);
			toastError(message);
		} finally {
			setIsSubmitting(false);
		}
	}

	if (!isOpen) {
		return null;
	}

	return (
		<div
			className="add-meter-dialog__backdrop"
			onMouseDown={(event) => {
				if (event.target === event.currentTarget) {
					onClose();
				}
			}}
		>
			<section
				className="add-meter-dialog"
				role="dialog"
				aria-modal="true"
				aria-labelledby="add-meter-dialog-title"
			>
				<h2 id="add-meter-dialog-title">
					{zoneName ? `Add meter to ${zoneName}` : "Add meter"}
				</h2>
				<form onSubmit={handleSubmit}>
					<label className="add-meter-dialog__field">
						<span>Meter number</span>
						<input
							autoFocus
							required
							minLength={4}
							maxLength={24}
							value={meterNumber}
							onChange={(event) => {
								setMeterNumber(event.target.value);
								setFormError(null);
							}}
							placeholder="MTR-2001"
						/>
					</label>
					<label className="add-meter-dialog__field">
						<span>Customer</span>
						<select
							required
							value={selectedCustomerId}
							onChange={(event) => {
								setSelectedCustomerId(event.target.value);
								setFormError(null);
							}}
							disabled={isLoadingCustomers || customers.length === 0 || Boolean(fixedCustomerId)}
						>
							{customers.map((customer) => (
								<option key={customer.id} value={customer.id}>
									{customer.name} ({customer.meterCount} of 2 meters assigned) — {customer.email}
								</option>
							))}
						</select>
					</label>
					{selectedCustomer && (
						<p className={isSelectedCustomerAtLimit ? "add-meter-dialog__error" : "add-meter-dialog__status"}>
							{isSelectedCustomerAtLimit
								? `Meter limit reached: ${selectedCustomer.meterCount} of 2 meters assigned. Cannot assign a 3rd meter.`
								: `Customer quota: ${selectedCustomer.meterCount} of 2 meters assigned.`}
						</p>
					)}
					{isLoadingCustomers && (
						<p className="add-meter-dialog__status" role="status">
							Loading customers…
						</p>
					)}
					{!isLoadingCustomers &&
						!customerLoadError &&
						customers.length === 0 && (
							<p className="add-meter-dialog__status">
								No customers are available.
							</p>
						)}
					{(formError || customerLoadError) && (
						<p className="add-meter-dialog__error" role="alert">
							{formError ?? customerLoadError}
						</p>
					)}
					<div className="add-meter-dialog__actions">
						<button
							className="add-meter-dialog__button add-meter-dialog__button--secondary"
							type="button"
							disabled={isSubmitting}
							onClick={onClose}
						>
							Cancel
						</button>
						<button
							className="add-meter-dialog__button add-meter-dialog__button--primary"
							type="submit"
							disabled={isLoadingCustomers || customers.length === 0 || isSubmitting || isSelectedCustomerAtLimit}
						>
							{isSubmitting ? "Creating…" : "Create Meter"}
						</button>
					</div>
				</form>
			</section>
		</div>
	);
}
