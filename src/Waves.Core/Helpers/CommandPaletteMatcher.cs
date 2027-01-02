namespace Waves.Core.Helpers;

/// <summary>
/// 命令面板匹配结果。
/// </summary>
public readonly record struct CommandMatchResult(bool IsMatch, int Score);

/// <summary>
/// 纯托管、零反射、AOT 安全的命令面板多词模糊匹配与打分器。
/// </summary>
public static class CommandPaletteMatcher
{
    private const int TitleWeight = 3;
    private const int KeywordsWeight = 2;
    private const int SubtitleWeight = 1;

    /// <summary>
    /// 使用空白分词的 AND 语义对标题、关键词与副标题执行大小写不敏感的精确/前缀/边界/子串/子序列打分。
    /// </summary>
    public static CommandMatchResult Match(
        string? query,
        string title,
        string? subtitle = null,
        string? keywords = null
    )
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return new CommandMatchResult(true, 0);
        }

        var tokens = query.Split(
            (char[]?)null,
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
        );
        if (tokens.Length == 0)
        {
            return new CommandMatchResult(true, 0);
        }

        int totalScore = 0;
        foreach (var token in tokens)
        {
            int titleScore = ScoreField(token, title) * TitleWeight;
            int keywordsScore = string.IsNullOrEmpty(keywords)
                ? 0
                : ScoreField(token, keywords) * KeywordsWeight;
            int subtitleScore = string.IsNullOrEmpty(subtitle)
                ? 0
                : ScoreField(token, subtitle) * SubtitleWeight;

            int best = Math.Max(titleScore, Math.Max(keywordsScore, subtitleScore));
            if (best <= 0)
            {
                return new CommandMatchResult(false, 0);
            }

            totalScore += best;
        }

        return new CommandMatchResult(true, totalScore);
    }

    private static int ScoreField(string token, string field)
    {
        if (string.IsNullOrEmpty(field))
        {
            return 0;
        }

        if (string.Equals(field, token, StringComparison.OrdinalIgnoreCase))
        {
            return 150;
        }

        if (field.StartsWith(token, StringComparison.OrdinalIgnoreCase))
        {
            return 100;
        }

        int index = field.IndexOf(token, StringComparison.OrdinalIgnoreCase);
        if (index >= 0)
        {
            bool atBoundary = index > 0 && IsWordBoundary(field[index - 1]);
            return atBoundary ? 70 : 45;
        }

        return ScoreSubsequence(token, field);
    }

    private static int ScoreSubsequence(string token, string field)
    {
        int ti = 0;
        int fi = 0;
        int lastMatch = -1;
        int gapPenalty = 0;

        while (ti < token.Length && fi < field.Length)
        {
            char tc = char.ToUpperInvariant(token[ti]);
            char fc = char.ToUpperInvariant(field[fi]);
            if (tc == fc)
            {
                if (lastMatch >= 0)
                {
                    gapPenalty += fi - lastMatch - 1;
                }
                lastMatch = fi;
                ti++;
            }
            fi++;
        }

        if (ti < token.Length)
        {
            return 0;
        }

        return Math.Max(5, 25 - gapPenalty);
    }

    private static bool IsWordBoundary(char c) =>
        char.IsWhiteSpace(c) || c is '·' or '-' or '/' or '_' or '.' or ':' or '（' or '(';
}
