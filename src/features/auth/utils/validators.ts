export function validateEmail(value: string): string {
	if (!value.trim()) return "Email is required";
	if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(value))
		return "Enter a valid email address";
	return "";
}

export function validatePassword(value: string): string {
	if (!value) return "Password is required";
	if (value.length < 10) return "Password must be at least 10 characters";
	if (!/[A-Z]/.test(value)) return "Password must include an uppercase letter";
	if (!/[a-z]/.test(value)) return "Password must include a lowercase letter";
	if (!/[0-9]/.test(value)) return "Password must include a number";
	return "";
}

export function validateConfirm(password: string, confirm: string): string {
	if (!confirm) return "Please confirm your password";
	if (password !== confirm) return "Passwords do not match";
	return "";
}
