using System;

// The Python Refused of deliver.py: a condition under which nothing may be published.
class Refused : Exception
{
    public Refused(string message) : base(message) { }
}
