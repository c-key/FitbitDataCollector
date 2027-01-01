using System.Text;

namespace HealthDataCollector.Import;

/// <summary>CSV mit Kopfzeile. Felder in Anführungszeichen dürfen Trennzeichen und Zeilenumbrüche enthalten.</summary>
internal sealed class CsvTable
{
    private static readonly char[] Delimiters = [',', ';', '|'];

    private readonly Dictionary<string, int> _columns = new(StringComparer.Ordinal);

    private CsvTable(List<string[]> lines)
    {
        foreach (var (index, name) in lines[0].Index())
        {
            _columns.TryAdd(name.Trim(), index);
        }

        Rows = [.. lines.Skip(1).Where(line => line.Any(field => field.Length > 0)).Select(line => new CsvRow(_columns, line))];
    }

    public IReadOnlyCollection<string> Columns => _columns.Keys;

    public IReadOnlyList<CsvRow> Rows { get; }

    public bool Has(params ReadOnlySpan<string> columns)
    {
        foreach (var column in columns)
        {
            if (!_columns.ContainsKey(column))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Nur die Kopfzeile, zum Erkennen der App.</summary>
    public static CsvTable ParseHeader(string text) => Parse(FirstLine(text).ToString());

    public static CsvTable Parse(string text)
    {
        var header = FirstLine(text);
        var delimiter = Delimiters[0];
        foreach (var candidate in Delimiters)
        {
            delimiter = header.Count(candidate) > header.Count(delimiter) ? candidate : delimiter;
        }

        return new CsvTable(ReadLines(text, delimiter));
    }

    private static ReadOnlySpan<char> FirstLine(string text) =>
        text.AsSpan(0, text.AsSpan().IndexOfAny('\r', '\n') is var end and >= 0 ? end : text.Length);

    private static List<string[]> ReadLines(string text, char delimiter)
    {
        var lines = new List<string[]>();
        var line = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c != '"')
                {
                    field.Append(c);
                }
                else if (i + 1 < text.Length && text[i + 1] == '"')
                {
                    field.Append(c);
                    i++;
                }
                else
                {
                    quoted = false;
                }
            }
            else if (c == '"' && field.Length == 0)
            {
                quoted = true;
            }
            else if (c == delimiter || c == '\n')
            {
                line.Add(field.ToString());
                field.Clear();
                if (c == '\n')
                {
                    lines.Add([.. line]);
                    line.Clear();
                }
            }
            else if (c != '\r')
            {
                field.Append(c);
            }
        }

        line.Add(field.ToString());
        lines.Add([.. line]);
        return lines;
    }
}

internal sealed class CsvRow(Dictionary<string, int> columns, string[] fields)
{
    /// <summary>Leer, wenn die Spalte fehlt.</summary>
    public string this[string column] =>
        columns.TryGetValue(column, out var index) && index < fields.Length ? fields[index].Trim() : "";
}
