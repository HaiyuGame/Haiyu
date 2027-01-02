using System;
using System.IO;
using Waves.Core.Helpers;

namespace Project.Test;

[TestClass]
public sealed class GachaCsvExporterTests
{
    [TestMethod]
    public void EscapeField_EscapesCommaQuoteAndNewline()
    {
        Assert.AreEqual("", GachaCsvExporter.EscapeField(null));
        Assert.AreEqual("普通名称", GachaCsvExporter.EscapeField("普通名称"));
        Assert.AreEqual("\"a,b\"", GachaCsvExporter.EscapeField("a,b"));
        Assert.AreEqual("\"a\"\"b\"", GachaCsvExporter.EscapeField("a\"b"));
        Assert.AreEqual("\"a\nb\"", GachaCsvExporter.EscapeField("a\nb"));
    }

    [TestMethod]
    public void BuildCsv_IncludesHeaderAndEscapedRows()
    {
        var csv = GachaCsvExporter.BuildCsv(
        [
            new GachaCsvRow("角色活动唤取", 1, "2027-01-01 12:00:00", "守岸人, 限定", 5, "角色", 1, 1505),
        ]);

        Assert.IsTrue(csv.StartsWith("卡池,卡池类型,时间,名称,星级,类型,数量,资源ID\r\n"));
        Assert.IsTrue(csv.Contains("角色活动唤取,1,2027-01-01 12:00:00,\"守岸人, 限定\",5,角色,1,1505\r\n"));
    }

    [TestMethod]
    public void WriteCsvFile_WritesUtf8BomAndReturnsRowCount()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"haiyu-csv-{Guid.NewGuid():N}.csv");
        try
        {
            int count = GachaCsvExporter.WriteCsvFile(
                tempFile,
                [
                    new GachaCsvRow("武器活动唤取", 2, "2027-01-01 12:01:00", "星序协响", 5, "武器", 1, 2105),
                    new GachaCsvRow("角色活动唤取", 1, "2027-01-01 12:02:00", "秧秧", 4, "角色", 1, 1402),
                ]
            );

            Assert.AreEqual(2, count);
            byte[] bytes = File.ReadAllBytes(tempFile);
            Assert.IsTrue(bytes.Length >= 3);
            Assert.AreEqual(0xEF, bytes[0]);
            Assert.AreEqual(0xBB, bytes[1]);
            Assert.AreEqual(0xBF, bytes[2]);
        }
        finally
        {
            try
            {
                if (File.Exists(tempFile))
                    File.Delete(tempFile);
            }
            catch { }
        }
    }
}
