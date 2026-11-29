using Application.Manager.Api.Accounts;

namespace Application.Manager.Api.Tests;

/// <summary>A catalogue in memory that can be changed, empty to begin with. Tests use it where the real one would need a database.</summary>
public sealed class MemoryCosmeticCatalog(IWalletStore? wallets = null) : ICosmeticCatalog
{
    private readonly List<CosmeticItem> _items = [];

    public bool IsWritable => true;

    public IReadOnlyList<CosmeticItem> All() => _items.ToList();

    public CosmeticChange Save(CosmeticItem item)
    {
        var at = _items.FindIndex(existing => existing.Id == item.Id);
        if (at < 0) _items.Add(item);
        else _items[at] = item;
        return CosmeticChange.Saved;
    }

    public CosmeticChange Delete(string id)
    {
        if (wallets?.IsOwned(id) == true) return CosmeticChange.InUse;
        return _items.RemoveAll(item => item.Id == id) > 0 ? CosmeticChange.Deleted : CosmeticChange.NotFound;
    }
}
