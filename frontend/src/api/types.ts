export type LevelStatus = "Locked" | "Unlocked" | "InProgress" | "Completed";

export type ExerciseType =
  | "EqFrequency"
  | "EqFrequencyAndDirection"
  | "CompressionChoice"
  | "EqBoostFrequency"
  | "EqCutFrequency"
  | "StereoPan"
  | "GainDifference"
  | "EqMatch"
  | "DelayTimeChoice"
  | "CompressionMatch"
  | "RoughMixMemory"
  | "AdaptiveEq";

export type StemAudioView = {
  role: string;
  label: string;
  url: string;
};

export type MeResponse = {
  id: string;
  email: string;
  displayName: string;
  role: "Student" | "Admin";
  cohort: { id: string; name: string } | null;
  showOnLeaderboard?: boolean;
};

export type AdaptiveEqLeaderboardEntry = {
  rank: number;
  displayName: string;
  thresholdDb: number;
  thresholdStatus: "converged" | "floor" | "ceiling";
  correctAnswers: number;
  questionCount: number;
  completedAt: string;
  isCurrentUser: boolean;
};

export type AdaptiveEqCurrentUserStanding = {
  rank: number | null;
  thresholdDb: number;
  thresholdStatus: "converged" | "floor" | "ceiling";
  correctAnswers: number;
  questionCount: number;
  isInTop5: boolean;
  isHiddenByOptOut: boolean;
};

export type AdaptiveEqCategoryLeaderboard = {
  segmentKey: string;
  title: string;
  totalRankedStudents: number;
  topEntries: AdaptiveEqLeaderboardEntry[];
  currentUser: AdaptiveEqCurrentUserStanding | null;
};

export type AdaptiveEqLeaderboardResponse = {
  cohortName: string | null;
  currentUserOptedIn: boolean;
  categories: AdaptiveEqCategoryLeaderboard[];
};

export type ModulePrerequisiteStatus = {
  label: string;
  isMet: boolean;
};

export type ModuleListItem = {
  slug: string;
  name: string;
  description: string;
  isAvailable: boolean;
  unavailableReason: string | null;
  sourceCount: number;
  levelCount: number;
  completedLevelCount: number;
  totalLevelCount: number;
  prerequisites?: ModulePrerequisiteStatus[] | null;
};

export type SourceListItem = {
  slug: string;
  name: string;
  completedLevelCount: number;
  levelCount: number;
  hasPracticeMode: boolean;
  isAvailable: boolean;
  unavailableReason: string | null;
};

export type TreeLevel = {
  levelId: string;
  levelNumber: number;
  title: string;
  status: LevelStatus;
  bestScore: number;
  bestScorePercentage: number;
  questionCount: number;
  passThreshold: number;
  attemptCount: number;
  firstPassedAt: string | null;
  requiredLevelIds: string[];
  bestThresholdDb?: number | null;
  bestThresholdStatus?: "converged" | "floor" | "ceiling" | null;
};

export type TreeSegment = {
  key: string;
  name: string;
  levels: TreeLevel[];
};

export type TreeResponse = {
  module: { slug: string; name: string };
  source: { slug: string; name: string };
  segments: TreeSegment[];
};

export type AnswerOption = {
  key: string;
  label: string;
};

export type QuestionView = {
  questionIndex: number;
  questionCount: number;
  prompt: string;
  answerOptions: AnswerOption[];
  audio: { url: string; loop: boolean };
  eq: { frequencyHz: number; gainDb: number; q: number } | null;
  exerciseType?: ExerciseType;
  dryAudio?: { url: string; loop: boolean } | null;
  stemAudios?: StemAudioView[] | null;
  referenceLocked?: boolean;
  promptPayload?: Record<string, unknown> | null;
  clientDsp?: Record<string, unknown> | null;
};

export type AdaptiveEqTrialResult = {
  questionIndex: number;
  frequencyHz: number;
  gainDb: number;
  isCorrect: boolean;
  isReversal: boolean;
};

export type AdaptiveEqSummary = {
  direction: "boost" | "cut" | "combined";
  reliableThresholdDb: number | null;
  thresholdStatus: "converged" | "floor" | "ceiling";
  lowestCorrectDb: number | null;
  minGainReachedDb: number;
  finalGainDb: number;
  reversalCount: number;
  trials: AdaptiveEqTrialResult[];
};

export type SessionResultView = {
  correctAnswers: number;
  questionCount: number;
  scorePercentage: number;
  passed: boolean;
  isFirstPass: boolean;
  newlyUnlockedLevels: {
    levelId: string;
    segmentKey: string;
    levelNumber: number;
    title: string;
    sourceSlug: string;
    sourceName: string;
  }[];
  adaptiveEq?: AdaptiveEqSummary | null;
  newlyUnlockedModules?: {
    slug: string;
    name: string;
  }[] | null;
};

export type SessionView = {
  sessionId: string;
  module: { slug: string; name: string };
  source: { slug: string; name: string };
  level: {
    levelId: string;
    segmentKey: string;
    levelNumber: number;
    title: string;
    exerciseType?: ExerciseType;
  };
  questionCount: number;
  passThreshold: number;
  answeredCount: number;
  correctSoFar: number;
  currentQuestion: QuestionView | null;
  result: SessionResultView | null;
  frequenciesHz: number[] | null;
};

export type AnswerView = {
  isCorrect: boolean;
  correctAnswerKey: string;
  answeredCount: number;
  correctSoFar: number;
  nextQuestion: QuestionView | null;
  result: SessionResultView | null;
  evaluation?: Record<string, unknown> | null;
  correctTarget?: Record<string, unknown> | null;
};

export type IntroQuiz = {
  key: "a1" | "a2" | "b" | string;
  levelId: string;
  title: string;
  status: LevelStatus;
  frequenciesHz: number[];
};

export type IntroResponse = {
  module: { slug: string; name: string };
  source: { slug: string; name: string };
  audio: { assetId: string; url: string; durationMs: number; mimeType: string };
  q: number;
  quizzes: IntroQuiz[];
  boost1Status: LevelStatus;
  boost2Status: LevelStatus;
};

export type PracticeResponse = {
  module: { slug: string; name: string };
  source: { slug: string; name: string };
  mode: "eqBand" | "compressionVariants" | "none";
  audio: { assetId: string; url: string; durationMs: number; mimeType: string } | null;
  frequenciesHz: number[] | null;
  gainsDb: number[] | null;
  q: number | null;
  variants: { variantSlug: string; label: string; url: string; durationMs: number; mimeType: string }[] | null;
};

export type LevelBriefing = {
  exerciseType: ExerciseType;
  questionCount: number;
  passThreshold: number;
  summary: string;
};

export type PreviewResponse = {
  module: { slug: string; name: string };
  source: { slug: string; name: string };
  level: { levelId: string; segmentKey: string; levelNumber: number; title: string };
  mode: "eqBand" | "compressionVariants" | "briefing";
  audio: { assetId: string; url: string; durationMs: number; mimeType: string } | null;
  frequenciesHz: number[] | null;
  gainsDb: number[] | null;
  q: number | null;
  variants: { variantSlug: string; label: string; url: string; durationMs: number; mimeType: string }[] | null;
  briefing?: LevelBriefing | null;
};

export type ProblemDetails = {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
};

export type AdminCohortOverride = {
  cohortId: string;
  cohortName: string;
  isEnabled: boolean;
};

export type AdminModuleItem = {
  slug: string;
  name: string;
  isEnabledGlobally: boolean;
  cohortOverrides: AdminCohortOverride[];
};

export type UpdateModuleResponse = {
  slug: string;
  isEnabledGlobally: boolean;
  affectedStudentCount: number;
};

export type AdminCohortItem = {
  id: string;
  name: string;
  isActive: boolean;
  studentCount: number;
  guidedProgressionEnabled: boolean;
};

export type CourseScoreCriterion = {
  key: string;
  group: string;
  title: string;
  description: string;
  earnedPoints: number;
  maxPoints: number;
  isCompleted: boolean;
  progressHint?: string | null;
};

export type CourseScoreSummary = {
  earnedPoints: number;
  maxPoints: number;
  criteria: CourseScoreCriterion[];
};

export type AdminStudentItem = {
  userId: string;
  email: string;
  displayName: string;
  cohortId: string | null;
  cohortName: string | null;
  lastLoginAt: string | null;
  completedLevelCount: number;
  totalLevelCount: number;
  earnedPoints: number;
  maxPoints: number;
  totalCompletedAttempts?: number;
};

export type StudentListResponse = {
  page: number;
  pageSize: number;
  totalCount: number;
  students: AdminStudentItem[];
};

export type AdminStudentRef = {
  userId: string;
  email: string;
  displayName: string;
  cohortId: string | null;
  cohortName: string | null;
};

export type StudentSourceProgress = {
  slug: string;
  name: string;
  segments: TreeSegment[];
};

export type StudentModuleProgress = {
  slug: string;
  name: string;
  sources: StudentSourceProgress[];
};

export type StudentProgressResponse = {
  student: AdminStudentRef;
  modules: StudentModuleProgress[];
  score?: CourseScoreSummary | null;
  totalCompletedAttempts?: number;
};

export type FeedbackCategory = "Bug" | "Suggestion" | "General";

export type StudentFeedbackItem = {
  id: string;
  category: FeedbackCategory;
  message: string;
  pagePath: string | null;
  isResolved: boolean;
  createdAt: string;
  resolvedAt: string | null;
};

export type AdminFeedbackItem = {
  id: string;
  userId: string;
  displayName: string;
  email: string;
  cohortName: string | null;
  category: FeedbackCategory;
  message: string;
  pagePath: string | null;
  isResolved: boolean;
  createdAt: string;
  resolvedAt: string | null;
};

export type AdminFeedbackListResponse = {
  unresolvedCount: number;
  items: AdminFeedbackItem[];
};
