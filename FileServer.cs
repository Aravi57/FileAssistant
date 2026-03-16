using System;
using System.IO;
using System.Linq;
using System.Text;

public class FileService
{
    public string[] ListFiles(string folder)
    {
        if (!Directory.Exists(folder))
        {
            throw new DirectoryNotFoundException($"The directory '{folder}' does not exist.");
        }

        return Directory.GetFiles(folder).Select(f => Path.GetFileName(f)).ToArray();
    }

    public string[] ListDirectories(string folder)
    {
        if (!Directory.Exists(folder))
        {
            throw new DirectoryNotFoundException($"The directory '{folder}' does not exist.");
        }

        return Directory.GetDirectories(folder).Select(d => Path.GetFileName(d)).ToArray();
    }

    public string ReadFile(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"The file '{path}' does not exist.", path);
        }

        return File.ReadAllText(path, Encoding.UTF8);
    }

    public string WriteFile(string path, string content)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory) && !Directory.Exists(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(path, content ?? string.Empty, Encoding.UTF8);
        return $"Wrote {path}";
    }

    public string DeleteFile(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"The file '{path}' does not exist.", path);
        }

        File.Delete(path);
        return $"Deleted {path}";
    }
}
