using Waves.Core.Helpers;

namespace Project.Test;

[TestClass]
public sealed class CommandPaletteMatcherTests
{
    [TestMethod]
    public void Match_EmptyOrWhitespaceQuery_ReturnsMatchWithZeroScore()
    {
        var empty = CommandPaletteMatcher.Match("", "首页");
        var spaces = CommandPaletteMatcher.Match("   ", "首页");

        Assert.IsTrue(empty.IsMatch);
        Assert.AreEqual(0, empty.Score);
        Assert.IsTrue(spaces.IsMatch);
        Assert.AreEqual(0, spaces.Score);
    }

    [TestMethod]
    public void Match_Ranking_ExactExceedsPrefixExceedsBoundaryExceedsSubstringExceedsFuzzy()
    {
        var exact = CommandPaletteMatcher.Match("music", "music");
        var prefix = CommandPaletteMatcher.Match("music", "music player");
        var boundary = CommandPaletteMatcher.Match("music", "open music");
        var substring = CommandPaletteMatcher.Match("music", "openmusicbox");
        var fuzzy = CommandPaletteMatcher.Match("music", "m_u_s_i_c");

        Assert.IsTrue(exact.IsMatch && prefix.IsMatch && boundary.IsMatch && substring.IsMatch && fuzzy.IsMatch);
        Assert.IsTrue(exact.Score > prefix.Score, $"exact {exact.Score} should exceed prefix {prefix.Score}");
        Assert.IsTrue(prefix.Score > boundary.Score, $"prefix {prefix.Score} should exceed boundary {boundary.Score}");
        Assert.IsTrue(boundary.Score > substring.Score, $"boundary {boundary.Score} should exceed substring {substring.Score}");
        Assert.IsTrue(substring.Score > fuzzy.Score, $"substring {substring.Score} should exceed fuzzy {fuzzy.Score}");
    }

    [TestMethod]
    public void Match_MultiTokenAndSemantics_RequiresEveryToken()
    {
        var hit = CommandPaletteMatcher.Match("鸣潮 官服", "切换至鸣潮 · 官服", "跳转到鸣潮 V2", "waves mingchao");
        var miss = CommandPaletteMatcher.Match("鸣潮 战双", "切换至鸣潮 · 官服", "跳转到鸣潮 V2", "waves mingchao");

        Assert.IsTrue(hit.IsMatch);
        Assert.IsFalse(miss.IsMatch);
    }

    [TestMethod]
    public void Match_CaseInsensitiveAndPinyinKeywords()
    {
        var upper = CommandPaletteMatcher.Match("WAVES", "鸣潮 V2", "本地客户端", "waves mingchao wuwa");
        var pinyin = CommandPaletteMatcher.Match("chouka", "抽卡记录分析", "唤取记录", "gacha record chouka");

        Assert.IsTrue(upper.IsMatch);
        Assert.IsTrue(pinyin.IsMatch);
    }

    [TestMethod]
    public void Match_TitleWeightedHigherThanKeywordsAndSubtitle()
    {
        var titleHit = CommandPaletteMatcher.Match("theme", "theme", "other", "other");
        var keywordHit = CommandPaletteMatcher.Match("theme", "other", "other", "theme");
        var subtitleHit = CommandPaletteMatcher.Match("theme", "other", "theme", "other");

        Assert.IsTrue(titleHit.Score > keywordHit.Score);
        Assert.IsTrue(keywordHit.Score > subtitleHit.Score);
    }
}
