using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

// A JSON number. Python's int and float: an integer never equals a float here, as in json_equals in contract.py.
sealed class JNumber
{
    public bool IsInteger;
    public BigInteger Integer;  // valid when IsInteger
    public double Real;         // valid when !IsInteger
    public string Raw;          // the text as written
}
