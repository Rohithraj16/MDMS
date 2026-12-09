import type { ReactNode } from "react";
import HeroPanel from "./HeroPanel";
import Logo from "./Logo";
export default function AuthLayout({children}:{children:ReactNode}){return <main className="auth-page auth-page--split"><HeroPanel/><section className="auth-panel"><div className="auth-mobile-brand"><Logo/></div>{children}</section></main>}
