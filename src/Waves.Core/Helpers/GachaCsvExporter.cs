using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Waves.Core.Helpers;

public sealed record GachaCsvRow(
    string PoolName,
    int PoolType,
    string Time,
    string Name,
    int QualityLevel,
    string ResourceType,
    int Count,
    int ResourceId
);

public static class GachaCsvExporter
{
    private const string Header = "卡池,卡池类型,时间,名称,星级,类型,数量,资源ID";

    public static string EscapeField(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        bool needsQuotes = false;
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (c is ',' or '"' or '\r' or '\n')
            {
                needsQuotes = true;
                break;
            }
        }

        if (!needsQuotes)
            return value;

        return $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    }

    public static string BuildCsv(IEnumerable<GachaCsvRow> rows)
    {
        var sb = new StringBuilder();
        sb.Append(Header).Append("\r\n");
        AppendRows(sb, rows);
        return sb.ToString();
    }

    public static int WriteCsvFile(string filePath, IEnumerable<GachaCsvRow> rows)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        string fullPath = Path.GetFullPath(filePath);
        string directory = Path.GetDirectoryName(fullPath)!;
        Directory.CreateDirectory(directory);

        string tempPath = Path.Combine(directory, $".{Guid.NewGuid():N}.csv");
        int count = 0;
        try
        {
            var sb = new StringBuilder();
            sb.Append(Header).Append("\r\n");
            count = AppendRows(sb, rows);
            File.WriteAllText(tempPath, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            File.Move(tempPath, fullPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try
                {
                    File.Delete(tempPath);
                }
                catch { }
            }
        }

        return count;
    }

    private static int AppendRows(StringBuilder sb, IEnumerable<GachaCsvRow> rows)
    {
        int count = 0;
        foreach (var row in rows)
        {
            sb.Append(EscapeField(row.PoolName)).Append(',')
              .Append(row.PoolType).Append(',')
              .Append(EscapeField(row.Time)).Append(',')
              .Append(EscapeField(row.Name)).Append(',')
              .Append(row.QualityLevel).Append(',')
              .Append(EscapeField(row.ResourceType)).Append(',')
              .Append(row.Count).Append(',')
              .Append(row.ResourceId).Append("\r\n");
            count++;
        }

        return count;
    }
}
