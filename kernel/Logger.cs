using System.Globalization;
using System.Text;
using System.Text.Json;

namespace StarsKernel;

internal enum LogLevel { Debug = 0, Info = 1, Warn = 2, Error = 3 }

internal enum LogFormat { Text, Json }

/// <summary>簡易ロガー。Warn 以上は標準エラー、それ以外は標準出力へ時刻付きで出す。</summary>
internal static class Logger
{
    public static LogLevel Level { get; set; } = LogLevel.Info;

    /// <summary>ログの書式。Text は key=value 形式、Json は 1 行 1 JSON(JSON Lines)。</summary>
    public static LogFormat Format { get; set; } = LogFormat.Text;

    // イベント名(snake_case)と、key=value のフィールドで記録する。
    public static void Debug(string evt, params (string Key, object? Value)[] fields) => Write(LogLevel.Debug, evt, fields);
    public static void Info(string evt, params (string Key, object? Value)[] fields) => Write(LogLevel.Info, evt, fields);
    public static void Warn(string evt, params (string Key, object? Value)[] fields) => Write(LogLevel.Warn, evt, fields);
    public static void Error(string evt, params (string Key, object? Value)[] fields) => Write(LogLevel.Error, evt, fields);

    private static void Write(LogLevel level, string evt, (string Key, object? Value)[] fields)
    {
        if (level < Level) return;
        var now = DateTime.Now;
        string line = Format == LogFormat.Json ? FormatJson(now, level, evt, fields) : FormatText(now, level, evt, fields);
        (level >= LogLevel.Warn ? Console.Error : Console.Out).WriteLine(line);

        string? dir = LogDir;
        if (string.IsNullOrEmpty(dir)) return;
        lock (_fileLock)
        {
            try
            {
                var today = DateTime.Today;
                if (_writer == null || today != _writerDate)
                {
                    OpenLogFile(dir, today);
                }
                _writer!.Write(line + "\r\n");   // AutoFlush: 1行ごとに書き出す
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // ログファイルに書けなくてもサーバーは止めない(次の書き込みで開き直す)
                CloseLogFile();
            }
        }
    }

    /// <summary>2026-11-19 15:25:43 [INFO] event=node_connected node=term1 host="a b" の形式。</summary>
    private static string FormatText(DateTime now, LogLevel level, string evt, (string Key, object? Value)[] fields)
    {
        var sb = new StringBuilder();
        sb.Append(now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture))
          .Append(" [").Append(level.ToString().ToUpperInvariant()).Append("] event=").Append(evt);
        foreach (var (key, value) in fields)
        {
            sb.Append(' ').Append(key).Append('=');
            AppendTextValue(sb, ToText(value));
        }
        return sb.ToString();
    }

    /// <summary>値が空、または空白・引用符・= を含むときは、"..." で囲んで \ \" \n をエスケープする。</summary>
    private static void AppendTextValue(StringBuilder sb, string v)
    {
        bool quote = v.Length == 0 || v.Any(c => c is ' ' or '"' or '=' or '\\' or '\r' or '\n' or '\t');
        if (!quote) { sb.Append(v); return; }
        sb.Append('"');
        foreach (char c in v)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\r': sb.Append("\\r"); break;
                case '\n': sb.Append("\\n"); break;
                case '\t': sb.Append("\\t"); break;
                default: sb.Append(c); break;
            }
        }
        sb.Append('"');
    }

    /// <summary>{"time":"...","level":"info","event":"node_connected","node":"term1"} の形式。</summary>
    private static string FormatJson(DateTime now, LogLevel level, string evt, (string Key, object? Value)[] fields)
    {
        var sb = new StringBuilder();
        sb.Append("{\"time\":\"").Append(now.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture))
          .Append("\",\"level\":\"").Append(level.ToString().ToLowerInvariant())
          .Append("\",\"event\":").Append(JsonSerializer.Serialize(evt));
        foreach (var (key, value) in fields)
        {
            sb.Append(',').Append(JsonSerializer.Serialize(key)).Append(':');
            if (value is int or long or bool) sb.Append(value is bool b ? (b ? "true" : "false") : ToText(value));
            else sb.Append(JsonSerializer.Serialize(ToText(value)));
        }
        return sb.Append('}').ToString();
    }

    private static string ToText(object? v) => v switch
    {
        null => "",
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => v.ToString() ?? "",
    };

    private const string FilePrefix = "kernel_";
    private static StreamWriter? _writer;
    private static DateTime _writerDate;

    /// <summary>
    /// 当日のログファイルを開く(日付が変わったら開き直し、古いログを削除する)。
    /// 開いたままでも他のプロセスから読める/コピーできる/削除できるよう、共有モードを指定する。
    /// </summary>
    private static void OpenLogFile(string dir, DateTime today)
    {
        CloseLogFile();
        Directory.CreateDirectory(dir);
        DeleteOldLogs(dir, today);
        string path = Path.Combine(dir, $"{FilePrefix}{today:yyyyMMdd}.log");
        var fs = new FileStream(path, FileMode.Append, FileAccess.Write,
            FileShare.ReadWrite | FileShare.Delete);
        _writer = new StreamWriter(fs, new UTF8Encoding(false)) { AutoFlush = true };
        _writerDate = today;
    }

    /// <summary>ログファイルを閉じる(終了時、または書き込み失敗時)。</summary>
    public static void CloseLogFile()
    {
        lock (_fileLock)
        {
            try { _writer?.Dispose(); } catch (Exception) { }
            _writer = null;
        }
    }

    /// <summary>ログファイルを残す日数。null なら無制限(削除しない)。</summary>
    public static int? KeepDays { get; set; }

    /// <summary>
    /// kernel_yyyyMMdd.log のうち、ファイル名の日付が today の KeepDays 日より前のものを削除する
    /// (起動後の最初の書き込みと、日付が変わったときに実行)。他のファイルには触れない。
    /// </summary>
    private static void DeleteOldLogs(string dir, DateTime today)
    {
        if (KeepDays is not int keep) return;
        DateTime limit = today.AddDays(-keep);
        try
        {
            foreach (var f in Directory.EnumerateFiles(dir, FilePrefix + "????????.log"))
            {
                string stamp = Path.GetFileNameWithoutExtension(f)[FilePrefix.Length..];
                if (!DateTime.TryParseExact(stamp, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) continue;
                if (date < limit)
                {
                    try { File.Delete(f); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>ログファイルの出力先フォルダ。null/空ならファイルへは出力しない。</summary>
    public static string? LogDir { get; set; }

    private static readonly object _fileLock = new();
}
