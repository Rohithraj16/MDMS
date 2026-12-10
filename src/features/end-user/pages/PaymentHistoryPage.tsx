import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { useToast } from "../../../components/common/ToastContext";
import { getErrorMessage } from "../../../services/http";
import PageHeader from "../../../shared/components/PageHeader";
import StatusBadge from "../../../shared/components/StatusBadge";
import { downloadPaymentReceipt, getPaymentHistory, type PaymentHistoryItemDto, type PaymentStatus } from "../services/billingApi";
import type { PagedResultDto } from "../types/common";
import { formatDateTime, formatMoney, formatMonth } from "../../../services/clientPolicy";
import "./PaymentHistoryPage.css";

const methods = ["UPI", "Card", "Net banking"];
const money = formatMoney;

export default function PaymentHistoryPage() {
	const { error: toastError, success: toastSuccess } = useToast();
	const [statusFilter, setStatusFilter] = useState<"" | PaymentStatus>("");
	const [methodFilter, setMethodFilter] = useState<"" | 0 | 1 | 2>("");
	const [page, setPage] = useState(1);
	const [attempt, setAttempt] = useState(0);
	const [state, setState] = useState<{
		key: string;
		result: PagedResultDto<PaymentHistoryItemDto> | null;
		error: string;
	}>({ key: "", result: null, error: "" });
	const [downloading, setDownloading] = useState<string | null>(null);

	const requestKey = `${page}:${statusFilter}:${methodFilter}:${attempt}`;
	const isCurrent = state.key === requestKey;
	const loading = !isCurrent;
	const error = isCurrent ? state.error : "";
	const result = isCurrent ? state.result : null;

	useEffect(() => {
		const controller = new AbortController();
		getPaymentHistory(
			page,
			15,
			controller.signal,
			statusFilter === "" ? undefined : statusFilter,
			methodFilter === "" ? undefined : methodFilter,
		)
			.then((data) => {
				if (!controller.signal.aborted) {
					setState({ key: requestKey, result: data, error: "" });
				}
			})
			.catch((err: unknown) => {
				if (!controller.signal.aborted) {
					setState({ key: requestKey, result: null, error: getErrorMessage(err) });
				}
			});
		return () => controller.abort();
	}, [attempt, methodFilter, page, requestKey, statusFilter]);

	async function receipt(paymentId: string) {
		setDownloading(paymentId);
		try {
			await downloadPaymentReceipt(paymentId);
			toastSuccess("Receipt downloaded.");
		} catch (err: unknown) {
			toastError(getErrorMessage(err));
		} finally {
			setDownloading(null);
		}
	}

	return (
		<section className="payment-history-page">
			<PageHeader title="Payment history" subtitle="Payments and attempts made on your bills." />
			<div style={{ display: "flex", gap: 10, flexWrap: "wrap", marginBottom: 14 }}>
				<select
					aria-label="Filter by payment status"
					value={statusFilter}
					onChange={(e) => {
						setStatusFilter(e.target.value === "" ? "" : (Number(e.target.value) as PaymentStatus));
						setPage(1);
					}}
					style={{ padding: "8px 10px", borderRadius: 8, border: "1px solid var(--control-border)", background: "var(--surface-background)", color: "var(--text-primary)" }}
				>
					<option value="">All statuses</option>
					<option value="0">Succeeded</option>
					<option value="1">Failed</option>
				</select>
				<select
					aria-label="Filter by payment method"
					value={methodFilter}
					onChange={(e) => {
						setMethodFilter(e.target.value === "" ? "" : (Number(e.target.value) as 0 | 1 | 2));
						setPage(1);
					}}
					style={{ padding: "8px 10px", borderRadius: 8, border: "1px solid var(--control-border)", background: "var(--surface-background)", color: "var(--text-primary)" }}
				>
					<option value="">All methods</option>
					<option value="0">UPI</option>
					<option value="1">Card</option>
					<option value="2">Net banking</option>
				</select>
			</div>

			{loading ? (
				<p role="status">Loading payment history…</p>
			) : error ? (
				<div role="alert">
					<p>{error}</p>
					<button type="button" onClick={() => setAttempt((value) => value + 1)}>Try again</button>
				</div>
			) : (
				<div className="payment-history-table-wrap">
					<table className="data-table">
						<thead>
							<tr>
								<th>Paid or attempted</th>
								<th>Billing month</th>
								<th>Amount</th>
								<th>Method</th>
								<th>Status</th>
								<th>Transaction</th>
								<th>Receipt & Support</th>
							</tr>
						</thead>
						<tbody>
							{result?.items.length ? (
								result.items.map((payment) => (
									<tr key={payment.id}>
										<td>{formatDateTime(payment.createdAt)}</td>
										<td>
											<Link to={`/user/bills/${payment.billId}`}>{formatMonth(payment.billingMonth)}</Link>
										</td>
										<td>{money(payment.amount)}</td>
										<td>{methods[payment.method] ?? "Payment method"}</td>
										<td>
											<StatusBadge
												label={payment.status === 0 ? "Succeeded" : "Failed"}
												tone={payment.status === 0 ? "success" : "danger"}
											/>
										</td>
										<td><code>{payment.transactionId}</code></td>
										<td>
											<div style={{ display: "flex", gap: 8, flexWrap: "wrap", alignItems: "center" }}>
												{payment.status === 0 ? (
													<button type="button" disabled={downloading === payment.id} onClick={() => void receipt(payment.id)}>
														{downloading === payment.id ? "Preparing…" : "Receipt PDF"}
													</button>
												) : (
													<Link to={`/user/bills/${payment.billId}/pay`}>Retry</Link>
												)}
												<Link to={`/user/support?billId=${payment.billId}&paymentId=${payment.id}`}>Help</Link>
											</div>
										</td>
									</tr>
								))
							) : (
								<tr><td colSpan={7}>No payment attempts yet.</td></tr>
							)}
						</tbody>
					</table>
				</div>
			)}
			{result && result.totalPages > 1 && (
				<nav className="payment-history-pagination" aria-label="Payment history pages">
					<button type="button" disabled={page <= 1} onClick={() => setPage((value) => value - 1)}>Previous</button>
					<span>Page {page} of {result.totalPages}</span>
					<button type="button" disabled={page >= result.totalPages} onClick={() => setPage((value) => value + 1)}>Next</button>
				</nav>
			)}
		</section>
	);
}
