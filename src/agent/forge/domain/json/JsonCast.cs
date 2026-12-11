// Reads a JSON value as the kind the caller has already checked it is: a schema keyword the schema check accepted, or a
// field of a result that was validated first. A value of another kind, or JSON null, means that check was wrong, not that
// the input was bad, so it fails with InvalidOperationException instead of carrying null on.
static class JsonCast
{
    public static T As<T>(object? value) where T : class =>
        value as T ?? throw new InvalidOperationException($"the JSON value is not a {typeof(T).Name}");
}
