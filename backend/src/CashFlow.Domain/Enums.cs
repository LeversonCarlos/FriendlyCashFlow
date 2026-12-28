namespace CashFlow.Domain;

/// <summary>Row lifecycle used by every legacy (v6) table. Soft-deleted rows carry <see cref="Removed"/>.</summary>
public enum RowStatus : short { Removed = -1, Temporary = 0, Active = 1 }

public enum AccountType : short { General = 0, Bank = 1, CreditCard = 2, Investment = 3, Service = 4 }

/// <summary>Entry / category nature. Values are persisted and shared with the legacy application.</summary>
public enum EntryType : short { None = 0, Expense = 1, Income = 2 }

public enum RecurrenceType : short { Fixed = 0, Weekly = 1, Monthly = 2, Bimonthly = 3, Quarterly = 4, SemiYearly = 5, Yearly = 6 }

/// <summary>Role of a user inside a workspace (tenant). Ordered: a higher role includes the lower ones.</summary>
public enum WorkspaceRole : short { None = 0, Viewer = 1, Editor = 2, Owner = 3 }

public enum ActorType : short { User = 0, ApiToken = 1, System = 2 }
