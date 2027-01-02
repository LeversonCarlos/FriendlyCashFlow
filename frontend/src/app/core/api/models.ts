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
  currency: string;
}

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
  date: IsoDate;
  dueDate: IsoDate;
  payDate?: IsoDate | null;
  value: number;
  signedValue: number;
  paid: boolean;
  overdue: boolean;
  accountId?: number | null;
  accountText?: string | null;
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
  count: number;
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

export const NO_CATEGORY = 0;

export interface FacetCount {
  id: number;
  count: number;
}

export interface TextCount {
  text: string;
  count: number;
}

export interface EntryFacets {
  accounts: FacetCount[];
  categories: FacetCount[];
  uncategorized: number;
  texts: TextCount[];
  paid: number;
  pending: number;
}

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

export interface EndedRecurrences {
  total: number;
  items: Recurrence[];
}

export interface FixedBillSuggestion {
  patternId: number;
  text: string;
  type: EntryType;
  categoryId?: number | null;
  categoryText?: string | null;
  accountId: number;
  accountText?: string | null;
  months: number;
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
  months: number;
}

export interface MonthTotals {
  year: number;
  month: number;
  income: number;
  expense: number;
  net: number;
}

export interface DashboardAccount {
  id: number;
  text: string;
  type: AccountType;
  balance: number;
  forecast: number;
}

export interface BudgetOver {
  categoryId: number;
  text: string;
  budget: number;
  spent: number;
}

export interface Dashboard {
  year: number;
  month: number;
  figures: { income: number; expense: number; pendingIncome: number; pendingExpense: number };
  balance: number;
  forecast: number;
  accounts: DashboardAccount[];
  overdue: Entry[];
  upcoming: Entry[];
  history: MonthTotals[];
  ahead: { date: IsoDate; balance: number }[];
  budget?: { budget: number; spent: number; ratio: number; over: BudgetOver[] } | null;
}

export interface CashflowReport {
  months: (MonthTotals & { accumulated: number; balance: number })[];
  income: number;
  expense: number;
  net: number;
  averageIncome: number;
  averageExpense: number;
  openingBalance: number;
  averageFrom: IsoDate;
  averageTo: IsoDate;
}

export interface BudgetReportLine {
  categoryId: number;
  categoryText: string;
  level: number;
  budget: number;
  monthly: number[];
  average: number;
  monthsOver: number;
  excess: number;
  counted: boolean;
}

export interface BudgetUnplanned {
  categoryId?: number | null;
  categoryText: string;
  monthly: number[];
  total: number;
}

export interface BudgetReport {
  months: { year: number; month: number }[];
  budget: number;
  monthly: number[];
  average: number;
  monthsOver: number;
  excess: number;
  lines: BudgetReportLine[];
  unplanned: BudgetUnplanned[];
}

export type CategoryReportLine = 'category' | 'description';

export interface CategoryReportItem {
  categoryId?: number | null;
  text: string;
  categoryText?: string | null;
  hasChildren: boolean;
  total: number;
  share: number;
  cumulativeShare: number;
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
  opening: number;
  change: number;
  accounts: {
    accountId: number;
    text: string;
    type: AccountType;
    opening: number;
    balance: number;
  }[];
}

export interface YieldReport {
  accounts: { id: number; text: string }[];
  years: {
    year: number;
    months: number;
    yield: number;
    averageBalance: number;
    rate?: number;
  }[];
}

export interface Commitments {
  months: {
    year: number;
    month: number;
    income: number;
    expense: number;
    net: number;
  }[];
  income: number;
  expense: number;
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

export interface WorkspaceInvite {
  id: number;
  email: string;
  role: WorkspaceRole;
  token?: string | null;
  createdAt: string;
  expiresAt: string;
  expired: boolean;
}

export interface Invitation {
  workspace: string;
  invitedBy: string;
  role: WorkspaceRole;
  email: string;
  hasAccount: boolean;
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
