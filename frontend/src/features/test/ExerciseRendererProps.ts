import type { AnswerView, QuestionView, SessionView } from "../../api/types";

export type QuestionRendererProps = {
  session: SessionView;
  question: QuestionView;
  feedback: AnswerView | null;
  submitting: boolean;
  submitError: string | null;
  onSubmitAnswer: (payload: { answerKey?: string; answer?: unknown }) => void;
  onContinue: () => void;
  continueRef: React.RefObject<HTMLButtonElement>;
  hotkeysDisabled: boolean;
};
