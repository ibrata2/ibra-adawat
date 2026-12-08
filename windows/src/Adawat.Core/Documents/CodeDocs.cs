using System.Net;
using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace Adawat.Core.Documents;

/// <summary>
/// Source code files (Google Apps Script .gs, JavaScript, Python, C#…) as readable documents: a title, line numbers,
/// colours for comments, strings, keywords and numbers, the indentation kept, and Arabic comments shown right.
/// Used for PDF, Word and HTML; the other document formats get the code as plain text.
/// </summary>
public static class CodeDocs
{
    public static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        "gs", "js", "mjs", "cjs", "ts", "tsx", "jsx", "py", "cs", "java", "kt", "kts", "swift", "go", "rs", "c", "h", "cpp", "hpp", "cc",
        "php", "rb", "lua", "dart", "vb", "css", "scss", "less", "json", "xml", "yaml", "yml", "toml", "ini", "cfg", "conf", "sql",
        "sh", "bash", "ps1", "bat", "cmd", "gradle", "r", "m", "pl", "log", "env", "vue", "svelte", "csv",
    };

    public static bool IsCode(string path) => Extensions.Contains(FileKinds.Ext(path)) && FileKinds.Ext(path) != "csv";

    private enum Token { Plain, Comment, String, Keyword, Number }

    private static readonly HashSet<string> Keywords = new(StringComparer.Ordinal)
    {
        // JavaScript / Apps Script / TypeScript / C-family
        "var", "let", "const", "function", "return", "if", "else", "for", "while", "do", "switch", "case", "default", "break", "continue",
        "new", "delete", "typeof", "instanceof", "in", "of", "try", "catch", "finally", "throw", "class", "extends", "super", "this",
        "null", "undefined", "true", "false", "import", "export", "from", "async", "await", "yield", "static", "public", "private",
        "protected", "void", "int", "long", "double", "float", "bool", "boolean", "string", "char", "byte", "using", "namespace",
        "interface", "enum", "struct", "readonly", "override", "virtual", "abstract", "sealed", "package", "fun", "val", "func",
        // Python, Ruby, shell
        "def", "lambda", "pass", "None", "True", "False", "and", "or", "not", "is", "elif", "with", "as", "global", "self", "end",
        "then", "fi", "esac", "elsif", "unless", "require", "echo",
    };

    private static bool HashComments(string ext) => ext is "py" or "rb" or "sh" or "bash" or "ps1" or "yaml" or "yml" or "toml" or "r" or "pl" or "conf" or "env";

    /// <summary>Splits one line into coloured pieces; <paramref name="inBlock"/> carries a /* … */ comment across lines.</summary>
    private static List<(string Text, Token Kind)> Tokens(string line, string ext, ref bool inBlock)
    {
        var parts = new List<(string, Token)>();
        var hash = HashComments(ext);
        var plain = new StringBuilder();
        void Flush() { if (plain.Length > 0) { parts.Add((plain.ToString(), Token.Plain)); plain.Clear(); } }
        var i = 0;
        while (i < line.Length)
        {
            if (inBlock)
            {
                var end = line.IndexOf("*/", i, StringComparison.Ordinal);
                var stop = end < 0 ? line.Length : end + 2;
                parts.Add((line[i..stop], Token.Comment));
                i = stop;
                if (end >= 0) inBlock = false;
                continue;
            }
            var c = line[i];
            var rest = line.AsSpan(i);
            if ((!hash && rest.StartsWith("//")) || (hash && c == '#') || (ext is "sql" or "lua" && rest.StartsWith("--")) ||
                (ext is "bat" or "cmd" && (rest.StartsWith("REM ", StringComparison.OrdinalIgnoreCase) || rest.StartsWith("::"))))
            {
                Flush();
                parts.Add((line[i..], Token.Comment));
                break;
            }
            if (!hash && rest.StartsWith("/*"))
            {
                Flush();
                inBlock = true;
                continue;
            }
            if (c is '"' or '\'' or '`')
            {
                Flush();
                var j = i + 1;
                while (j < line.Length && line[j] != c) j += line[j] == '\\' ? 2 : 1;
                j = Math.Min(j + 1, line.Length);
                parts.Add((line[i..j], Token.String));
                i = j;
                continue;
            }
            if (char.IsAsciiLetter(c) || c == '_' || c == '$')
            {
                var j = i;
                while (j < line.Length && (char.IsAsciiLetterOrDigit(line[j]) || line[j] is '_' or '$')) j++;
                var word = line[i..j];
                if (Keywords.Contains(word)) { Flush(); parts.Add((word, Token.Keyword)); }
                else plain.Append(word);
                i = j;
                continue;
            }
            if (char.IsAsciiDigit(c) && (plain.Length == 0 || !char.IsAsciiLetter(plain[^1])))
            {
                var j = i;
                while (j < line.Length && (char.IsAsciiHexDigit(line[j]) || line[j] is '.' or 'x' or '_')) j++;
                Flush();
                parts.Add((line[i..j], Token.Number));
                i = j;
                continue;
            }
            plain.Append(c);
            i++;
        }
        Flush();
        return parts;
    }

    private static string[] Lines(string path) =>
        DocumentOps.ReadText(path).Replace("\r\n", "\n").Replace('\r', '\n').Replace("\t", "    ").TrimEnd('\n').Split('\n');

    private static string Color(Token kind) => kind switch
    {
        Token.Comment => "6A7F5A", Token.String => "B5121B", Token.Keyword => "7A2BC4", Token.Number => "0B6E8F", _ => "1F1A1C",
    };

    // MARK: HTML (and PDF through it)

    public static string Html(string path, bool forPrint)
    {
        var ext = FileKinds.Ext(path);
        var lines = Lines(path);
        var html = new StringBuilder();
        html.Append("<!doctype html><html><head><meta charset=\"utf-8\"><title>").Append(WebUtility.HtmlEncode(Path.GetFileName(path))).Append("</title><style>");
        html.Append("""
            @page { size: A4; margin: 14mm 12mm; }
            body { font-family: 'Segoe UI', Tahoma, sans-serif; color: #1f1a1c; margin: 0; background: #fff; }
            header { display: flex; justify-content: space-between; align-items: baseline; border-bottom: 2px solid #e60012; padding: 0 0 6px; margin: 0 0 10px; }
            header h1 { font-size: 15pt; margin: 0; font-family: Consolas, 'Courier New', monospace; }
            header span { font-size: 9pt; color: #8a7b7f; }
            table { border-collapse: collapse; width: 100%; font-family: Consolas, 'Cascadia Mono', 'Courier New', monospace; font-size: 8.6pt; line-height: 1.5; }
            td { vertical-align: top; padding: 0; }
            td.n { color: #b3a6a9; text-align: right; padding-right: 10px; border-right: 1px solid #f0e3e5; user-select: none; width: 1%; white-space: nowrap; }
            td.c { padding-left: 10px; white-space: pre-wrap; word-break: break-word; direction: ltr; text-align: left; }
            tr { break-inside: avoid; }
            .k { color: #7a2bc4; font-weight: 600; } .s { color: #b5121b; } .m { color: #6a7f5a; font-family: Consolas, Tahoma, monospace; } .d { color: #0b6e8f; }
            """);
        if (!forPrint) html.Append("body { margin: 24px; }");
        html.Append("</style></head><body><header><h1>").Append(WebUtility.HtmlEncode(Path.GetFileName(path)))
            .Append("</h1><span>").Append(lines.Length).Append(L10n.IsArabic ? " سطر" : " lines").Append("</span></header><table>");
        var inBlock = false;
        for (var n = 0; n < lines.Length; n++)
        {
            html.Append("<tr><td class=\"n\">").Append(n + 1).Append("</td><td class=\"c\">");
            foreach (var (text, kind) in Tokens(lines[n], ext, ref inBlock))
            {
                var encoded = WebUtility.HtmlEncode(text);
                html.Append(kind switch
                {
                    Token.Keyword => $"<span class=\"k\">{encoded}</span>",
                    Token.String => $"<span class=\"s\">{encoded}</span>",
                    Token.Comment => $"<span class=\"m\">{encoded}</span>",
                    Token.Number => $"<span class=\"d\">{encoded}</span>",
                    _ => encoded,
                });
            }
            if (lines[n].Length == 0) html.Append("&#8203;");
            html.Append("</td></tr>");
        }
        html.Append("</table></body></html>");
        return html.ToString();
    }

    // MARK: Word

    public static void Docx(string path, string output)
    {
        var ext = FileKinds.Ext(path);
        var lines = Lines(path);
        using var word = WordprocessingDocument.Create(output, WordprocessingDocumentType.Document);
        word.PackageProperties.Title = Path.GetFileName(path);
        word.PackageProperties.Creator = "Ibra MC";
        var main = word.AddMainDocumentPart();
        var body = new Body();

        RunProperties Props(string color, bool bold = false, double size = 9)
        {
            var props = new RunProperties(new RunFonts { Ascii = "Consolas", HighAnsi = "Consolas", ComplexScript = "Tahoma", EastAsia = "Consolas" },
                                          new Color { Val = color }, new FontSize { Val = ((int)(size * 2)).ToString() },
                                          new FontSizeComplexScript { Val = ((int)(size * 2)).ToString() });
            if (bold) props.Append(new Bold(), new BoldComplexScript());
            return props;
        }
        W.Paragraph Line(params OpenXmlElement[] runs)
        {
            var p = new W.Paragraph(new ParagraphProperties(new SpacingBetweenLines { Before = "0", After = "0", Line = "264", LineRule = LineSpacingRuleValues.Auto },
                                                          new Justification { Val = JustificationValues.Left }));
            p.Append(runs);
            return p;
        }
        Run TextRun(string text, RunProperties props)
        {
            if (Bidi.IsRightToLeft(text)) props.Append(new RightToLeftText());
            return new Run(props, new Text(text) { Space = SpaceProcessingModeValues.Preserve });
        }

        body.Append(Line(TextRun(Path.GetFileName(path), Props("16090B", true, 14))));
        body.Append(Line(TextRun($"{lines.Length} {(L10n.IsArabic ? "سطر" : "lines")}", Props("8A7B7F", false, 9))));
        body.Append(Line());
        var width = lines.Length.ToString().Length;
        var inBlock = false;
        for (var n = 0; n < lines.Length; n++)
        {
            var runs = new List<OpenXmlElement> { TextRun((n + 1).ToString().PadLeft(width) + "  ", Props("B3A6A9")) };
            foreach (var (text, kind) in Tokens(lines[n], ext, ref inBlock))
                runs.Add(TextRun(text, Props(Color(kind), kind == Token.Keyword)));
            body.Append(Line([.. runs]));
        }
        // A4, narrow margins, so long code lines fit.
        body.Append(new SectionProperties(new PageSize { Width = 11906, Height = 16838 },
                                          new PageMargin { Top = 850, Bottom = 850, Left = 720U, Right = 720U, Header = 500U, Footer = 500U }));
        main.Document = new Document(body);
        main.Document.Save();
    }

    /// <summary>The code as a Markdown document: a title and one fenced block.</summary>
    public static string Markdown(string path)
    {
        var language = FileKinds.Ext(path) switch { "gs" => "javascript", "py" => "python", "cs" => "csharp", "ts" => "typescript", var e => e };
        return $"# {Path.GetFileName(path)}\n\n```{language}\n{string.Join("\n", Lines(path))}\n```\n";
    }
}
