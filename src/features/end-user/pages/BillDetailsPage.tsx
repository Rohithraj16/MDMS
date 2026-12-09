import { useEffect, useState } from "react";
import { Link, useParams } from "react-router-dom";
import { useToast } from "../../../components/common/ToastContext";
import { getErrorMessage } from "../../../services/http";
import PageHeader from "../../../shared/components/PageHeader";
import StatusBadge from "../../../shared/components/StatusBadge";
import { downloadBillPdf, getBillDetails } from "../services/billingApi";
import type { BillDetailsDto, BillStatus } from "../types/billing";
import { useActiveCustomerId } from "../hooks/useActiveCustomerId";
import { formatDate, formatMoney, formatMonth } from "../../../services/clientPolicy";
import "./BillDetailsPage.css";

const money = formatMoney;
const date = formatDate;

const statusLabel: Record<BillStatus, string> = {
	0: "Pending",
	1: "Paid",
	2: "Overdue",
};

export default function BillDetailsPage() {
	const userId = useActiveCustomerId();
	const { billId = "" } = useParams();
	const { error: toastError, success: toastSuccess } = useToast();
	const [isDownloadingPdf, setIsDownloadingPdf] = useState(false);
	const [requestState, setRequestState] = useState<{
		key: string;
		details: BillDetailsDto | null;
		error: string;
		loading: boolean;
	}>({ key: "", details: null, error: "", loading: true });
	const requestKey = `${userId ?? ""}:${billId}`;
	const isCurrentRequest = requestState.key === requestKey;
	const details = isCurrentRequest ? requestState.details : null;
	const loading = Boolean(userId) && (!isCurrentRequest || requestState.loading);
	const error = userId
		? isCurrentRequest
			? requestState.error
			: ""
		: "A signed-in end-user account is required to load bill details.";

	useEffect(() => {
		const controller = new AbortController();
		if (!userId) {
			return () => controller.abort();
		}

		getBillDetails(billId, controller.signal)
			.then((nextDetails) => {
				setRequestState({
					key: requestKey,
					details: nextDetails,
					error: "",
					loading: false,
				});
			})
			.catch((err: unknown) => {
				if (!controller.signal.aborted) {
					setRequestState({
						key: requestKey,
						details: null,
						error: getErrorMessage(err),
						loading: false,
					});
				}
			});
		return () => controller.abort();
	}, [billId, requestKey, userId]);

	async function handleDownloadPdf() {
		if (!billId) return;
		setIsDownloadingPdf(true);
		try {
			await downloadBillPdf(billId);
			toastSuccess("Bill PDF downloaded.");
		} catch (err: unknown) {
			toastError(getErrorMessage(err));
		} finally {
			setIsDownloadingPdf(false);
		}
	}

	if (loading) return <p role="status" className="bill-details-state">Loading bill details…</p>;
	if (error || !details) return (
		<section className="bill-details-page">
			<PageHeader title="Bill details" />
			<p role="alert" className="bill-details-error">{error || "Bill not found."}</p>
			<Link to="/user/bills">Back to bills</Link>
		</section>
	);

	const bill = details;
	return (
		<section className="bill-details-page">
			<div className="no-print"><PageHeader
				title={`Bill for ${formatMonth(bill.billingMonth)}`}
				actions={
					<div style={{ display: "flex", gap: "8px", flexWrap: "wrap" }}>
						{bill.status !== 1 && <Link className="bill-print-button" to={`/user/bills/${bill.id}/pay`}>Pay bill</Link>}
						<button
							className="bill-print-button"
							type="button"
							onClick={() => void handleDownloadPdf()}
							disabled={isDownloadingPdf}
						>
							{isDownloadingPdf ? "Generating PDF…" : "Download PDF"}
						</button>
						<button className="bill-print-button" type="button" onClick={() => window.print()}>
							Print bill
						</button>
						<Link className="bill-print-button" to={`/user/support?billId=${bill.id}`}>
							Report issue
						</Link>
					</div>
				}
			/></div>
			<div className="bill-summary">
				{bill.meterNumber && <div><span>Meter</span><strong>{bill.meterNumber}</strong></div>}
				<div><span>Billing period</span><strong>{formatMonth(bill.billingMonth)}</strong></div>
				<div><span>Total amount</span><strong>{money(bill.amount)}</strong></div>
				<div><span>Consumption</span><strong>{bill.unitsKwh.toLocaleString("en-IN", { maximumFractionDigits: 2 })} kWh</strong></div>
				<div><span>Due date</span><strong>{date(bill.dueDate)}</strong></div>
				<div><span>Status</span><StatusBadge label={statusLabel[bill.status]} tone={bill.status === 1 ? "success" : bill.status === 2 ? "danger" : "warning"} /></div>
				{bill.paidOn && <div><span>Paid on</span><strong>{date(bill.paidOn)}</strong></div>}
			</div>
			<section className="bill-charge-breakdown" aria-labelledby="bill-charges-heading">
				<h2 id="bill-charges-heading">Charge breakdown</h2>
				<dl>
					<div><dt>Energy charge</dt><dd>{money(bill.energyCharge)}</dd></div>
					<div><dt>Fixed charge</dt><dd>{money(bill.fixedCharge)}</dd></div>
					<div><dt>Electricity tax</dt><dd>{money(bill.tax)}</dd></div>
					{bill.lateFee > 0 && <div><dt>Late fee</dt><dd>{money(bill.lateFee)}</dd></div>}
					<div><dt>Total</dt><dd>{money(bill.amount)}</dd></div>
				</dl>
			</section>
			<div className="bill-days-heading"><h2>Daily readings and charges</h2><span>{bill.days.length} readings</span></div>
			<div className="bill-days-table-wrap">
				<table className="bill-days-table">
					<thead><tr><th>Date</th><th>Meter reading (kWh)</th><th>Consumption (kWh)</th><th>Cost</th></tr></thead>
					<tbody>{bill.days.length > 0 ? bill.days.map((day) => <tr key={day.date}><td>{date(day.date)}</td><td>{day.reading.toLocaleString("en-IN", { maximumFractionDigits: 2 })}</td><td>{day.consumption.toFixed(2)}</td><td>{money(day.cost)}</td></tr>) : <tr><td colSpan={4}>No daily readings are available for this bill.</td></tr>}</tbody>
				</table>
			</div>
			<p className="bill-detail-footer no-print"><Link to="/user/bills">← Back to bills</Link></p>
		</section>
	);
}
