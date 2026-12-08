using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

interface IProcessRunner
{
    // Runs argv without a shell. `env` adds or overrides variables. Never throws for a non-zero exit code: the caller
    // decides.
    ProcessResult Run(IList<string> argv, string workingDirectory = null, IDictionary<string, string> env = null);
}
