using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

sealed class ProcessResult
{
    public int ExitCode;
    public byte[] Stdout;
    public string Stderr;

    public string StdoutText => Encoding.UTF8.GetString(Stdout);
}
