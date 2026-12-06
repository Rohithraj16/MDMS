import http from "./http";

function parseDispositionFilename(headerValue: string | undefined): string | null {
	if (!headerValue) return null;
	const utf8Match = /filename\*=UTF-8''([^;]+)/i.exec(headerValue);
	if (utf8Match?.[1]) {
		try {
			return decodeURIComponent(utf8Match[1].trim());
		} catch {
			return utf8Match[1].trim();
		}
	}

	const basicMatch = /filename="?([^";]+)"?/i.exec(headerValue);
	return basicMatch?.[1]?.trim() || null;
}

export async function downloadAuthenticatedFile(
	url: string,
	params: Record<string, unknown> | undefined,
	fallbackFilename: string,
): Promise<string> {
	const response = await http.get<Blob>(url, {
		params,
		responseType: "blob",
	});

	const contentDisposition = response.headers["content-disposition"] as string | undefined;
	const filename = parseDispositionFilename(contentDisposition) ?? fallbackFilename;
	const blobUrl = URL.createObjectURL(response.data);
	try {
		const anchor = document.createElement("a");
		anchor.href = blobUrl;
		anchor.download = filename;
		document.body.append(anchor);
		anchor.click();
		anchor.remove();
	} finally {
		window.setTimeout(() => URL.revokeObjectURL(blobUrl), 1000);
	}

	return filename;
}
