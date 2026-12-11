import type { ReactNode } from "react";
import { NavLink } from "react-router-dom";
import { useAdminFeedback } from "../../api/hooks";
import { Shell } from "../../components/Shell";
import { strings } from "../../lib/strings";

const links = [
  { to: "/admin/modules", label: strings.adminModules },
  { to: "/admin/cohorts", label: strings.adminCohorts },
  { to: "/admin/students", label: strings.adminStudents },
  { to: "/admin/feedback", label: strings.adminFeedback }
];

export function AdminLayout({ children }: { children: ReactNode }) {
  const openFeedback = useAdminFeedback("", "open");
  const unresolvedCount = openFeedback.data?.unresolvedCount ?? 0;

  return (
    <Shell>
      <div className="mx-auto max-w-6xl">
        <h1 className="text-3xl font-semibold tracking-tight">{strings.admin}</h1>
        <nav className="mt-6 flex flex-wrap gap-2 border-b border-line pb-px">
          {links.map((link) => (
            <NavLink
              key={link.to}
              to={link.to}
              className={({ isActive }) =>
                `inline-flex items-center gap-2 rounded-t-xl px-4 py-2.5 text-sm font-semibold transition ${
                  isActive
                    ? "border border-b-bg border-line bg-panel text-ink"
                    : "text-muted hover:text-ink"
                }`
              }
            >
              <span>{link.label}</span>
              {link.to === "/admin/feedback" && unresolvedCount > 0 && (
                <span className="rounded-full bg-accent px-2 py-0.5 text-xs font-bold text-on-accent">
                  {unresolvedCount}
                </span>
              )}
            </NavLink>
          ))}
        </nav>
        <div className="mt-8">{children}</div>
      </div>
    </Shell>
  );
}
