import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { RouterProvider } from "react-router-dom";
import { router } from "./app/routes";
import "./index.css";
import { ThemeProvider } from "./shared/theme/ThemeProvider";
import { ToastProvider } from "./components/common/ToastProvider";
import { AuthProvider } from "./context";
import { DevSessionProvider } from "./shared/session/DevSession";

createRoot(document.getElementById("root")!).render(
	<StrictMode>
		<ThemeProvider>
			<AuthProvider>
				<DevSessionProvider>
					<ToastProvider>
						<RouterProvider router={router} />
					</ToastProvider>
				</DevSessionProvider>
			</AuthProvider>
		</ThemeProvider>
	</StrictMode>,
);
