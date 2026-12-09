using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

// A JSON object in document order. Like Python's dict, the last value of a repeated name wins and the first position is
// kept; every repeated name is also recorded in Duplicates, so a reader can refuse it.
sealed class JObject
{
    public readonly List<string> Keys = new List<string>();
    public readonly List<string> Duplicates = new List<string>();
    readonly Dictionary<string, object> values = new Dictionary<string, object>(StringComparer.Ordinal);

    public int Count => Keys.Count;
    public bool Has(string name) => values.ContainsKey(name);
    public object Get(string name) => values.TryGetValue(name, out var value) ? value : null;
    public object this[string name] => values[name];

    // From the parser: a repeated name is recorded.
    public void Add(string name, object value)
    {
        if (values.ContainsKey(name)) Duplicates.Add(name);
        else Keys.Add(name);
        values[name] = value;
    }

    // From the engine: assignment, as a Python dict does it. Never records a duplicate.
    public void Set(string name, object value)
    {
        if (!values.ContainsKey(name)) Keys.Add(name);
        values[name] = value;
    }

    public IEnumerable<KeyValuePair<string, object>> Items =>
        Keys.Select(key => new KeyValuePair<string, object>(key, values[key]));

    public JObject Copy()
    {
        var copy = new JObject();
        foreach (var pair in Items) copy.Set(pair.Key, pair.Value);
        return copy;
    }
}
