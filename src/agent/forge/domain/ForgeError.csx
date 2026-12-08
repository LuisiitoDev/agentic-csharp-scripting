using System;

// The Python RuntimeError: a command failed, or the data it returned is not what the script expects.
class ForgeError : Exception
{
    public ForgeError(string message) : base(message) { }
}
