namespace WinKero.Core.Services;

public sealed class MruService<T>(IEqualityComparer<T>? comparer = null) where T : notnull
{
    private readonly List<T> _items = [];
    private readonly IEqualityComparer<T> _comparer = comparer ?? EqualityComparer<T>.Default;
    public IReadOnlyList<T> Items => _items;

    public void Activate(T item)
    {
        var index = _items.FindIndex(existing => _comparer.Equals(existing, item));
        if (index >= 0) _items.RemoveAt(index);
        _items.Insert(0, item);
    }

    public bool Remove(T item)
    {
        var index = _items.FindIndex(existing => _comparer.Equals(existing, item));
        if (index < 0) return false;
        _items.RemoveAt(index);
        return true;
    }

    public void Clear() => _items.Clear();
}
