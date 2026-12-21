using System;
using System.Text;
using DiyVr.Thermal;
using NUnit.Framework;

namespace DiyVr.Tests.Thermal
{
    public class ThermalCsvTests
    {
        [Test]
        public void Row_IsNumbersOnly_WithEmptyUnknowns()
        {
            var sb = new StringBuilder();
            ThermalCsv.AppendRow(sb, 12.4, 2, 2, float.NaN, float.NaN, 59.96f, false);
            Assert.AreEqual("12,2,2,,,60.0,15,85,0\n", sb.ToString());
        }

        [Test]
        public void Row_WithValues_UsesDotsNotCommas()
        {
            var sb = new StringBuilder();
            ThermalCsv.AppendRow(sb, 30, 4, 3, 0.876f, 38.4f, 30f, true);
            Assert.AreEqual("30,4,3,0.88,38.4,30.0,10,70,1\n", sb.ToString());
            Assert.AreEqual(ThermalCsv.Header.Split(',').Length, sb.ToString().TrimEnd().Split(',').Length);
        }

        [Test]
        public void ThirtyMinutes_FitsInTheSizeCap()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < 180 + 20; i++) // one row per 10 s plus a few level changes
                ThermalCsv.AppendRow(sb, i * 10, 4, 3, 0.876f, 38.4f, 30f, false);
            Assert.Less(sb.Length, ThermalCsv.MaxFileBytes);
        }

        [Test]
        public void FilesToDelete_KeepsTheNewest()
        {
            var names = new[]
            {
                "thermal-20261101-100000.csv", "thermal-20261103-100000.csv", "thermal-20261102-100000.csv",
                "thermal-20261104-100000.csv", "other.txt",
            };
            string[] del = ThermalCsv.FilesToDelete(names, 2);
            CollectionAssert.AreEquivalent(new[] { "thermal-20261101-100000.csv", "thermal-20261102-100000.csv" }, del);
        }

        [Test]
        public void FilesToDelete_NothingWhenUnderTheLimit_OrNull()
        {
            Assert.IsEmpty(ThermalCsv.FilesToDelete(new[] { "thermal-20261101-100000.csv" }, 5));
            Assert.IsEmpty(ThermalCsv.FilesToDelete(null, 5));
        }

        [Test]
        public void FileName_SortsByDate()
        {
            string a = ThermalCsv.FileName(new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc));
            string b = ThermalCsv.FileName(new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc));
            Assert.Less(string.CompareOrdinal(a, b), 0);
            StringAssert.StartsWith("thermal-", a);
        }
    }
}
