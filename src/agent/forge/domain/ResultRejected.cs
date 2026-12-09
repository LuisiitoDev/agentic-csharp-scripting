using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

class ResultRejected : Exception
{
    public readonly List<string> Reasons;

    public ResultRejected(List<string> reasons) : base(string.Join("; ", reasons))
    {
        Reasons = reasons;
    }

    public ResultRejected(string reason) : this([reason]) { }
}
