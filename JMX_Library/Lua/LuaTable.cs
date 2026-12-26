namespace JmxVsro.Lua;

/// <summary>
/// A Lua table (Lua 5.1 <c>Table</c>): an array part for the keys 1..n and a hash part for the
/// rest. No metatables: the scripts run without the standard library, so nothing can set one.
/// </summary>
public sealed class LuaTable
{
    private LuaValue[] _array;
    private int _arrayCount;
    private Dictionary<LuaValue, LuaValue>? _hash;

    public LuaTable(int arrayCapacity = 0, int hashCapacity = 0)
    {
        _array = arrayCapacity > 0 ? new LuaValue[arrayCapacity] : [];
        if (hashCapacity > 0)
            _hash = new Dictionary<LuaValue, LuaValue>(hashCapacity);
    }

    /// <summary>
    /// A border of the table (the length operator <c>#</c>): the array part never ends in nil,
    /// and the next key is never in the hash part, so its count is one.
    /// </summary>
    public int Length => _arrayCount;

    /// <summary>The value of a key; nil when it is not in the table (<c>luaH_get</c>).</summary>
    public LuaValue this[LuaValue key]
    {
        get
        {
            if (TryArrayIndex(key, out int index))
                return index < _arrayCount ? _array[index] : GetHashed(key);
            return GetHashed(key);
        }
        set => Set(key, value);
    }

    public LuaValue this[int key]
    {
        get => key >= 1 && key <= _arrayCount ? _array[key - 1] : GetHashed(key);
        set => Set(key, value);
    }

    public LuaValue this[string key]
    {
        get => GetHashed(LuaValue.FromString(key));
        set => Set(LuaValue.FromString(key), value);
    }

    /// <summary>Every key / value pair: the array part in order, then the hash part.</summary>
    public IEnumerable<KeyValuePair<LuaValue, LuaValue>> Pairs()
    {
        for (int i = 0; i < _arrayCount; i++)
        {
            if (!_array[i].IsNil)
                yield return new(i + 1, _array[i]);
        }
        if (_hash is not null)
        {
            foreach (KeyValuePair<LuaValue, LuaValue> pair in _hash)
                yield return pair;
        }
    }

    /// <summary>
    /// Stores the value under the key (<c>luaH_set</c>); nil removes the key. The key must not be
    /// nil or NaN: the interpreter reports those as script errors before it gets here.
    /// </summary>
    public void Set(LuaValue key, LuaValue value)
    {
        if (TryArrayIndex(key, out int index))
        {
            if (index < _arrayCount)
            {
                _array[index] = value;
                if (value.IsNil && index == _arrayCount - 1)
                    TrimArray();
                return;
            }
            if (index == _arrayCount && !value.IsNil)
            {
                Append(value);
                _hash?.Remove(key);
                MigrateFromHash();
                return;
            }
        }

        if (key.IsNil || (key.IsNumber && double.IsNaN(key.Number)))
            throw new ArgumentException("A table key cannot be nil or NaN.", nameof(key));
        if (value.IsNil)
        {
            _hash?.Remove(key);
            return;
        }
        (_hash ??= new Dictionary<LuaValue, LuaValue>())[key] = value;
    }

    private LuaValue GetHashed(LuaValue key)
    {
        if (_hash is not null && _hash.TryGetValue(key, out LuaValue value))
            return value;
        return LuaValue.Nil;
    }

    private static bool TryArrayIndex(LuaValue key, out int index)
    {
        if (key.IsNumber)
        {
            double number = key.Number;
            if (number >= 1 && number <= int.MaxValue && number == Math.Floor(number))
            {
                index = (int)number - 1;
                return true;
            }
        }
        index = -1;
        return false;
    }

    private void Append(LuaValue value)
    {
        if (_arrayCount == _array.Length)
            Array.Resize(ref _array, Math.Max(4, _array.Length * 2));
        _array[_arrayCount++] = value;
    }

    // The keys that follow the array part move into it, so the length stays a border.
    private void MigrateFromHash()
    {
        if (_hash is null || _hash.Count == 0)
            return;
        LuaValue next = _arrayCount + 1;
        while (_hash.Remove(next, out LuaValue value))
        {
            Append(value);
            next = _arrayCount + 1;
        }
    }

    private void TrimArray()
    {
        while (_arrayCount > 0 && _array[_arrayCount - 1].IsNil)
            _arrayCount--;
    }
}
