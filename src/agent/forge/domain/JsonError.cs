using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

class JsonError : Exception
{
    public JsonError(string message) : base(message) { }
}
