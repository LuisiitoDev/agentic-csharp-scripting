using System;

// The Python KeyError of os.environ[NAME]: str(e) is the quoted name.
class MissingVariable : Exception
{
    public MissingVariable(string name) : base($"'{name}'") { }
}
