import { Link } from "react-router-dom";

export default function SessionExpiredPage() {
	return <main className="utility-page"><section className="utility-page__content">
		<span className="utility-page__code">Session expired</span>
		<h1>Please sign in again</h1>
		<p>Your session ended after the configured period of inactivity.</p>
		<Link className="utility-page__button" to="/login">Return to login</Link>
	</section></main>;
}
