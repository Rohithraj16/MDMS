import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { RouterProvider } from "react-router-dom";
import { router } from "./app/routes";
import "./index.css";
import { ThemeProvider } from "./shared/theme/ThemeProvider";
import { ToastProvider } from "./components/common/ToastProvider";
import { AuthProvider } from "./context";

createRoot(document.getElementById("root")!).render(
	<StrictMode>
		<ThemeProvider>
			<AuthProvider>
				<ToastProvider>
					<RouterProvider router={router} />
				</ToastProvider>
			</AuthProvider>
		</ThemeProvider>
	</StrictMode>,
);
