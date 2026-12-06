import { useEffect, useState } from "react";
import type { FormEvent } from "react";
import { FormField, SubmitButton } from "../../components/common";
import { useToast } from "../../components/common/ToastContext";
import { useAuth } from "../../context";
import {
	changePassword,
	getProfile,
	updateProfile as saveProfile,
} from "../../services/authService";
import { getErrorMessage } from "../../services/http";
import {
	getNotificationPreferences,
	updateNotificationPreferences,
	type NotificationTypePreferenceDto,
} from "../../services/notificationsService";
import { validateConfirm, validateEmail, validatePassword } from "../../features/auth/utils/validators";
import PageHeader from "../components/PageHeader";
import "./ProfilePage.css";

type ProfileTab = "profile" | "security" | "notifications";

interface ProfileFormErrors {
	name: string;
	email: string;
	phone: string;
	currentPassword: string;
	newPassword: string;
	confirmPassword: string;
}

const emptyErrors: ProfileFormErrors = {
	name: "",
	email: "",
	phone: "",
	currentPassword: "",
	newPassword: "",
	confirmPassword: "",
};

const tabs: { id: ProfileTab; label: string }[] = [
	{ id: "profile", label: "Profile" },
	{ id: "security", label: "Security" },
	{ id: "notifications", label: "Notifications" },
];

export default function ProfilePage() {
	const { user, updateUser } = useAuth();
	const { error: toastError, success: toastSuccess } = useToast();
	const [tab, setTab] = useState<ProfileTab>("profile");
	const [name, setName] = useState(user?.name ?? "");
	const [email, setEmail] = useState(user?.email ?? "");
	const [phone, setPhone] = useState("");
	const [currentPassword, setCurrentPassword] = useState("");
	const [newPassword, setNewPassword] = useState("");
	const [confirmPassword, setConfirmPassword] = useState("");
	const [emailAlerts, setEmailAlerts] = useState(true);
	const [billReminders, setBillReminders] = useState(true);
	const [smsAlerts, setSmsAlerts] = useState(false);
	const [otherPreferences, setOtherPreferences] = useState<NotificationTypePreferenceDto[]>([]);
	const [isLoadingPrefs, setIsLoadingPrefs] = useState(true);
	const [errors, setErrors] = useState<ProfileFormErrors>(emptyErrors);
	const [feedback, setFeedback] = useState("");
	const [submitError, setSubmitError] = useState("");
	const [profileLoadError, setProfileLoadError] = useState("");
	const [isLoadingProfile, setIsLoadingProfile] = useState(true);
	const [isSaving, setIsSaving] = useState(false);
	const [reloadAttempt, setReloadAttempt] = useState(0);

	useEffect(() => {
		let isActive = true;
		void Promise.all([getProfile(), getNotificationPreferences()])
			.then(([profile, prefs]) => {
				if (!isActive) return;
				setName(profile.name);
				setEmail(profile.email);
				setPhone(profile.phone);
				updateUser({ name: profile.name, email: profile.email });
				setEmailAlerts(prefs.emailEnabled);
				setSmsAlerts(prefs.smsEnabled);
				const billingPref = prefs.preferences.find(
					(p) => p.type === "Billing" || p.type === 0,
				);
				if (billingPref !== undefined) {
					setBillReminders(billingPref.isEnabled);
				}
				setOtherPreferences(
					prefs.preferences.filter((p) => p.type !== "Billing" && p.type !== 0),
				);
			})
			.catch((error: unknown) => {
				if (!isActive) return;
				const message = getErrorMessage(error);
				setProfileLoadError(message);
				toastError(message);
			})
			.finally(() => {
				if (isActive) {
					setIsLoadingProfile(false);
					setIsLoadingPrefs(false);
				}
			});

		return () => {
			isActive = false;
		};
	}, [reloadAttempt, toastError, updateUser]);

	const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
		event.preventDefault();
		setFeedback("");
		setSubmitError("");

		if (tab === "profile") {
			const nextErrors = {
				...emptyErrors,
				name: name.trim() ? "" : "Name is required.",
				email: validateEmail(email),
				phone: /^\+?[0-9\s()-]{7,20}$/.test(phone.trim())
					? ""
					: "Enter a valid phone number.",
			};
			setErrors(nextErrors);
			if (nextErrors.name || nextErrors.email || nextErrors.phone || profileLoadError) {
				return;
			}

			setIsSaving(true);
			try {
				const profile = await saveProfile({
					name: name.trim(),
					email: email.trim(),
					phone: phone.trim(),
				});
				setName(profile.name);
				setEmail(profile.email);
				setPhone(profile.phone);
				updateUser({ name: profile.name, email: profile.email });
				toastSuccess("Profile updated successfully.");
			} catch (error) {
				const message = getErrorMessage(error);
				setSubmitError(message);
				toastError(message);
			} finally {
				setIsSaving(false);
			}
			return;
		}

		if (tab === "security") {
			const nextErrors = {
				...emptyErrors,
				currentPassword: currentPassword ? "" : "Enter your current password.",
				newPassword: validatePassword(newPassword),
				confirmPassword: validateConfirm(newPassword, confirmPassword),
			};
			setErrors(nextErrors);
			if (
				nextErrors.currentPassword ||
				nextErrors.newPassword ||
				nextErrors.confirmPassword
			) {
				return;
			}

			setIsSaving(true);
			try {
				await changePassword({ currentPassword, newPassword });
				setCurrentPassword("");
				setNewPassword("");
				setConfirmPassword("");
				setErrors(emptyErrors);
				toastSuccess("Password changed successfully.");
			} catch (error) {
				const message = getErrorMessage(error);
				setSubmitError(message);
				toastError(message);
			} finally {
				setIsSaving(false);
			}
			return;
		}

		setErrors(emptyErrors);
		setIsSaving(true);
		try {
			const updated = await updateNotificationPreferences({
				emailEnabled: emailAlerts,
				smsEnabled: smsAlerts,
				preferences: [
					{ type: "Billing", isEnabled: billReminders },
					...otherPreferences,
				],
			});
			setEmailAlerts(updated.emailEnabled);
			setSmsAlerts(updated.smsEnabled);
			setFeedback(
				updated.smsEnabled
					? "Notification preferences saved. SMS alerts are simulated in this environment (no SMS gateway configured)."
					: "Notification preferences saved.",
			);
			toastSuccess("Notification preferences saved.");
		} catch (error) {
			const message = getErrorMessage(error);
			setSubmitError(message);
			toastError(message);
		} finally {
			setIsSaving(false);
		}
	};

	return (
		<section className="profile-page">
			<PageHeader
				title="Profile and settings"
				subtitle="Manage your personal details, security and notification preferences."
			/>
			<div className="profile-tabs" role="tablist" aria-label="Profile settings sections">
				{tabs.map((item) => (
					<button
						key={item.id}
						type="button"
						role="tab"
						id={`profile-tab-${item.id}`}
						aria-selected={tab === item.id}
						aria-controls="profile-tab-panel"
						tabIndex={tab === item.id ? 0 : -1}
						className={tab === item.id ? "profile-tabs__tab is-active" : "profile-tabs__tab"}
						onClick={() => {
							setTab(item.id);
							setFeedback("");
							setSubmitError("");
							setErrors(emptyErrors);
						}}
					>
						{item.label}
					</button>
				))}
			</div>

			<form className="profile-card" onSubmit={handleSubmit} noValidate>
				<div id="profile-tab-panel" role="tabpanel" aria-labelledby={`profile-tab-${tab}`}>
					{tab === "profile" && (
						<>
							<h2>Personal details</h2>
							<p className="profile-description">Keep your contact details up to date.</p>
							{isLoadingProfile && (
								<p className="profile-description" role="status">Loading profile details...</p>
							)}
							{profileLoadError && (
								<div className="profile-error" role="alert">
									<p>{profileLoadError}</p>
									<button
										type="button"
										className="profile-save"
										onClick={() => {
											setProfileLoadError("");
											setIsLoadingProfile(true);
											setReloadAttempt((attempt) => attempt + 1);
										}}
										disabled={isLoadingProfile}
									>
										Retry loading profile
									</button>
								</div>
							)}
							<FormField
								id="profile-name"
								name="name"
								label="Full name"
								autoComplete="name"
								value={name}
								onChange={(event) => setName(event.target.value)}
								error={errors.name}
							/>
							<FormField
								id="profile-email"
								name="email"
								type="email"
								label="Email address"
								autoComplete="email"
								value={email}
								onChange={(event) => setEmail(event.target.value)}
								error={errors.email}
							/>
							<FormField
								id="profile-phone"
								name="phone"
								type="tel"
								label="Phone number"
								autoComplete="tel"
								value={phone}
								onChange={(event) => setPhone(event.target.value)}
								error={errors.phone}
							/>
						</>
					)}

					{tab === "security" && (
						<>
							<h2>Change password</h2>
							<p className="profile-description">Use at least 8 characters for your new password.</p>
							<FormField
								id="current-password"
								name="currentPassword"
								type="password"
								label="Current password"
								autoComplete="current-password"
								value={currentPassword}
								onChange={(event) => setCurrentPassword(event.target.value)}
								error={errors.currentPassword}
							/>
							<FormField
								id="new-password"
								name="newPassword"
								type="password"
								label="New password"
								autoComplete="new-password"
								value={newPassword}
								onChange={(event) => setNewPassword(event.target.value)}
								error={errors.newPassword}
							/>
							<FormField
								id="confirm-password"
								name="confirmPassword"
								type="password"
								label="Confirm new password"
								autoComplete="new-password"
								value={confirmPassword}
								onChange={(event) => setConfirmPassword(event.target.value)}
								error={errors.confirmPassword}
							/>
						</>
					)}

					{tab === "notifications" && (
						<>
							<h2>Notification preferences</h2>
							<p className="profile-description">Choose how you want to hear about account activity.</p>
							<label className="profile-toggle"><span><strong>Email alerts</strong><small>Important meter and account updates</small></span><input type="checkbox" checked={emailAlerts} onChange={(event) => { setEmailAlerts(event.target.checked); setFeedback(""); }} /><span className="profile-toggle__track" aria-hidden="true" /></label>
							<label className="profile-toggle"><span><strong>Bill reminders</strong><small>Due dates and payment confirmations</small></span><input type="checkbox" checked={billReminders} onChange={(event) => { setBillReminders(event.target.checked); setFeedback(""); }} /><span className="profile-toggle__track" aria-hidden="true" /></label>
							<label className="profile-toggle"><span><strong>SMS notifications</strong><small>Time-sensitive alerts by text message</small></span><input type="checkbox" checked={smsAlerts} onChange={(event) => { setSmsAlerts(event.target.checked); setFeedback(""); }} /><span className="profile-toggle__track" aria-hidden="true" /></label>
						</>
					)}
				</div>

				{submitError && <p className="profile-error" role="alert">{submitError}</p>}
				{feedback && <p className="profile-success" role="status">{feedback}</p>}
				<SubmitButton
					isSaving={isSaving}
					className="profile-save"
					disabled={
						(tab === "profile" && (isLoadingProfile || !!profileLoadError)) ||
						(tab === "notifications" && isLoadingPrefs)
					}
					savingText="Saving..."
				>
					{tab === "notifications"
						? "Save preferences"
						: tab === "security"
							? "Update password"
							: "Save changes"}
				</SubmitButton>
			</form>
		</section>
	);
}
