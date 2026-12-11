import { useState } from "react";
import { Link } from "react-router-dom";
import {
  useAdminFeedback,
  useDeleteFeedback,
  useUpdateFeedbackStatus
} from "../../api/hooks";
import type { FeedbackCategory } from "../../api/types";
import {
  feedbackCategoryClasses,
  feedbackCategoryLabel,
  formatFeedbackDate
} from "../../components/FeedbackModal";
import { strings } from "../../lib/strings";
import { AdminLayout } from "./AdminLayout";

type StatusFilter = "open" | "resolved" | "all";

export function AdminFeedbackPage() {
  const [status, setStatus] = useState<StatusFilter>("open");
  const [category, setCategory] = useState<"" | FeedbackCategory>("");
  const [confirmDeleteId, setConfirmDeleteId] = useState<string | null>(null);

  const feedback = useAdminFeedback(category, status);
  const updateStatus = useUpdateFeedbackStatus();
  const deleteFeedback = useDeleteFeedback();

  const unresolvedCount = feedback.data?.unresolvedCount ?? 0;

  return (
    <AdminLayout>
      <div className="flex flex-wrap items-center justify-between gap-4">
        <div className="flex flex-wrap items-center gap-2">
          {(
            [
              { value: "open", label: strings.adminFeedbackFilterOpen, count: unresolvedCount },
              { value: "resolved", label: strings.adminFeedbackFilterResolved },
              { value: "all", label: strings.adminFeedbackFilterAll }
            ] as const
          ).map((tab) => {
            const active = status === tab.value;
            return (
              <button
                key={tab.value}
                type="button"
                onClick={() => setStatus(tab.value)}
                className={`inline-flex min-h-10 items-center gap-2 rounded-xl border px-3.5 py-2 text-sm font-semibold transition ${
                  active
                    ? "border-accent bg-accent/15 text-accent"
                    : "border-line bg-panel text-muted hover:text-ink"
                }`}
              >
                <span>{tab.label}</span>
                {"count" in tab && tab.count > 0 && (
                  <span className="rounded-full bg-accent px-2 py-0.5 text-xs font-bold text-on-accent">
                    {tab.count}
                  </span>
                )}
              </button>
            );
          })}
        </div>

        <select
          aria-label={strings.adminFeedbackAllCategories}
          value={category}
          onChange={(event) => setCategory(event.target.value as "" | FeedbackCategory)}
          className="min-h-10 rounded-xl border border-line bg-panel px-3 py-2 text-sm text-ink focus:border-accent focus:outline-none"
        >
          <option value="">{strings.adminFeedbackAllCategories}</option>
          <option value="Bug">{strings.feedbackCategoryBug}</option>
          <option value="Suggestion">{strings.feedbackCategorySuggestion}</option>
          <option value="General">{strings.feedbackCategoryGeneral}</option>
        </select>
      </div>

      {feedback.isLoading && <p className="mt-6 text-sm text-muted">{strings.loading}</p>}
      {feedback.isError && <p className="mt-6 text-sm text-bad">{strings.error}</p>}

      {feedback.data && feedback.data.items.length === 0 && (
        <div className="mt-6 rounded-2xl border border-line bg-panel p-8 text-center text-sm text-muted">
          {strings.adminFeedbackEmpty}
        </div>
      )}

      {feedback.data && feedback.data.items.length > 0 && (
        <div className="mt-6 space-y-4">
          {feedback.data.items.map((item) => {
            const isDeletingThis = confirmDeleteId === item.id;
            return (
              <article
                key={item.id}
                className="rounded-2xl border border-line bg-panel p-5"
              >
                <div className="flex flex-wrap items-start justify-between gap-3">
                  <div className="flex flex-wrap items-center gap-2">
                    <span
                      className={`rounded-full border px-2.5 py-0.5 text-xs font-semibold ${feedbackCategoryClasses(item.category)}`}
                    >
                      {feedbackCategoryLabel(item.category)}
                    </span>
                    <span
                      className={`rounded-full px-2.5 py-0.5 text-xs font-medium ${
                        item.isResolved
                          ? "bg-good/15 text-good"
                          : "bg-panel-2 text-muted"
                      }`}
                    >
                      {item.isResolved
                        ? strings.adminFeedbackFilterResolved
                        : strings.adminFeedbackFilterOpen}
                    </span>
                    <Link
                      to={`/admin/students/${item.userId}`}
                      className="text-sm font-semibold text-ink transition hover:text-accent"
                    >
                      {item.displayName}
                    </Link>
                    <span className="text-xs text-muted">{item.email}</span>
                    {item.cohortName && (
                      <span className="rounded-full border border-line bg-panel-2 px-2.5 py-0.5 text-xs text-muted">
                        {item.cohortName}
                      </span>
                    )}
                  </div>
                  <time className="text-xs text-muted" dateTime={item.createdAt}>
                    {formatFeedbackDate(item.createdAt)}
                  </time>
                </div>

                <p className="mt-3 whitespace-pre-wrap break-words text-sm leading-relaxed text-ink">
                  {item.message}
                </p>

                <div className="mt-4 flex flex-wrap items-center justify-between gap-3 border-t border-line/70 pt-3">
                  <div className="text-xs text-muted">
                    {item.pagePath ? (
                      <>
                        {strings.feedbackCurrentPage}:{" "}
                        <Link
                          to={item.pagePath}
                          className="rounded bg-panel-2 px-1.5 py-0.5 font-mono text-[11px] text-ink transition hover:text-accent"
                        >
                          {item.pagePath}
                        </Link>
                      </>
                    ) : (
                      <span>&nbsp;</span>
                    )}
                  </div>

                  <div className="flex flex-wrap items-center gap-2">
                    <button
                      type="button"
                      disabled={updateStatus.isPending}
                      onClick={() =>
                        updateStatus.mutate({ id: item.id, isResolved: !item.isResolved })
                      }
                      className={`min-h-9 rounded-lg border px-3 py-1.5 text-xs font-semibold transition disabled:opacity-50 ${
                        item.isResolved
                          ? "border-line bg-panel-2 text-ink hover:border-accent/50"
                          : "border-good/40 bg-good/10 text-good hover:bg-good/20"
                      }`}
                    >
                      {item.isResolved
                        ? strings.adminFeedbackReopen
                        : strings.adminFeedbackResolve}
                    </button>

                    {isDeletingThis ? (
                      <div className="flex items-center gap-1.5">
                        <span className="text-xs text-bad">
                          {strings.adminFeedbackDeleteConfirm}
                        </span>
                        <button
                          type="button"
                          disabled={deleteFeedback.isPending}
                          onClick={() => {
                            deleteFeedback.mutate(item.id, {
                              onSettled: () => setConfirmDeleteId(null)
                            });
                          }}
                          className="min-h-9 rounded-lg bg-bad px-3 py-1.5 text-xs font-semibold text-white transition hover:opacity-90 disabled:opacity-50"
                        >
                          {strings.adminFeedbackDelete}
                        </button>
                        <button
                          type="button"
                          onClick={() => setConfirmDeleteId(null)}
                          className="min-h-9 rounded-lg border border-line px-2.5 py-1.5 text-xs font-medium text-muted hover:text-ink"
                        >
                          Odustani
                        </button>
                      </div>
                    ) : (
                      <button
                        type="button"
                        onClick={() => setConfirmDeleteId(item.id)}
                        className="min-h-9 rounded-lg border border-line px-3 py-1.5 text-xs font-medium text-muted transition hover:border-bad/40 hover:text-bad"
                      >
                        {strings.adminFeedbackDelete}
                      </button>
                    )}
                  </div>
                </div>
              </article>
            );
          })}
        </div>
      )}
    </AdminLayout>
  );
}
