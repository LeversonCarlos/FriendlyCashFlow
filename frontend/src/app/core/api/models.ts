/** The contract of the REST API (`/api/v1`), as described by its OpenAPI document. Dates travel as `yyyy-MM-dd`. */

export type AccountType = 'general' | 'bank' | 'creditCard' | 'investment' | 'service';
export type EntryType = 'expense' | 'income';
export type RecurrenceType =
  'fixed' | 'weekly' | 'monthly' | 'bimonthly' | 'quarterly' | 'semiYearly' | 'yearly';
export type WorkspaceRole = 'none' | 'viewer' | 'editor' | 'owner';
export type SeriesScope = 'single' | 'future';
export type IsoDate = string;

export interface Workspace {
  id: string;
  name: string;
  role: WorkspaceRole;
  current: boolean;
  /** ISO 4217 code of the money the workspace is kept in: BRL, USD. */
  currency: string;
}

/** The currencies offered when choosing one. A workspace may be kept in another, set through the API. */
export const CURRENCIES = ['BRL', 'USD', 'EUR', 'GBP'] as const;

export interface Me {
  userId: string;
  name: string;
  email: string;
  actor: 'user' | 'apiToken';
  canWrite: boolean;
  workspace: Workspace;
  workspaces: Workspace[];
}

export interface SessionResponse {
  accessToken: string;
  expiresAt: string;
  user: Me;
}

export interface Account {
  id: number;
  text: string;
  type: AccountType;
  active: boolean;
  closingDay?: number | null;
  dueDay?: number | null;
  balance: number;
  pending: number;
  entryCount: number;
}

export interface AccountInput {
  text: string;
  type: AccountType;
  active: boolean;
  closingDay?: number | null;
  dueDay?: number | null;
}

export interface Category {
  id: number;
  text: string;
  type: EntryType;
  parentId?: number | null;
  hierarchyText: string;
  level: number;
  entryCount: number;
}

export interface CategoryInput {
  text: string;
  type: EntryType;
  parentId?: number | null;
}

export interface Entry {
  id: number;
  type: EntryType;
  text: string;
  /** The date the entry counts on: the pay date once paid, the due date until then. */
  date: IsoDate;
  dueDate: IsoDate;
  payDate?: IsoDate | null;
  value: number;
  signedValue: number;
  paid: boolean;
  overdue: boolean;
  accountId?: number | null;
  accountText?: string | null;
  /** False when the account was taken out of use: the entry is listed and counted nowhere. */
  accountActive?: boolean;
  categoryId?: number | null;
  categoryText?: string | null;
  recurrenceId?: number | null;
  recurrenceItem?: number | null;
  recurrenceTotal?: number | null;
  transferId?: string | null;
  balance?: number | null;
  paidBalance?: number | null;
}

export interface RecurrenceInput {
  type: RecurrenceType;
  /** Number of occurrences; 0 means "until I end it". */
  count: number;
  /** When true, the value is the total of the purchase and is split among the occurrences. */
  splitTotal: boolean;
}

export interface EntryInput {
  type: EntryType;
  text: string;
  value: number;
  dueDate: IsoDate;
  accountId: number;
  categoryId?: number | null;
  paid: boolean;
  payDate?: IsoDate | null;
  recurrence?: RecurrenceInput | null;
}

export interface MonthFlow {
  year: number;
  month: number;
  from: IsoDate;
  to: IsoDate;
  accountId?: number | null;
  openingBalance: number;
  openingPending: number;
  income: number;
  expense: number;
  pendingIncome: number;
  pendingExpense: number;
  closingBalance: number;
  projectedBalance: number;
  entries: Entry[];
}

export interface EntryFilter {
  text?: string;
  /** Whole descriptions to keep, as ticked in the list of the column. */
  texts?: string[];
  accountIds?: number[];
  categoryIds?: number[];
  type?: EntryType;
  paid?: boolean;
  from?: IsoDate;
  to?: IsoDate;
  minValue?: number;
  maxValue?: number;
  transfers?: boolean;
  uncategorized?: boolean;
}

export type EntrySort = '-date' | 'date' | 'value' | '-value' | 'text' | '-text';

/** Stands among the ids of categories for "entries without a category". */
export const NO_CATEGORY = 0;

export interface FacetCount {
  id: number;
  count: number;
}

export interface TextCount {
  text: string;
  count: number;
}

/** How the entries a search finds are spread over accounts, categories and descriptions. */
export interface EntryFacets {
  accounts: FacetCount[];
  /** Each category with its own entries, not those of its subcategories. */
  categories: FacetCount[];
  uncategorized: number;
  /** The descriptions with the most entries; a long history has more than the list holds. */
  texts: TextCount[];
  paid: number;
  pending: number;
}

/** How a line stands, as something to filter by. */
export type EntryState = 'all' | 'paid' | 'pending';

export interface EntrySearchResult {
  items: Entry[];
  page: number;
  pageSize: number;
  total: number;
  income: number;
  expense: number;
}

export interface BulkChanges {
  categoryId?: number | null;
  clearCategory?: boolean;
  accountId?: number | null;
  paid?: boolean | null;
  payDate?: IsoDate | null;
  dueDate?: IsoDate | null;
  shiftDays?: number | null;
  shiftMonths?: number | null;
  text?: string | null;
  findText?: string | null;
  replaceText?: string | null;
  valueFactor?: number | null;
}

export interface BulkResult {
  requested: number;
  affected: number;
  skipped: number;
  warnings: string[];
}

export interface Transfer {
  id: string;
  fromAccountId: number;
  fromAccountText: string;
  toAccountId: number;
  toAccountText: string;
  value: number;
  date: IsoDate;
  expenseEntryId: number;
  incomeEntryId: number;
}

export interface TransferInput {
  fromAccountId: number;
  toAccountId: number;
  value: number;
  date: IsoDate;
}

export interface PatternSuggestion {
  id: number;
  text: string;
  categoryId: number;
  categoryText?: string | null;
  count: number;
  /** The value its latest entries repeat; absent when they differ. */
  usualValue?: number | null;
  lastAccountId?: number | null;
}

export interface Recurrence {
  id: number;
  text: string;
  type: EntryType;
  categoryId?: number | null;
  categoryText?: string | null;
  accountId: number;
  accountText?: string | null;
  frequency: RecurrenceType;
  openEnded: boolean;
  value: number;
  monthlyValue: number;
  total: number;
  remaining: number;
  remainingValue: number;
  nextDueDate?: IsoDate | null;
  lastDueDate: IsoDate;
}

/** A page of the series that are over, and how many there are in all. */
export interface EndedRecurrences {
  total: number;
  items: Recurrence[];
}

/** A bill that came almost every month of the last year and is not a series without end. */
export interface FixedBillSuggestion {
  patternId: number;
  text: string;
  type: EntryType;
  categoryId?: number | null;
  categoryText?: string | null;
  accountId: number;
  accountText?: string | null;
  /** In how many of the last twelve months it came. */
  months: number;
  /** What its latest entry is worth: the value the next ones are scheduled with. */
  value: number;
  lastDueDate: IsoDate;
  recurrenceId?: number | null;
}

export interface BudgetLine {
  categoryId: number;
  categoryText: string;
  type: EntryType;
  level: number;
  budget: number;
  spent: number;
  remaining: number;
  ratio: number;
  average: number;
  source: string;
}

export interface Budget {
  year: number;
  month: number;
  budget: number;
  spent: number;
  remaining: number;
  ratio: number;
  lines: BudgetLine[];
  /** How many months the period has: every ceiling is a monthly one, counted once for each. */
  months: number;
}

export interface MonthTotals {
  year: number;
  month: number;
  income: number;
  expense: number;
  net: number;
}

/** An account on the home screen: what it has today and what it will have when the month ends. */
export interface DashboardAccount {
  id: number;
  text: string;
  type: AccountType;
  balance: number;
  forecast: number;
}

/** A category that went past its ceiling in the month. */
export interface BudgetOver {
  categoryId: number;
  text: string;
  budget: number;
  spent: number;
}

/** Today on one screen. */
export interface Dashboard {
  year: number;
  month: number;
  /** Everything of the month, settled or not; `pending*` is the part still open. */
  figures: { income: number; expense: number; pendingIncome: number; pendingExpense: number };
  /** What the active accounts hold today, and what they will hold at the end of the month. */
  balance: number;
  forecast: number;
  accounts: DashboardAccount[];
  /** Open entries that fell due before today, oldest first. */
  overdue: Entry[];
  /** Open entries that fall due from today through the next thirty days, soonest first. */
  upcoming: Entry[];
  /** The twelve months that end on this one. */
  history: MonthTotals[];
  /**
   * The balance of the active accounts day by day, from today through the next thirty days, if
   * everything open is settled on the day it is due. What is overdue weighs on the first day.
   */
  ahead: { date: IsoDate; balance: number }[];
  /** The ceilings of the month against what was spent; absent while no ceiling is set. */
  budget?: { budget: number; spent: number; ratio: number; over: BudgetOver[] } | null;
}

export interface CashflowReport {
  /** `accumulated` sums the results since the first month; `balance` adds what there was before it. */
  months: (MonthTotals & { accumulated: number; balance: number })[];
  income: number;
  expense: number;
  net: number;
  averageIncome: number;
  averageExpense: number;
  /** What every account held together before the first month of the report. */
  openingBalance: number;
  /** The first and the last month the averages count: from the first entry to the current month. */
  averageFrom: IsoDate;
  averageTo: IsoDate;
}

/** A budgeted category against the months of a period. */
export interface BudgetReportLine {
  categoryId: number;
  categoryText: string;
  level: number;
  budget: number;
  /** What was spent in each month of the report, subcategories included. */
  monthly: number[];
  average: number;
  monthsOver: number;
  excess: number;
  /** False for a ceiling inside another budgeted category: a detail of it, left out of the totals. */
  counted: boolean;
}

/** What was spent in an expense category that no ceiling covers; without `categoryId`, with no category. */
export interface BudgetUnplanned {
  categoryId?: number | null;
  categoryText: string;
  monthly: number[];
  total: number;
}

/** The ceilings against what was spent, month by month. Ceilings have no history: the current ones. */
export interface BudgetReport {
  months: { year: number; month: number }[];
  budget: number;
  monthly: number[];
  average: number;
  monthsOver: number;
  excess: number;
  lines: BudgetReportLine[];
  /** The expenses outside every ceiling, the largest first. */
  unplanned: BudgetUnplanned[];
}

/** What each line of the report by category is. */
export type CategoryReportLine = 'category' | 'description';

export interface CategoryReportItem {
  categoryId?: number | null;
  text: string;
  /** Of a description: the category most of it was recorded under. */
  categoryText?: string | null;
  hasChildren: boolean;
  total: number;
  share: number;
  cumulativeShare: number;
  /** Total in the period of the same length right before. */
  previous: number;
  monthlyAverage: number;
  monthly: number[];
}

export interface CategoryReport {
  type: EntryType;
  parentId?: number | null;
  parentText?: string | null;
  total: number;
  previousTotal: number;
  previousFrom: IsoDate;
  previousTo: IsoDate;
  /** How many descriptions the last item adds up; zero when all are listed. */
  folded: number;
  averageFrom: IsoDate;
  averageTo: IsoDate;
  months: { year: number; month: number }[];
  items: CategoryReportItem[];
}

export interface NetWorthReport {
  months: {
    year: number;
    month: number;
    balance: number;
    projected: number;
    byType: { type: AccountType; balance: number }[];
  }[];
  /** What the accounts held together right before the period. */
  opening: number;
  change: number;
  /** By type and then by name: what each account held right before the period and at its end. */
  accounts: {
    accountId: number;
    text: string;
    type: AccountType;
    opening: number;
    balance: number;
  }[];
}

/** What the investment accounts paid in each year. */
export interface YieldReport {
  accounts: { id: number; text: string }[];
  years: {
    year: number;
    months: number;
    yield: number;
    averageBalance: number;
    /** The yield over the average balance held. */
    rate?: number;
  }[];
}

export interface Commitments {
  months: {
    year: number;
    month: number;
    income: number;
    installments: number;
    fixed: number;
    oneOff: number;
    net: number;
  }[];
  income: number;
  expense: number;
  installmentsRemaining: number;
}

export interface ImportResult {
  dryRun: boolean;
  rows: number;
  entries: number;
  accounts: number;
  categories: number;
  patterns: number;
  recurrences: number;
  transfers: number;
  from?: IsoDate | null;
  to?: IsoDate | null;
  skipped: number;
  warnings: string[];
}

export interface Member {
  userId: string;
  name: string;
  email: string;
  role: WorkspaceRole;
  you: boolean;
}

export interface ApiToken {
  id: number;
  name: string;
  prefix: string;
  canWrite: boolean;
  ownerName: string;
  createdAt: string;
  expiresAt?: string | null;
  lastUsedAt?: string | null;
  active: boolean;
}

export interface ApiTokenCreated {
  token: ApiToken;
  secret: string;
}

export interface Paged<T> {
  items: T[];
  page: number;
  pageSize: number;
  total: number;
}
