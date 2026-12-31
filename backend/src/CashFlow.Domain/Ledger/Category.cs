using CashFlow.Domain.Common;

namespace CashFlow.Domain.Ledger;

public class Category : LegacyEntity, ITenantOwned
{
   public const int TextMaxLength = 100;
   public const string Separator = " / ";

   private Category() { }

   public long CategoryID { get; private set; }
   public string ResourceID { get; private set; } = default!;
   public string Text { get; private set; } = default!;
   public short Type { get; private set; }
   public long? ParentID { get; private set; }

   public string HierarchyText { get; private set; } = default!;

   public EntryType Kind => (EntryType)Type;
   public int Level => HierarchyText.Split(Separator).Length - 1;

   public static Category Create(string resourceId, EntryType type, string text, Category? parent)
   {
      if (type is not (EntryType.Expense or EntryType.Income))
         throw new DomainException("Tipo inválido: use expense ou income.") { Field = "type" };
      var category = new Category { ResourceID = resourceId, Type = (short)type };
      category.Place(text, parent);
      return category;
   }

   public void Place(string text, Category? parent)
   {
      var name = Require.Text(text, "text", TextMaxLength);
      if (name.Contains(Separator))
         throw new DomainException("O nome não pode conter \" / \", que separa os níveis.") { Field = "text" };
      if (parent is not null && parent.Type != Type)
         throw new DomainException("A categoria pai é de outro tipo.") { Field = "parentId" };
      if (parent is not null && CategoryID != 0 && parent.CategoryID == CategoryID)
         throw new DomainException("Uma categoria não pode ficar dentro dela mesma ou de uma subcategoria sua.") { Field = "parentId" };

      Text = name;
      ParentID = parent?.CategoryID;
      HierarchyText = parent is null ? name : parent.HierarchyText + Separator + name;
   }

   public void FollowParent(Category parent) => HierarchyText = parent.HierarchyText + Separator + Text;

   public void AttachTo(Category parent)
   {
      ParentID = parent.CategoryID;
      FollowParent(parent);
   }
}

public static class CategoryTree
{
   public static HashSet<long> WithDescendants(IEnumerable<Category> all, IEnumerable<long> roots)
   {
      var childrenOf = all.Where(x => x.ParentID.HasValue).ToLookup(x => x.ParentID!.Value, x => x.CategoryID);
      var result = new HashSet<long>();
      var pending = new Stack<long>(roots);
      while (pending.Count > 0)
      {
         var id = pending.Pop();
         if (!result.Add(id)) continue;
         foreach (var child in childrenOf[id]) pending.Push(child);
      }
      return result;
   }

   public static IEnumerable<long> Ancestors(IReadOnlyDictionary<long, Category> all, long categoryId)
   {
      var current = all.GetValueOrDefault(categoryId);
      for (var depth = 0; depth < 32 && current?.ParentID is { } parentId; depth++)
      {
         yield return parentId;
         current = all.GetValueOrDefault(parentId);
      }
   }

   public static Dictionary<long, long> RootOf(IReadOnlyDictionary<long, Category> all)
   {
      var result = new Dictionary<long, long>(all.Count);
      foreach (var category in all.Values)
      {
         var current = category;
         for (var depth = 0; depth < 32 && current.ParentID.HasValue && all.TryGetValue(current.ParentID.Value, out var parent); depth++)
            current = parent;
         result[category.CategoryID] = current.CategoryID;
      }
      return result;
   }
}
