// The Python RuntimeError: a command failed, or the data it returned is not what the script expects.
class ForgeError(string message) : Exception(message);

// The Python KeyError of os.environ[NAME]: str(e) is the quoted name.
class MissingVariable(string name) : Exception($"'{name}'");

// The Python Refused of deliver.py: a condition under which nothing may be published.
class Refused(string message) : Exception(message);

class JsonError(string message) : Exception(message);

class ContractSchemaError(string message) : Exception(message);

class ResultRejected : Exception
{
    public readonly List<string> Reasons;

    public ResultRejected(List<string> reasons) : base(string.Join("; ", reasons))
    {
        Reasons = reasons;
    }

    public ResultRejected(string reason) : this([reason]) { }
}
