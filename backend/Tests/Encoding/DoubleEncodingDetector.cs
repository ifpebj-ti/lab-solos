using System.Runtime.CompilerServices;
using System.Text;

namespace Tests.EncodingRegression;

/// <summary>
/// Detecta texto UTF-8 que foi decodificado como Latin-1/Windows-1252 e codificado de novo
/// (por exemplo, "á" gravado como "Ã" + "¡"). Os literais suspeitos são montados com escapes
/// para que este arquivo continue limpo.
/// </summary>
public static class DoubleEncodingDetector
{
    // Caracteres que um byte de continuação UTF-8 (0x80–0xBF) vira ao ser lido como Windows-1252.
    private const string Windows1252Continuations =
        "\u20AC\u201A\u0192\u201E\u2026\u2020\u2021\u02C6\u2030\u0160\u2039\u0152\u017D" +
        "\u2018\u2019\u201C\u201D\u2022\u2013\u2014\u02DC\u2122\u0161\u203A\u0153\u017E\u0178";

    public static bool ContainsDoubleEncoding(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        for (var index = 0; index < text.Length - 1; index++)
        {
            // Bytes iniciais 0xC3 ("Ã") e 0xC2 ("Â") cobrem os acentos do português.
            if (text[index] is not ('\u00C3' or '\u00C2'))
            {
                continue;
            }

            var next = text[index + 1];
            if (next is >= '\u0080' and <= '\u00BF' || Windows1252Continuations.Contains(next))
            {
                return true;
            }
        }

        return false;
    }

    public static IReadOnlyList<string> FindInSources(string rootDirectory, string searchPattern)
    {
        var findings = new List<string>();
        var strictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
        foreach (var path in Directory.EnumerateFiles(rootDirectory, searchPattern, SearchOption.AllDirectories)
                     .Where(path => !IsBuildOutput(rootDirectory, path))
                     .Order(StringComparer.Ordinal))
        {
            var relativePath = Path.GetRelativePath(rootDirectory, path).Replace('\\', '/');
            string content;
            try
            {
                content = strictUtf8.GetString(File.ReadAllBytes(path));
            }
            catch (DecoderFallbackException)
            {
                findings.Add($"{relativePath}: arquivo não está em UTF-8 válido");
                continue;
            }

            var lines = content.Split('\n');
            for (var lineIndex = 0; lineIndex < lines.Length; lineIndex++)
            {
                if (ContainsDoubleEncoding(lines[lineIndex]))
                {
                    findings.Add($"{relativePath}:{lineIndex + 1}: {lines[lineIndex].Trim()}");
                }
            }
        }

        return findings;
    }

    /// <summary>
    /// Localiza o projeto de produção a partir do caminho deste arquivo-fonte, gravado pelo
    /// compilador, para não depender de onde o build grava as saídas (por exemplo,
    /// <c>--artifacts-path</c> fora do repositório).
    /// </summary>
    public static string LocateBackendProject(
        string projectDirectoryName,
        [CallerFilePath] string callerSourcePath = "")
    {
        var sourceDirectory = Path.GetDirectoryName(callerSourcePath);
        if (!string.IsNullOrEmpty(sourceDirectory))
        {
            for (var directory = new DirectoryInfo(sourceDirectory);
                 directory is not null;
                 directory = directory.Parent)
            {
                var candidate = Path.Combine(directory.FullName, projectDirectoryName);
                if (File.Exists(Path.Combine(candidate, $"{projectDirectoryName}.csproj")))
                {
                    return candidate;
                }
            }
        }

        throw new DirectoryNotFoundException(
            $"Projeto {projectDirectoryName} não encontrado acima de '{callerSourcePath}'.");
    }

    private static bool IsBuildOutput(string rootDirectory, string path)
    {
        var segments = Path.GetRelativePath(rootDirectory, path)
            .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return segments.Any(segment => segment is "bin" or "obj");
    }
}
