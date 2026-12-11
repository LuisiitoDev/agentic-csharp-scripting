using System.Numerics;
using System.Text.RegularExpressions;

sealed class Contract
{
    static readonly HashSet<string> Annotations = new HashSet<string>(StringComparer.Ordinal)
        { "$schema", "$id", "title", "description", "$comment" };
    static readonly HashSet<string> TypeNames = new HashSet<string>(StringComparer.Ordinal)
        { "object", "array", "string", "integer", "number", "boolean", "null" };
    static readonly (BigInteger Min, BigInteger Max) Int64Range = (long.MinValue, long.MaxValue);

    readonly JObject schema;

    // contract.py Contract.__init__: parse, check the subset, then the $id must be the expected one.
    public Contract(string schemaId, string schemaText)
    {
        schema = Json.Parse(schemaText) as JObject ?? throw new ContractSchemaError("#: a schema must be a JSON object.");
        CheckSupported(schema, "#");
        if (schema.Get("$id") as string != schemaId)
        {
            throw new ContractSchemaError($"The schema's $id must be '{schemaId}'.");
        }
    }

    // The list of ContractError; empty when the payload is valid. An unsupported contractVersion is the only reason
    // reported for such a payload: it is never judged under another version's rules.
    public List<ContractError> Validate(string text)
    {
        object? root;
        try
        {
            root = Json.Parse(text);
        }
        catch (JsonError)
        {
            return [new ContractError("", "invalid-json", "The payload is not valid JSON.")];
        }

        if (root is JObject rootObject && rootObject.Has("contractVersion"))
        {
            var version = rootObject["contractVersion"];
            if (!(version is string versionText && versionText == Contracts.SupportedVersion))
            {
                return
                [
                    new ContractError("/contractVersion", "unsupported-version",
                        $"Contract version {Json.Dumps(version)} is not supported. This reader supports {Contracts.SupportedVersion}."),
                ];
            }
        }

        List<ContractError> errors = [];
        Evaluate(schema, root, "", errors);
        // The same constraint can be reached through allOf and if/then; each distinct reason is reported once, in order.
        return errors.Distinct().ToList();
    }

    // ----------------------------------------------------------------------- the schema subset
    static void CheckSupported(object? schemaValue, string where)
    {
        if (!(schemaValue is JObject schemaObject))
        {
            throw new ContractSchemaError($"{where}: a schema must be a JSON object.");
        }
        foreach (var keyword in schemaObject.Keys)
        {
            if (Annotations.Contains(keyword)) continue;
            CheckKeyword(where, keyword, schemaObject[keyword]);
        }
    }

    static ContractSchemaError Unsupported(string where, string keyword, string requirement) =>
        new ContractSchemaError($"{where}: keyword '{keyword}' {requirement}.");

    static void CheckKeyword(string where, string keyword, object? value)
    {
        switch (keyword)
        {
            case "type":
                if (!(value is string typeName && TypeNames.Contains(typeName)))
                    throw Unsupported(where, keyword, "must be one JSON type name");
                break;
            case "const":
                break;
            case "enum":
                RequireArray(where, keyword, value);
                break;
            case "pattern":
                if (!(value is string pattern)) throw Unsupported(where, keyword, "must be a string");
                if (!IsValidRegex(pattern))
                    throw Unsupported(where, keyword, "is not a valid regular expression");
                break;
            case "minLength":
            case "minItems":
                if (!(value is JNumber count && count.IsInteger && count.Integer >= 0 && count.Integer <= int.MaxValue))
                    throw Unsupported(where, keyword, "must be a non-negative integer");
                break;
            case "minimum":
                if (!(value is JNumber)) throw Unsupported(where, keyword, "must be a number");
                break;
            case "required":
                RequireArray(where, keyword, value);
                if (JsonCast.As<List<object?>>(value).Any(item => !(item is string)))
                    throw Unsupported(where, keyword, "must list strings");
                break;
            case "properties":
                if (!(value is JObject properties)) throw Unsupported(where, keyword, "must be an object of subschemas");
                foreach (var name in properties.Keys)
                {
                    CheckSupported(properties[name], $"{where}/properties/{Escape(name)}");
                }
                break;
            case "additionalProperties":
                if (!(value is bool)) throw Unsupported(where, keyword, "must be true or false (subschemas are not supported)");
                break;
            case "items":
            case "if":
            case "then":
                CheckSupported(value, $"{where}/{keyword}");
                break;
            case "allOf":
                RequireArray(where, keyword, value);
                var subschemas = JsonCast.As<List<object?>>(value);
                for (int index = 0; index < subschemas.Count; index++)
                {
                    CheckSupported(subschemas[index], $"{where}/allOf/{index}");
                }
                break;
            default:
                throw new ContractSchemaError($"{where}: keyword '{keyword}' is not supported by the contract validator.");
        }
    }

    static bool IsValidRegex(string pattern)
    {
        try
        {
            PyCompat.Ecma(pattern);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    static void RequireArray(string where, string keyword, object? value)
    {
        if (!(value is List<object?>)) throw Unsupported(where, keyword, "must be an array");
    }

    // ----------------------------------------------------------------------- evaluating an instance
    static bool MatchesType(string typeName, object? value)
    {
        switch (typeName)
        {
            case "object": return value is JObject;
            case "array": return value is List<object?>;
            case "string": return value is string;
            case "boolean": return value is bool;
            case "null": return value is null;
            case "number": return value is JNumber;
            case "integer":
                return value is JNumber n && n.IsInteger && n.Integer >= Int64Range.Min && n.Integer <= Int64Range.Max;
            default: return false;
        }
    }

    // Same kind and same value. 1 and 1.0 differ; true and 1 differ.
    static bool JsonEquals(object? expected, object? actual)
    {
        if (expected is bool || actual is bool)
            return expected is bool e && actual is bool a && e == a;
        if (expected is null || actual is null)
            return expected is null && actual is null;
        if (expected is JNumber en)
            return actual is JNumber an && en.IsInteger == an.IsInteger
                && (en.IsInteger ? en.Integer == an.Integer : en.Real == an.Real);
        if (expected is string es)
            return actual is string ea && es == ea;
        if (expected is JObject eo)
        {
            if (!(actual is JObject ao) || eo.Count != ao.Count) return false;
            return eo.Items.All(pair => ao.Has(pair.Key) && JsonEquals(pair.Value, ao[pair.Key]));
        }
        if (expected is List<object?> el)
        {
            if (!(actual is List<object?> al) || el.Count != al.Count) return false;
            return el.Zip(al, JsonEquals).All(same => same);
        }
        return false;
    }

    static void Evaluate(JObject schemaObject, object? instance, string pointer, List<ContractError> errors)
    {
        var typeName = schemaObject.Get("type") as string;
        if (typeName is not null && !MatchesType(typeName, instance))
        {
            errors.Add(new ContractError(pointer, "type", $"Expected a {typeName}."));
            return;
        }
        if (schemaObject.Has("const") && !JsonEquals(schemaObject["const"], instance))
        {
            errors.Add(new ContractError(pointer, "const", $"Must be {Json.Dumps(schemaObject["const"])}."));
        }
        if (schemaObject.Has("enum"))
        {
            var options = JsonCast.As<List<object?>>(schemaObject["enum"]);
            if (!options.Any(option => JsonEquals(option, instance)))
            {
                errors.Add(new ContractError(pointer, "enum",
                    "Must be one of " + string.Join(", ", options.Select(option => Json.Dumps(option))) + "."));
            }
        }
        switch (instance)
        {
            case string text:
                EvaluateString(schemaObject, text, pointer, errors);
                break;
            case JNumber number:
                EvaluateNumber(schemaObject, number, pointer, errors);
                break;
            case List<object?> items:
                EvaluateArray(schemaObject, items, pointer, errors);
                break;
            case JObject obj:
                EvaluateObject(schemaObject, obj, pointer, errors);
                break;
        }
        if (schemaObject.Has("allOf"))
        {
            foreach (var sub in JsonCast.As<List<object?>>(schemaObject["allOf"]))
            {
                Evaluate(JsonCast.As<JObject>(sub), instance, pointer, errors);
            }
        }
        if (schemaObject.Has("if"))
        {
            List<ContractError> probe = [];
            Evaluate(JsonCast.As<JObject>(schemaObject["if"]), instance, pointer, probe);
            if (probe.Count == 0 && schemaObject.Has("then"))
            {
                Evaluate(JsonCast.As<JObject>(schemaObject["then"]), instance, pointer, errors);
            }
        }
    }

    static void EvaluateString(JObject schemaObject, string text, string pointer, List<ContractError> errors)
    {
        if (schemaObject.Has("pattern"))
        {
            var pattern = JsonCast.As<string>(schemaObject["pattern"]);
            if (!PyCompat.Ecma(pattern).IsMatch(text))
                errors.Add(new ContractError(pointer, "pattern", $"Must match {pattern}."));
        }
        if (schemaObject.Has("minLength"))
        {
            var minimum = JsonCast.As<JNumber>(schemaObject["minLength"]);
            if (PyCompat.CodePointLength(text) < minimum.Integer)
                errors.Add(new ContractError(pointer, "minLength",
                    $"Must not be shorter than {minimum.Integer} character(s)."));
        }
    }

    static void EvaluateNumber(JObject schemaObject, JNumber number, string pointer, List<ContractError> errors)
    {
        if (!schemaObject.Has("minimum")) return;
        var minimum = JsonCast.As<JNumber>(schemaObject["minimum"]);
        bool below = number.IsInteger && minimum.IsInteger
            ? number.Integer < minimum.Integer
            : AsDouble(number) < AsDouble(minimum);
        if (below)
            errors.Add(new ContractError(pointer, "minimum", $"Must be at least {PyText(minimum)}."));
    }

    static double AsDouble(JNumber number) => number.IsInteger ? (double)number.Integer : number.Real;

    static string PyText(JNumber number) => number.IsInteger ? number.Integer.ToString() : number.Raw;

    static void EvaluateArray(JObject schemaObject, List<object?> items, string pointer, List<ContractError> errors)
    {
        if (schemaObject.Has("minItems"))
        {
            var minimum = JsonCast.As<JNumber>(schemaObject["minItems"]);
            if (items.Count < minimum.Integer)
                errors.Add(new ContractError(pointer, "minItems", $"Must have at least {minimum.Integer} item(s)."));
        }
        if (schemaObject.Has("items"))
        {
            for (int index = 0; index < items.Count; index++)
            {
                Evaluate(JsonCast.As<JObject>(schemaObject["items"]), items[index], $"{pointer}/{index}", errors);
            }
        }
    }

    static void EvaluateObject(JObject schemaObject, JObject obj, string pointer, List<ContractError> errors)
    {
        foreach (var name in obj.Duplicates)
        {
            errors.Add(new ContractError(Child(pointer, name), "duplicate", $"The field '{name}' appears more than once."));
        }
        if (schemaObject.Has("required"))
        {
            foreach (string name in JsonCast.As<List<object?>>(schemaObject["required"]).Cast<string>())
            {
                if (!obj.Has(name))
                    errors.Add(new ContractError(pointer, "required", $"Missing the required field '{name}'."));
            }
        }
        var declared = schemaObject.Get("properties") as JObject;
        if (declared is not null)
        {
            foreach (var name in declared.Keys)
            {
                if (obj.Has(name)) Evaluate(JsonCast.As<JObject>(declared[name]), obj[name], Child(pointer, name), errors);
            }
        }
        if (schemaObject.Get("additionalProperties") is bool allowExtra && !allowExtra)
        {
            foreach (var name in obj.Keys)
            {
                if (declared is null || !declared.Has(name))
                    errors.Add(new ContractError(Child(pointer, name), "additionalProperties", $"Unexpected field '{name}'."));
            }
        }
    }

    static string Escape(string name) => name.Replace("~", "~0").Replace("/", "~1");

    static string Child(string pointer, string name) => $"{pointer}/{Escape(name)}";
}
