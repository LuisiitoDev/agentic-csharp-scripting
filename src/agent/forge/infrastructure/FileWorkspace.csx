// Infrastructure: the file system, the environment and the standard streams, behind IWorkspace.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

sealed class FileWorkspace : IWorkspace
{
    // Python's "utf-8" codec: strict on reading (an invalid byte is an error), and no byte order mark on writing.
    static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
    static readonly UTF8Encoding Utf8WithoutBom = new UTF8Encoding(false, false);

    public bool FileExists(string path) => File.Exists(path);

    public long FileSize(string path) => new FileInfo(path).Length;

    public string ReadText(string path) => PyCompat.UniversalNewlines(StrictUtf8.GetString(File.ReadAllBytes(path)));

    public byte[] ReadBytes(string path) => File.ReadAllBytes(path);

    public string TryReadText(string path)
    {
        try
        {
            return ReadText(path);
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            return null;
        }
    }

    public byte[] TryReadBytes(string path)
    {
        try
        {
            return ReadBytes(path);
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void WriteText(string path, string text) => File.WriteAllBytes(path, Utf8WithoutBom.GetBytes(text));

    public void WriteBytes(string path, byte[] bytes) => File.WriteAllBytes(path, bytes);

    public void AppendText(string path, string text) => File.AppendAllText(path, text, Utf8WithoutBom);

    public void CreateDirectory(string path) => Directory.CreateDirectory(path);

    public void DeleteDirectory(string path)
    {
        if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
    }

    public string CreateTemporaryDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "forge-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    // Links are recreated, never followed; entries named excludedName are skipped at every depth; the permission bits of
    // files and directories are copied.
    public void CopyTree(string source, string destination, string excludedName) =>
        CopyDirectory(source, destination, excludedName);

    static void CopyDirectory(string source, string destination, string excludedName)
    {
        Directory.CreateDirectory(destination);
        foreach (var entry in Directory.EnumerateFileSystemEntries(source))
        {
            var name = Path.GetFileName(entry);
            if (name == excludedName) continue;
            var copy = Path.Combine(destination, name);
            var linkTarget = new FileInfo(entry).LinkTarget;
            if (linkTarget != null)
            {
                File.CreateSymbolicLink(copy, linkTarget);
            }
            else if (Directory.Exists(entry))
            {
                CopyDirectory(entry, copy, excludedName);
            }
            else
            {
                File.Copy(entry, copy);
                CopyMode(entry, copy);
            }
        }
        CopyMode(source, destination);
    }

    static void CopyMode(string from, string to)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(to, File.GetUnixFileMode(from));
        }
    }

    public string AbsolutePath(string path) => Path.GetFullPath(path);

    public IDictionary<string, string> EnvironmentVariables()
    {
        var variables = new Dictionary<string, string>();
        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            variables[(string)entry.Key] = entry.Value?.ToString() ?? "";
        }
        return variables;
    }

    public string ReadStandardInput() => Console.In.ReadToEnd();

    public void WriteOut(string text) => Console.Out.Write(text);

    public void WriteError(string text) => Console.Error.Write(text);
}
