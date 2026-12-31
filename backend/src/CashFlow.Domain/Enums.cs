namespace CashFlow.Domain;

public enum RowStatus : short { Removed = -1, Temporary = 0, Active = 1 }

public enum AccountType : short { General = 0, Bank = 1, CreditCard = 2, Investment = 3, Service = 4 }

/// <summary>Values shared with version 6.</summary>
public enum EntryType : short { None = 0, Expense = 1, Income = 2 }

public enum RecurrenceType : short { Fixed = 0, Weekly = 1, Monthly = 2, Bimonthly = 3, Quarterly = 4, SemiYearly = 5, Yearly = 6 }

public enum WorkspaceRole : short { None = 0, Viewer = 1, Editor = 2, Owner = 3 }

public enum ActorType : short { User = 0, ApiToken = 1, System = 2 }
