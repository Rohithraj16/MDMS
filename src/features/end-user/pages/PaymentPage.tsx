import { useEffect, useState } from "react";
import { Link, useParams } from "react-router-dom";
import { useToast } from "../../../components/common/ToastContext";
import { getErrorMessage } from "../../../services/http";
import { notifyNotificationsChanged } from "../../../services/notificationsService";
import PageHeader from "../../../shared/components/PageHeader";
import {
	downloadPaymentReceipt,
	getBillDetails,
	payBill,
	type PaymentMethod,
	type PaymentOutcomeDto,
	type PaymentSimulationMode,
} from "../services/billingApi";
import type { BillDetailsDto } from "../types/billing";
import { useActiveCustomerId } from "../hooks/useActiveCustomerId";
import { formatMoney, formatMonth } from "../../../services/clientPolicy";
import "./PaymentPage.css";

const money = formatMoney;
const ALLOW_DEV_SIMULATION = import.meta.env.DEV || import.meta.env.MODE === "test";

export default function PaymentPage() {
	const { billId = "" } = useParams();
	const userId = useActiveCustomerId();
	const { error: toastError, success: toastSuccess } = useToast();
	const [bill, setBill] = useState<BillDetailsDto | null>(null);
	const [loading, setLoading] = useState(true);
	const [requestError, setRequestError] = useState("");
	const [method, setMethod] = useState<PaymentMethod>("Upi");
	const [simulationMode, setSimulationMode] = useState<PaymentSimulationMode>("Default");
	const [paying, setPaying] = useState(false);
	const [outcome, setOutcome] = useState<PaymentOutcomeDto | null>(null);
	const [downloading, setDownloading] = useState(false);

	useEffect(() => {
		const controller = new AbortController();
		if (!userId || !billId) {
			return () => controller.abort();
		}
		getBillDetails(billId, controller.signal)
			.then((result) => setBill(result))
			.catch((error: unknown) => {
				if (!controller.signal.aborted) setRequestError(getErrorMessage(error));
			})
			.finally(() => {
				if (!controller.signal.aborted) setLoading(false);
			});
		return () => controller.abort();
	}, [billId, userId]);

	async function submitPayment(event: React.FormEvent<HTMLFormElement>) {
		event.preventDefault();
		if (!bill || paying || bill.status === 1) return;
		setPaying(true);
		setOutcome(null);
		try {
			const result = await payBill(
				bill.id,
				method,
				ALLOW_DEV_SIMULATION ? simulationMode : undefined,
			);
			setOutcome(result);
			if (result.succeeded) {
				setBill({
					...bill,
					amount: result.payment?.amount ?? bill.amount,
					status: 1,
					paidOn: new Date().toISOString(),
				});
				notifyNotificationsChanged();
				toastSuccess("Payment completed successfully.");
			} else {
				toastError(result.message);
			}
		} catch (error: unknown) {
			toastError(getErrorMessage(error));
		} finally {
			setPaying(false);
		}
	}

	async function downloadReceipt() {
		if (!outcome?.payment) return;
		setDownloading(true);
		try {
			await downloadPaymentReceipt(outcome.payment.id);
			toastSuccess("Payment receipt downloaded.");
		} catch (error: unknown) {
			toastError(getErrorMessage(error));
		} finally {
			setDownloading(false);
		}
	}

	if (!userId || !billId) return <section><PageHeader title="Pay bill" /><p role="alert">A signed-in customer and bill are required.</p></section>;
	if (loading) return <p role="status">Loading payment details…</p>;
	if (requestError || !bill) return <section><PageHeader title="Pay bill" /><p role="alert">{requestError || "Bill not found."}</p></section>;

	return (
		<section className="payment-page">
			<PageHeader title="Pay bill" subtitle={`Bill for ${formatMonth(bill.billingMonth)}`} />
			<div className="payment-card">
				<p className="payment-amount-label">Amount due</p>
				<p className="payment-amount">{money(bill.amount)}</p>
				{bill.lateFee > 0 && <p className="payment-late-fee">Includes {money(bill.lateFee)} late fee</p>}
				{bill.meterNumber && <p>Meter {bill.meterNumber}</p>}
				{bill.status === 1 ? (
					<div className="payment-result payment-result--success" role="status">
						This bill is already paid. <Link to="/user/payments">View payment history</Link>
					</div>
				) : (
					<form onSubmit={(event) => void submitPayment(event)}>
						<fieldset disabled={paying}>
							<legend>Choose a payment method</legend>
							{([["Upi", "UPI"], ["Card", "Debit or credit card"], ["NetBanking", "Net banking"]] as const).map(([value, label]) => (
								<label className="payment-method" key={value}>
									<input type="radio" name="method" value={value} checked={method === value} onChange={() => setMethod(value)} />
									<span>{label}</span>
								</label>
							))}
						</fieldset>
						{ALLOW_DEV_SIMULATION && (
							<label style={{ display: "grid", gap: 4, marginTop: 12, fontSize: "0.85rem" }}>
								<span>Test gateway outcome (Dev/Test only)</span>
								<select
									aria-label="Test gateway outcome"
									value={simulationMode}
									onChange={(e) => setSimulationMode(e.target.value as PaymentSimulationMode)}
									disabled={paying}
									style={{ padding: "7px 10px", borderRadius: 8, border: "1px solid var(--control-border)", background: "var(--surface-background)", color: "var(--text-primary)" }}
								>
									<option value="Default">Deterministic Success (Default)</option>
									<option value="Success">Simulate Payment Success</option>
									<option value="Failure">Simulate Payment Failure (Test Retry)</option>
								</select>
							</label>
						)}
						<p className="payment-mock-note">Mock payment in test mode. Do not enter or share real card details.</p>
						<button className="payment-submit" type="submit" disabled={paying}>
							{paying ? "Processing payment…" : `Pay ${money(bill.amount)}`}
						</button>
					</form>
				)}
				{outcome && (
					<div className={`payment-result ${outcome.succeeded ? "payment-result--success" : "payment-result--failure"}`} role="status">
						<strong>{outcome.succeeded ? "Payment successful" : "Payment failed"}</strong>
						<p>{outcome.message}</p>
						{outcome.transactionId && <p>Transaction ID: <code>{outcome.transactionId}</code></p>}
						{outcome.succeeded && (
							<button type="button" className="payment-submit" onClick={() => void downloadReceipt()} disabled={downloading}>
								{downloading ? "Preparing receipt…" : "Download receipt PDF"}
							</button>
						)}
						{!outcome.succeeded && (
							<p>
								Need help?{" "}
								<Link to={`/user/support?billId=${bill.id}${outcome.payment?.id ? `&paymentId=${outcome.payment.id}` : ""}`}>
									Report payment issue
								</Link>
							</p>
						)}
					</div>
				)}
				<p>
					<Link to={`/user/bills/${bill.id}`}>Back to bill details</Link>
					{" · "}
					<Link to={`/user/support?billId=${bill.id}`}>Report billing issue</Link>
				</p>
			</div>
		</section>
	);
}
