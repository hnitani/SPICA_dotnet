using System.Globalization;
using System.Text;
using Lib_STARS;

namespace SimpleScanApp
{
    /// <summary>
    /// スキャン結果の CSV 出力。列: Index, Position, CalcPosition, Count0..CountN-1, Net0..NetN-1。
    /// 数値は区切り文字や小数点がロケールに依存しないよう InvariantCulture、改行は CRLF。
    /// </summary>
    public static class ScanCsv
    {
        public static string DefaultFileName(DateTime now) => $"scan_{now:yyyyMMdd_HHmmss}.csv";

        public static void Save(string path, IReadOnlyList<ScanResult> results)
        {
            using var writer = new StreamWriter(path, false, new UTF8Encoding(false)) { NewLine = "\r\n" };
            Write(writer, results);
        }

        public static void Write(TextWriter writer, IReadOnlyList<ScanResult> results)
        {
            int countColumns = results.Count == 0 ? 0 : results.Max(r => r.Count.Count);
            int netColumns = results.Count == 0 ? 0 : results.Max(r => r.NetCount.Count);

            var header = new List<string> { "Index", "Position", "CalcPosition" };
            header.AddRange(Enumerable.Range(0, countColumns).Select(i => $"Count{i}"));
            header.AddRange(Enumerable.Range(0, netColumns).Select(i => $"Net{i}"));
            writer.WriteLine(string.Join(",", header));

            foreach (var r in results)
            {
                var fields = new List<string>
                {
                    r.Index.ToString(CultureInfo.InvariantCulture),
                    r.Position.ToString(CultureInfo.InvariantCulture),
                    r.CalcPosition.ToString(CultureInfo.InvariantCulture)
                };

                for (int i = 0; i < countColumns; i++)
                {
                    fields.Add(i < r.Count.Count ? r.Count[i].ToString(CultureInfo.InvariantCulture) : "");
                }

                for (int i = 0; i < netColumns; i++)
                {
                    fields.Add(i < r.NetCount.Count ? r.NetCount[i].ToString(CultureInfo.InvariantCulture) : "");
                }

                writer.WriteLine(string.Join(",", fields));
            }
        }
    }
}
