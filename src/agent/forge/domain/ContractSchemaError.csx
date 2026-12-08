using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;

class ContractSchemaError : Exception
{
    public ContractSchemaError(string message) : base(message) { }
}
