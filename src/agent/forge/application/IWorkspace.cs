using System.Collections.Generic;

// The file system, the environment and the standard streams.
interface IWorkspace
{
    bool FileExists(string path);
    long FileSize(string path);

    // open(path, encoding="utf-8").read(): strict UTF-8, universal newlines.
    string ReadText(string path);
    byte[] ReadBytes(string path);

    // The same reads, answering null when the file is missing or cannot be read (Python's OSError handled by the caller).
    string TryReadText(string path);
    byte[] TryReadBytes(string path);

    // open(path, "w", encoding="utf-8") and "a": UTF-8 without a byte order mark, text written as given.
    void WriteText(string path, string text);
    void WriteBytes(string path, byte[] bytes);
    void AppendText(string path, string text);

    void CreateDirectory(string path);
    void DeleteDirectory(string path);
    string CreateTemporaryDirectory();

    // A copy of the tree at `source` into `destination` (which must not exist). Entries named `excludedName` are left out
    // at every depth, symbolic links are recreated rather than followed, and permission bits are kept.
    void CopyTree(string source, string destination, string excludedName);

    string AbsolutePath(string path);
    IDictionary<string, string> EnvironmentVariables();
    string ReadStandardInput();
    void WriteOut(string text);
    void WriteError(string text);
}
