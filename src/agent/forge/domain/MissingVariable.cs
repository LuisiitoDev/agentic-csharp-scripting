// The Python KeyError of os.environ[NAME]: str(e) is the quoted name.
class MissingVariable(string name) : Exception($"'{name}'");
