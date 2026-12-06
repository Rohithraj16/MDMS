import { useState, type ChangeEvent } from "react";
import { useToast } from "../../components/common/ToastContext";
import { getErrorMessage } from "../../services/http";
import "./CsvImportModal.css";

export interface PreviewRowSummary {
	rowNumber: number;
	summary: string;
	errors: string[];
	isValid: boolean;
}

export interface CsvImportPreviewView {
	isValid: boolean;
	policy: string;
	totalRows: number;
	validCount: number;
	errorCount: number;
	fileErrors: string[];
	rows: PreviewRowSummary[];
}

interface CsvImportModalProps {
	isOpen: boolean;
	title: string;
	description: string;
	requiredColumnsHint: string;
	onClose: () => void;
	onPreview: (file: File) => Promise<CsvImportPreviewView>;
	onConfirm: () => Promise<{ succeeded: boolean; importedCount: number; errors: string[] }>;
	onImported: () => void;
}

export default function CsvImportModal({
	isOpen,
	title,
	description,
	requiredColumnsHint,
	onClose,
	onPreview,
	onConfirm,
	onImported,
}: CsvImportModalProps) {
	const { error: toastError, success: toastSuccess } = useToast();
	const [selectedFile, setSelectedFile] = useState<File | null>(null);
	const [preview, setPreview] = useState<CsvImportPreviewView | null>(null);
	const [isPreviewing, setIsPreviewing] = useState(false);
	const [isConfirming, setIsConfirming] = useState(false);
	const [errorMessage, setErrorMessage] = useState("");

	if (!isOpen) return null;

	function resetState() {
		setSelectedFile(null);
		setPreview(null);
		setErrorMessage("");
	}

	function handleFileChange(event: ChangeEvent<HTMLInputElement>) {
		const file = event.target.files?.[0] ?? null;
		setSelectedFile(file);
		setPreview(null);
		setErrorMessage("");
		if (file && !file.name.toLowerCase().endsWith(".csv")) {
			setErrorMessage("Please select a .csv file.");
		}
	}

	async function handlePreview() {
		if (!selectedFile) {
			setErrorMessage("Please choose a CSV file first.");
			return;
		}

		setIsPreviewing(true);
		setErrorMessage("");
		try {
			const result = await onPreview(selectedFile);
			setPreview(result);
		} catch (err: unknown) {
			const msg = getErrorMessage(err);
			setErrorMessage(msg);
			toastError(msg);
		} finally {
			setIsPreviewing(false);
		}
	}

	async function handleConfirm() {
		if (!preview || !preview.isValid) return;
		setIsConfirming(true);
		setErrorMessage("");
		try {
			const result = await onConfirm();
			if (!result.succeeded) {
				const msg = result.errors.join(" ") || "Import failed validation.";
				setErrorMessage(msg);
				toastError(msg);
				return;
			}
			toastSuccess(`Successfully imported ${result.importedCount} record(s).`);
			resetState();
			onClose();
			onImported();
		} catch (err: unknown) {
			const msg = getErrorMessage(err);
			setErrorMessage(msg);
			toastError(msg);
		} finally {
			setIsConfirming(false);
		}
	}

	return (
		<div
			className="csv-import-backdrop"
			onMouseDown={(event) => {
				if (event.target === event.currentTarget && !isPreviewing && !isConfirming) {
					resetState();
					onClose();
				}
			}}
		>
			<section
				className="csv-import-dialog"
				role="dialog"
				aria-modal="true"
				aria-labelledby="csv-import-title"
			>
				<div className="csv-import-header">
					<div>
						<h2 id="csv-import-title">{title}</h2>
						<p>{description}</p>
					</div>
					<button
						type="button"
						className="csv-import-close"
						aria-label="Close CSV import"
						disabled={isPreviewing || isConfirming}
						onClick={() => {
							resetState();
							onClose();
						}}
					>
						×
					</button>
				</div>

				<p className="csv-import-hint">{requiredColumnsHint}</p>

				<div className="csv-import-upload">
					<input
						type="file"
						accept=".csv,text/csv"
						aria-label="Select CSV file"
						onChange={handleFileChange}
						disabled={isPreviewing || isConfirming}
					/>
					<button
						type="button"
						className="csv-import-btn csv-import-btn--secondary"
						onClick={() => void handlePreview()}
						disabled={!selectedFile || isPreviewing || isConfirming}
					>
						{isPreviewing ? "Validating…" : "Upload & Preview"}
					</button>
				</div>

				{errorMessage && (
					<p className="csv-import-error" role="alert">
						{errorMessage}
					</p>
				)}

				{preview && (
					<div className="csv-import-preview">
						<div className="csv-import-summary">
							<span>Policy: {preview.policy}</span>
							<span>Total: {preview.totalRows}</span>
							<span>Valid: {preview.validCount}</span>
							<span>Errors: {preview.errorCount}</span>
						</div>

						{preview.fileErrors.length > 0 && (
							<ul className="csv-import-file-errors" role="alert">
								{preview.fileErrors.map((err, idx) => (
									<li key={idx}>{err}</li>
								))}
							</ul>
						)}

						{preview.rows.length > 0 && (
							<div className="csv-import-table-wrap">
								<table className="csv-import-table">
									<thead>
										<tr>
											<th>Row</th>
											<th>Record</th>
											<th>Validation</th>
										</tr>
									</thead>
									<tbody>
										{preview.rows.map((row) => (
											<tr key={row.rowNumber} className={row.isValid ? "" : "is-invalid"}>
												<td>{row.rowNumber}</td>
												<td>{row.summary}</td>
												<td>
													{row.isValid ? (
														<span className="csv-import-ok">Valid</span>
													) : (
														<span className="csv-import-row-err">{row.errors.join(" ")}</span>
													)}
												</td>
											</tr>
										))}
									</tbody>
								</table>
							</div>
						)}
					</div>
				)}

				<div className="csv-import-actions">
					<button
						type="button"
						className="csv-import-btn csv-import-btn--secondary"
						disabled={isPreviewing || isConfirming}
						onClick={() => {
							resetState();
							onClose();
						}}
					>
						Cancel
					</button>
					<button
						type="button"
						className="csv-import-btn csv-import-btn--primary"
						disabled={!preview || !preview.isValid || isPreviewing || isConfirming}
						onClick={() => void handleConfirm()}
					>
						{isConfirming
							? "Importing…"
							: preview?.isValid
								? `Confirm Import (${preview.validCount})`
								: "Confirm Import"}
					</button>
				</div>
			</section>
		</div>
	);
}
