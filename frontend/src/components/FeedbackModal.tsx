import { useEffect, useState } from "react";
import { useLocation } from "react-router-dom";
import { ApiError } from "../api/client";
import { useMyFeedback, useSubmitFeedback } from "../api/hooks";
import type { FeedbackCategory } from "../api/types";
import { strings } from "../lib/strings";

const CATEGORIES: { value: FeedbackCategory; label: string }[] = [
  { value: "Bug", label: strings.feedbackCategoryBug },
  { value: "Suggestion", label: strings.feedbackCategorySuggestion },
  { value: "General", label: strings.feedbackCategoryGeneral }
];

const MAX_LENGTH = 2000;
const MIN_LENGTH = 5;

export function feedbackCategoryLabel(category: FeedbackCategory): string {
  switch (category) {
    case "Bug":
      return strings.feedbackCategoryBug;
    case "Suggestion":
      return strings.feedbackCategorySuggestion;
    case "General":
      return strings.feedbackCategoryGeneral;
  }
}

export function feedbackCategoryClasses(category: FeedbackCategory): string {
  switch (category) {
    case "Bug":
      return "border-bad/30 bg-bad/10 text-bad";
    case "Suggestion":
      return "border-accent/30 bg-accent/10 text-accent";
    case "General":
      return "border-line bg-panel-2 text-muted";
  }
}

export function formatFeedbackDate(iso: string): string {
  try {
    return new Intl.DateTimeFormat("hr-HR", {
      day: "2-digit",
      month: "2-digit",
      year: "numeric",
      hour: "2-digit",
      minute: "2-digit"
    }).format(new Date(iso));
  } catch {
    return iso;
  }
}

export function FeedbackModal({ open, onClose }: { open: boolean; onClose: () => void }) {
  const location = useLocation();
  const [category, setCategory] = useState<FeedbackCategory>("Suggestion");
  const [message, setMessage] = useState("");
  const [submittedNotice, setSubmittedNotice] = useState(false);
  const [showMine, setShowMine] = useState(false);

  const submit = useSubmitFeedback();
  const mine = useMyFeedback(open);

  useEffect(() => {
    if (!open) {
      return;
    }
    const handleKeyDown = (event: KeyboardEvent) => {
      if (event.key === "Escape") {
        onClose();
      }
    };
    window.addEventListener("keydown", handleKeyDown);
    return () => window.removeEventListener("keydown", handleKeyDown);
  }, [open, onClose]);

  useEffect(() => {
    if (!open) {
      setSubmittedNotice(false);
      submit.reset();
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open]);

  if (!open) {
    return null;
  }

  const trimmedLength = message.trim().length;
  const canSubmit = trimmedLength >= MIN_LENGTH && trimmedLength <= MAX_LENGTH && !submit.isPending;
  const errorMessage =
    submit.error instanceof ApiError
      ? submit.error.message
      : submit.isError
        ? strings.error
        : null;

  async function handleSubmit(event: React.FormEvent) {
    event.preventDefault();
    if (!canSubmit) {
      return;
    }
    setSubmittedNotice(false);
    try {
      await submit.mutateAsync({
        category,
        message: message.trim(),
        pagePath: location.pathname
      });
      setMessage("");
      setSubmittedNotice(true);
    } catch {
      // handled via submit.error
    }
  }

  return (
    <div
      className="fixed inset-0 z-50 flex items-center justify-center bg-black/55 p-4 backdrop-blur-xs"
      role="dialog"
      aria-modal="true"
      aria-labelledby="feedback-modal-title"
      onClick={(event) => {
        if (event.target === event.currentTarget) {
          onClose();
        }
      }}
    >
      <div className="max-h-[90vh] w-full max-w-lg overflow-y-auto rounded-2xl border border-line bg-panel p-6 shadow-2xl">
        <div className="flex items-start justify-between gap-4">
          <div>
            <h2 id="feedback-modal-title" className="text-xl font-semibold text-ink">
              {strings.feedbackTitle}
            </h2>
            <p className="mt-1 text-sm text-muted">{strings.feedbackSubtitle}</p>
          </div>
          <button
            type="button"
            onClick={onClose}
            aria-label={strings.feedbackClose}
            className="inline-flex size-9 shrink-0 items-center justify-center rounded-lg text-muted transition hover:bg-panel-2 hover:text-ink"
          >
            <svg viewBox="0 0 20 20" className="size-5" fill="none" aria-hidden="true">
              <path
                d="M5 5l10 10M15 5L5 15"
                stroke="currentColor"
                strokeWidth="1.8"
                strokeLinecap="round"
              />
            </svg>
          </button>
        </div>

        <form onSubmit={(event) => void handleSubmit(event)} className="mt-5 space-y-4">
          <div>
            <span className="text-xs font-semibold uppercase tracking-wide text-muted">
              Vrsta poruke
            </span>
            <div className="mt-2 flex flex-wrap gap-2">
              {CATEGORIES.map((item) => {
                const selected = category === item.value;
                return (
                  <button
                    key={item.value}
                    type="button"
                    onClick={() => setCategory(item.value)}
                    aria-pressed={selected}
                    className={`rounded-xl border px-3.5 py-2 text-sm font-medium transition ${
                      selected
                        ? "border-accent bg-accent/15 text-accent"
                        : "border-line bg-panel-2/60 text-ink hover:border-accent/50"
                    }`}
                  >
                    {item.label}
                  </button>
                );
              })}
            </div>
          </div>

          <div>
            <div className="flex items-center justify-between gap-2">
              <label htmlFor="feedback-message" className="text-sm font-medium text-ink">
                {strings.feedbackMessageLabel}
              </label>
              <span
                className={`text-xs ${
                  message.length > MAX_LENGTH ? "text-bad" : "text-muted"
                }`}
              >
                {message.length} / {MAX_LENGTH}
              </span>
            </div>
            <textarea
              id="feedback-message"
              value={message}
              onChange={(event) => {
                setMessage(event.target.value);
                if (submittedNotice) {
                  setSubmittedNotice(false);
                }
              }}
              rows={5}
              maxLength={MAX_LENGTH}
              placeholder={strings.feedbackMessagePlaceholder}
              className="mt-1.5 w-full resize-y rounded-xl border border-line bg-bg px-3.5 py-2.5 text-sm text-ink placeholder:text-muted/70 focus:border-accent focus:outline-none"
            />
            <p className="mt-1.5 text-xs text-muted">
              {strings.feedbackCurrentPage}:{" "}
              <code className="rounded bg-panel-2 px-1.5 py-0.5 text-[11px] text-ink">
                {location.pathname}
              </code>
            </p>
          </div>

          {errorMessage && (
            <p className="rounded-xl border border-bad/30 bg-bad/10 px-3.5 py-2.5 text-sm text-bad">
              {errorMessage}
            </p>
          )}

          {submittedNotice && (
            <p className="rounded-xl border border-good/30 bg-good/10 px-3.5 py-2.5 text-sm font-medium text-good">
              {strings.feedbackSuccess}
            </p>
          )}

          <div className="flex items-center justify-end gap-2 pt-1">
            <button
              type="button"
              onClick={onClose}
              className="min-h-10 rounded-xl border border-line px-4 py-2 text-sm font-medium text-ink transition hover:bg-panel-2"
            >
              {strings.feedbackClose}
            </button>
            <button
              type="submit"
              disabled={!canSubmit}
              className="min-h-10 rounded-xl bg-accent px-5 py-2 text-sm font-semibold text-on-accent transition hover:opacity-95 disabled:cursor-not-allowed disabled:opacity-45"
            >
              {submit.isPending ? strings.feedbackSending : strings.feedbackSubmit}
            </button>
          </div>
        </form>

        {mine.data && mine.data.length > 0 && (
          <div className="mt-5 border-t border-line pt-4">
            <button
              type="button"
              onClick={() => setShowMine((prev) => !prev)}
              className="flex w-full items-center justify-between text-left text-sm font-medium text-muted transition hover:text-ink"
            >
              <span>
                {strings.feedbackMineTitle} ({mine.data.length})
              </span>
              <span aria-hidden="true">{showMine ? "▴" : "▾"}</span>
            </button>
            {showMine && (
              <div className="mt-3 space-y-2.5">
                {mine.data.map((item) => (
                  <div
                    key={item.id}
                    className="rounded-xl border border-line bg-bg/60 p-3 text-sm"
                  >
                    <div className="flex flex-wrap items-center justify-between gap-2">
                      <span
                        className={`rounded-full border px-2 py-0.5 text-xs font-medium ${feedbackCategoryClasses(item.category)}`}
                      >
                        {feedbackCategoryLabel(item.category)}
                      </span>
                      <div className="flex items-center gap-2 text-xs">
                        <span
                          className={`rounded-full px-2 py-0.5 font-medium ${
                            item.isResolved
                              ? "bg-good/15 text-good"
                              : "bg-panel-2 text-muted"
                          }`}
                        >
                          {item.isResolved
                            ? strings.feedbackStatusResolved
                            : strings.feedbackStatusOpen}
                        </span>
                        <span className="text-muted">{formatFeedbackDate(item.createdAt)}</span>
                      </div>
                    </div>
                    <p className="mt-2 whitespace-pre-wrap break-words text-ink">
                      {item.message}
                    </p>
                  </div>
                ))}
              </div>
            )}
          </div>
        )}
      </div>
    </div>
  );
}
