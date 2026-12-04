import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { RouterProvider } from "react-router-dom";
import { router } from "./app/routes";
import "./index.css";
import { ThemeProvider } from "./shared/theme/ThemeProvider";
import { ToastProvider } from "./components/common/ToastProvider";

createRoot(document.getElementById("root")!).render(
	<StrictMode>
		<ThemeProvider>
			<ToastProvider>
				<RouterProvider router={router} />
			</ToastProvider>
		</ThemeProvider>
	</StrictMode>,
);
