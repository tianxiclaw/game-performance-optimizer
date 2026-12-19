using System.Text.RegularExpressions;

namespace GamePerfCenter.Tests;

/// <summary>源码级门禁共用的文件定位与文本扫描工具。</summary>
internal static class RepoScan
{
    internal static string? FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 10 && dir is not null; i++, dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "engine.ps1")) &&
                Directory.Exists(Path.Combine(dir.FullName, "src")))
                return dir.FullName;
        }
        return null;
    }

    internal static bool IsBuildPath(string path) =>
        path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") ||
        path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}");

    internal static bool ContainsChinese(string value) =>
        value.Any(c => c >= 0x4E00 && c <= 0x9FFF);

    // 去掉行尾注释，避免把中文注释误判成界面文案。
    internal static string StripLineComment(string line)
    {
        var inString = false;
        var escaped = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (inString)
            {
                if (escaped) { escaped = false; continue; }
                if (c == '\\') { escaped = true; continue; }
                if (c == '"') inString = false;
                continue;
            }
            if (c == '"') { inString = true; continue; }
            if (c == '/' && i + 1 < line.Length && line[i + 1] == '/') return line[..i];
        }
        return line;
    }

    internal static bool HasChineseLiteral(string code)
    {
        foreach (Match m in Regex.Matches(code, "\"((?:[^\"\\\\]|\\\\.)*)\""))
            if (ContainsChinese(m.Groups[1].Value)) return true;
        return false;
    }

    // 从开括号起按嵌套层级切分实参，逗号只在最外层生效。
    internal static List<string> ReadCallArguments(string text, int openParen)
    {
        var args = new List<string>();
        var depth = 0;
        var start = openParen + 1;
        var inString = false;
        var escaped = false;
        for (var i = openParen; i < text.Length; i++)
        {
            var c = text[i];
            if (inString)
            {
                if (escaped) { escaped = false; continue; }
                if (c == '\\') { escaped = true; continue; }
                if (c == '"') inString = false;
                continue;
            }
            switch (c)
            {
                case '"':
                    inString = true;
                    break;
                case '(' or '[' or '{':
                    depth++;
                    break;
                case ')' or ']' or '}':
                    depth--;
                    if (depth == 0)
                    {
                        args.Add(text[start..i]);
                        return args;
                    }
                    break;
                case ',' when depth == 1:
                    args.Add(text[start..i]);
                    start = i + 1;
                    break;
            }
        }
        return args;
    }

    internal static string? UnwrapLiteral(string arg, bool interpolated)
    {
        var quote = interpolated ? 1 : 0;
        if (arg.Length <= quote + 1 || arg[quote] != '"') return null;
        var end = arg.LastIndexOf('"');
        if (end <= quote) return null;
        return arg[(quote + 1)..end];
    }
}
