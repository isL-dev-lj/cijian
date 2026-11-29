using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

public sealed class ReadingVocabulary
{
    public string Word { get; set; }
    public string Meaning { get; set; }
    // Keep previously saved examples readable in legacy profiles.
    public string Sentence { get; set; }
    public string[] Examples { get; set; }
    public string[] Contexts { get; set; }

    public sealed class Export
    {
        public string Format { get; set; }
        public ReadingVocabulary[] Words { get; set; }
    }

    private static JavaScriptSerializer Serializer()
    {
        return new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024, RecursionLimit = 15 };
    }

    internal static ReadingVocabulary[] ReadExport(string path)
    {
        if (new FileInfo(path).Length > 4 * 1024 * 1024)
            throw new InvalidDataException("文件太大，请分批导出。");
        string json = File.ReadAllText(path);
        Export export;
        try { export = Serializer().Deserialize<Export>(json); }
        catch (ArgumentException error) { throw new InvalidDataException("生词文件的 JSON 格式无效。", error); }
        catch (InvalidOperationException error) { throw new InvalidDataException("生词文件的字段格式无效。", error); }
        if (export == null || export.Format != "cijian-reading-v1" || export.Words == null)
            throw new InvalidDataException("生词文件需要包含 Format（cijian-reading-v1）和 Words 列表。");
        return export.Words.Select((word, index) =>
        {
            string row = "第 " + (index + 1) + " 条";
            if (word == null) throw new InvalidDataException(row + "生词为空。");
            string headword = Regex.Replace(PlainText(word.Word).Normalize(NormalizationForm.FormKC).Trim(), @"\s+", " ")
                .Replace('’', '\'').Replace('‘', '\'').Replace('‐', '-').Replace('‑', '-').Replace('−', '-');
            string meaning = NormalizeMeaning(word.Meaning);
            if (headword.Length == 0 || meaning.Length == 0)
                throw new InvalidDataException(row + "生词需要填写英文词头和释义。");
            if (headword.Length > 150 || meaning.Length > 500)
                throw new InvalidDataException(row + "生词太长（词头最多 150 字，释义 500 字）。");
            return new ReadingVocabulary { Word = headword, Meaning = meaning };
        }).ToArray();
    }

    internal bool KnowsMeaning(string meaning)
    {
        return Meaning == meaning || (Contexts ?? new string[0]).Any(context => context != null &&
            (context == meaning || context.StartsWith(meaning + "\n", StringComparison.Ordinal)));
    }

    private static string PlainText(string value)
    {
        string text = WebUtility.HtmlDecode(value ?? "");
        text = Regex.Replace(text, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"</?(?:b|strong|em|i|u|code|span)\b(?:\s+[^<>]*)?>", "",
            RegexOptions.IgnoreCase);
        return Regex.Replace(text, @"(\*\*|__|`)([^\r\n]+?)\1", "$2");
    }

    private static string NormalizeMeaning(string value)
    {
        string[] lines = Regex.Split(PlainText(value).Trim(), @"[\r\n]+");
        string result = string.Join("；", lines.Select(line => Regex.Replace(line.Trim(), @"\s+", " "))
            .Select(line => lines.Length > 1 ? Regex.Replace(line, @"^(?:[-*+]\s+|[0-9]{1,2}[.、)]\s+)", "") : line)
            .Where(line => line.Length > 0));
        if (!Regex.IsMatch(result, @"[\u3400-\u9fff]")) return result;
        result = Regex.Replace(result, @"\s*[;；]+\s*", "；").TrimEnd('；');
        result = Regex.Replace(result, @"(?<=[\u3400-\u9fff])\s*[,，]\s*(?=[\u3400-\u9fff])", "，");
        result = Regex.Replace(result, @"(^|；)(n|v|vt|vi|adj|adv|prep|conj|pron|num|interj|det)\s*[.．]\s*",
            match => match.Groups[1].Value + match.Groups[2].Value.ToLowerInvariant() + ". ", RegexOptions.IgnoreCase);
        if (result.Length > 0 && "。！？.!?…".IndexOf(result[result.Length - 1]) < 0) result += "。";
        return result;
    }

    internal static string Serialize(Dictionary<string, ReadingVocabulary> words)
    {
        return Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(Serializer().Serialize(words)));
    }

    internal static Dictionary<string, ReadingVocabulary> Restore(string encoded)
    {
        var words = Serializer().Deserialize<Dictionary<string, ReadingVocabulary>>(
            System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(encoded)));
        if (words == null) return null;
        foreach (var word in words.Values.Where(word => word != null))
        {
            string meaning = NormalizeMeaning(word.Meaning);
            if (meaning.Length > 0) word.Meaning = meaning;
            if (word.Contexts == null) continue;
            word.Contexts = word.Contexts.Select(context =>
            {
                int newline = context == null ? -1 : context.IndexOf('\n');
                return newline < 0 ? NormalizeMeaning(context) :
                    NormalizeMeaning(context.Substring(0, newline)) + context.Substring(newline);
            }).Distinct().ToArray();
        }
        return words;
    }
}

internal sealed class ReadingImportReceipt
{
    internal readonly string Batch;
    internal readonly DateTime ReceivedAt;
    internal readonly int Boosted;
    internal readonly int Added;
    internal readonly int Merged;

    internal ReadingImportReceipt(string batch, DateTime receivedAt, int boosted, int added, int merged)
    {
        Batch = batch;
        ReceivedAt = receivedAt;
        Boosted = boosted;
        Added = added;
        Merged = merged;
    }

    internal string Summary
    {
        get { return string.Format("提高优先级 {0} 个，新增 {1} 个，合并 {2} 个。", Boosted, Added, Merged); }
    }

    internal string Serialize()
    {
        return string.Join("|", new[] { Batch, ReceivedAt.Ticks.ToString(CultureInfo.InvariantCulture),
            Boosted.ToString(CultureInfo.InvariantCulture), Added.ToString(CultureInfo.InvariantCulture),
            Merged.ToString(CultureInfo.InvariantCulture) });
    }

    internal static ReadingImportReceipt Restore(string saved)
    {
        var fields = saved.Split('|');
        long ticks;
        int boosted, added, merged;
        if (fields.Length != 5 || fields[0].Length == 0 ||
            !long.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out ticks) ||
            ticks > DateTime.MaxValue.Ticks ||
            !int.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out boosted) ||
            !int.TryParse(fields[3], NumberStyles.None, CultureInfo.InvariantCulture, out added) ||
            !int.TryParse(fields[4], NumberStyles.None, CultureInfo.InvariantCulture, out merged)) return null;
        return new ReadingImportReceipt(fields[0], new DateTime(ticks, DateTimeKind.Utc), boosted, added, merged);
    }

    internal static ReadingImportReceipt FromMarker(string batchPath)
    {
        var marker = new FileInfo(batchPath + ".imported");
        if (!marker.Exists || marker.Length > 1024) return null;
        var match = Regex.Match(File.ReadAllText(marker.FullName).Trim(),
            @"^提高优先级 ([0-9]+) 个，新增 ([0-9]+) 个，合并 ([0-9]+) 个。$");
        if (!match.Success) return null;
        return Restore(string.Join("|", new[] { Path.GetFileName(batchPath),
            marker.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture),
            match.Groups[1].Value, match.Groups[2].Value, match.Groups[3].Value }));
    }
}
