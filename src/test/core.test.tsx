import { fireEvent, render, screen } from "@testing-library/react";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { describe, expect, it } from "vitest";
import { AuthContext } from "../context/AuthContextValue";
import { RoleRoute } from "../components/common/RoleRoute";
import { DevSessionProvider } from "../shared/session/DevSession";
import DataTable from "../shared/components/DataTable";
import { validateConfirm, validateEmail, validatePassword } from "../features/auth/utils/validators";

describe("role guard", () => {
	const user = { id: "user-1", name: "Zone Admin", email: "zone@example.test", role: "ZoneAdmin" as const, zoneId: "zone-1" };
	function renderGuard(role: "EndUser" | "ZoneAdmin" | "Enterprise" | null) {
		return render(<AuthContext.Provider value={{ user: role ? { ...user, role } : null, token: null, isAuthenticated: Boolean(role), login: async () => user, logout: () => undefined, updateUser: () => undefined }}>
			<DevSessionProvider><MemoryRouter initialEntries={["/guard"]}><Routes>
				<Route path="/guard" element={<RoleRoute role="ZoneAdmin" />}><Route index element={<p>Zone content</p>} /></Route>
				<Route path="/access-denied" element={<p>Access denied</p>} />
				<Route path="/login" element={<p>Login</p>} />
			</Routes></MemoryRouter></DevSessionProvider>
		</AuthContext.Provider>);
	}

	it("renders the permitted role", () => { renderGuard("ZoneAdmin"); expect(screen.getByText("Zone content")).toBeInTheDocument(); });
	it("blocks a different role", () => { renderGuard("EndUser"); expect(screen.getByText("Access denied")).toBeInTheDocument(); });
	it("redirects an anonymous user to login", () => { renderGuard(null); expect(screen.getByText("Login")).toBeInTheDocument(); });
});

describe("DataTable", () => {
	const rows = [{ id: "2", name: "Beta", units: 12 }, { id: "1", name: "Alpha", units: 4 }, { id: "3", name: "Gamma", units: 9 }];
	const columns = [{ key: "name" as const, header: "Name" }, { key: "units" as const, header: "Units" }];
	it("renders the rows and headings", () => { render(<DataTable data={rows} columns={columns} getRowKey={(row) => row.id} />); expect(screen.getByRole("columnheader", { name: "Name" })).toBeInTheDocument(); expect(screen.getByText("Gamma")).toBeInTheDocument(); });
	it("searches the displayed records", () => { render(<DataTable data={rows} columns={columns} getRowKey={(row) => row.id} />); fireEvent.change(screen.getByRole("searchbox"), { target: { value: "beta" } }); expect(screen.getByText("Beta")).toBeInTheDocument(); expect(screen.queryByText("Alpha")).not.toBeInTheDocument(); });
	it("sorts values when a column heading is selected", () => { render(<DataTable data={rows} columns={columns} getRowKey={(row) => row.id} />); fireEvent.click(screen.getByRole("button", { name: "Units" })); const tableRows = screen.getAllByRole("row"); expect(tableRows[1]).toHaveTextContent("Alpha"); });
	it("shows an empty state", () => { render(<DataTable data={[] as typeof rows} columns={columns} getRowKey={(row) => row.id} />); expect(screen.getByText("No records found.")).toBeInTheDocument(); });
});

describe("form validation", () => {
	it("requires a valid email", () => { expect(validateEmail("")).toBe("Email is required"); expect(validateEmail("bad")).toContain("valid"); expect(validateEmail("a@example.test")).toBe(""); });
	it("checks password requirements", () => { expect(validatePassword("short")).toContain("8 characters"); expect(validatePassword("StrongPass1!")).toBe(""); });
	it("requires matching confirmation", () => { expect(validateConfirm("StrongPass1!", "")).toContain("confirm"); expect(validateConfirm("StrongPass1!", "different")).toContain("match"); expect(validateConfirm("same", "same")).toBe(""); });
});
