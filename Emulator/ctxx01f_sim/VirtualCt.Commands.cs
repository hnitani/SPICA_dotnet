using System.Globalization;
using System.Text.RegularExpressions;

namespace Ctxx01fSim;

// 装置コマンドの解釈。戻り値は応答 (null は応答なし)。
internal sealed partial class VirtualCt
{
    private const long TimerPresetMax = 1099511627775;    // us

    private bool _allReply;
    private bool _minimum10u;
    private readonly Dictionary<string, bool> _positive = new()
    {
        ["GATE"] = true, ["START"] = true, ["STOP"] = true, ["RUN"] = true,
    };
    private readonly Dictionary<int, string> _inputMode = new();     // チャネル → TTL_Hi / TTL_50 / NIM
    private readonly Dictionary<string, string> _lan = new()
    {
        ["IPA"] = "192_168_001_123", ["GTW"] = "192_168_001_001", ["SNM"] = "255_255_255_000",
    };
    private int _lanPort = 7777;

    private static Match M(string cmd, string pattern) => Regex.Match(cmd, "^(?:" + pattern + @")\z");

    private static int Int(Match m, string group) => int.Parse(m.Groups[group].Value, CultureInfo.InvariantCulture);

    private static bool Num(string s, long max, out long v) =>
        long.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out v) && v <= max;

    public string? Handle(string cmd) => Query(cmd) ?? Control(cmd);

    // ------------------------------------------------------------------
    // 問い合わせ (全応答モードによらず応答する)
    // ------------------------------------------------------------------
    private string? Query(string cmd)
    {
        switch (cmd)
        {
            case "VER?": return _cfg.Version;
            case "VERH": case "VERH?": return _cfg.HardwareVersion;
            case "MOD?": return $"R_SN_{(_collect != Collect.Off ? 'N' : _stopMode)}_{(_running ? 'O' : 'F')}";
            case "RDAL?": return Read(Enumerable.Range(0, _n), timer: true, hex: false);
            case "RDALH?": return Read(Enumerable.Range(0, _n), timer: true, hex: true);
            case "TMR?": return Read([], timer: true, hex: false);
            case "TMRH?": return Read([], timer: true, hex: true);
            case "ALM?": return Alarm(16);               // 16 チャネル互換で 4 桁
            case "ALMX?": return Alarm(_n);
            case "CPR?": return (_counterPreset / 1000).ToString("D8", CultureInfo.InvariantCulture);
            case "CPRF?": return _counterPreset.ToString("D8", CultureInfo.InvariantCulture);
            case "TPR?": return (_timerPreset / 1000).ToString("D8", CultureInfo.InvariantCulture);
            case "TPRF?": return _timerPreset.ToString("D8", CultureInfo.InvariantCulture);
            case "GATEIN?": return _gateInput ? "EN" : "DS";
            case "ALL_REP?": return _allReply ? "EN" : "DS";
            case "MIN10U?": return _minimum10u ? "EN" : "DS";
            case "GSDN?": return _dataNo.ToString(CultureInfo.InvariantCulture);
            case "GSED?": return _endNo.ToString(CultureInfo.InvariantCulture);
            case "GT_ACQ?": return _difference ? "DIF" : "FUL";
            case "GTRUN?": return _gateRun.ToString(CultureInfo.InvariantCulture);
            case "GTOFF?": return _gateOff.ToString(CultureInfo.InvariantCulture);
            case "GSTS?": return CollectStatus();
            case "GSDAL?": return Download(0, _dataNo - 1, FirstEight, timer: true, hex: false);
            case "GSDALH?": return Download(0, _dataNo - 1, FirstEight, timer: true, hex: true);
            case "GSDALX?": return Download(0, _dataNo - 1, All, timer: true, hex: false);
            case "GSDALXH?": return Download(0, _dataNo - 1, All, timer: true, hex: true);
            case "MAC?": return "0050C2970018";
            case "IPA?": return "IPA" + _lan["IPA"];
            case "GTW?": return "GTW" + _lan["GTW"];
            case "SNM?": return "SNM" + _lan["SNM"];
            case "PRT?": return $"PRT {_lanPort}";
        }

        Match m;
        if ((m = M(cmd, "FLG\\?(?<n>[0-3])")).Success) return Flags(Int(m, "n")).ToString("X2", CultureInfo.InvariantCulture);
        if ((m = M(cmd, "P(?<k>GATE|START|STOP|RUN)\\?")).Success) return _positive[m.Groups["k"].Value] ? "Positive" : "Negative";
        // カウンタの読み出し: CTR?xx / CTR?xxyy / CTMR?uuvvww
        if ((m = M(cmd, "CTR(?<h>H?)\\?(?<a>\\d\\d)(?<b>\\d\\d)?")).Success)
        {
            int a = Int(m, "a"), b = m.Groups["b"].Success ? Int(m, "b") : a;
            return a <= b && b < _n ? Read(Enumerable.Range(a, b - a + 1), timer: false, m.Groups["h"].Value == "H") : null;
        }
        if ((m = M(cmd, "CTMR(?<h>H?)\\?(?<a>\\d\\d)(?<b>\\d\\d)(?<t>0[01])")).Success)
        {
            int a = Int(m, "a"), b = Int(m, "b");
            return a <= b && b < _n
                ? Read(Enumerable.Range(a, b - a + 1), m.Groups["t"].Value == "01", m.Groups["h"].Value == "H")
                : null;
        }
        // 収集データの範囲指定: GSDRD[X][H]?ssssee[K]
        if ((m = M(cmd, "GSDRD(?<x>X?)(?<h>H?)\\?(?<s>\\d{4})(?<e>\\d{4})(?<k>K?)")).Success)
        {
            int scale = m.Groups["k"].Value == "K" ? 1000 : 1;
            return Download(Int(m, "s") * scale, Int(m, "e") * scale,
                m.Groups["x"].Value == "X" ? All : FirstEight, timer: true, m.Groups["h"].Value == "H");
        }
        // チャネルと範囲の指定: GSCRD[H]?uvwsssseeee / GSCRDX[H]?uuvvwwsssseeee[K]
        if ((m = M(cmd, "GSCRD(?<h>H?)\\?(?<a>\\d)(?<b>\\d)(?<t>[01])(?<s>\\d{4})(?<e>\\d{4})")).Success
            || (m = M(cmd, "GSCRDX(?<h>H?)\\?(?<a>\\d\\d)(?<b>\\d\\d)(?<t>0[01])(?<s>\\d{4})(?<e>\\d{4})(?<k>K?)")).Success)
        {
            int a = Int(m, "a"), b = Int(m, "b");
            int scale = m.Groups["k"].Value == "K" ? 1000 : 1;
            return a <= b && b < _n
                ? Download(Int(m, "s") * scale, Int(m, "e") * scale, Enumerable.Range(a, b - a + 1).ToArray(),
                    Int(m, "t") == 1, m.Groups["h"].Value == "H")
                : null;
        }
        if ((m = M(cmd, "IN\\? (?<c>\\d\\d)")).Success)
        {
            int first = Int(m, "c");
            if (first % 8 != 0 || first >= _n) return null;
            return $"CH {first:00} - {first + 7:00} : " + string.Join(" ",
                Enumerable.Range(first, 8).Select(i => _inputMode.GetValueOrDefault(i, "TTL_Hi")));
        }
        return null;
    }

    private int[] FirstEight => Enumerable.Range(0, 8).ToArray();

    private int[] All => Enumerable.Range(0, _n).ToArray();

    /// <summary>10 進は 10 桁、16 進はカウンタ 8 桁・タイマ 10 桁。区切りは空白。</summary>
    private string Read(IEnumerable<int> channels, bool timer, bool hex)
    {
        var values = channels.Select(i => Format(Value(i), hex ? 8 : 10, hex)).ToList();
        if (timer) values.Add(Format(TimerValue, 10, hex));
        return string.Join(" ", values);
    }

    private string Alarm(int channels)
    {
        ulong bits = 0;
        for (int i = 0; i < Math.Min(channels, _n); i++)
            if (_overflow[i]) bits |= 1UL << i;
        int digits = Math.Max(4, channels / 4);
        return "over" + bits.ToString("X" + digits, CultureInfo.InvariantCulture) + (_timerOverflow ? "TM" : "--");
    }

    private int Flags(int no)
    {
        int Over(int first, int count) =>
            Enumerable.Range(0, count).Sum(i => first + i < _n && _overflow[first + i] ? 1 << i : 0);
        return no switch
        {
            0 => Over(0, 4),
            1 => Over(4, 3),
            2 => (_overflow[PresetChannel] ? 0x08 : 0) | (_timerOverflow ? 0x10 : 0) | (_running ? 0x60 : 0),
            _ => (_collect == Collect.Gate ? 1 : 0) | (_collect == Collect.Timer ? 2 : 0) | (_collect == Collect.Edge ? 4 : 0),
        };
    }

    // ------------------------------------------------------------------
    // 設定・動作。全応答モードのときだけ OK / NG を返す (入力と信号の極性の設定は常に OK)。
    // ------------------------------------------------------------------
    private string? Control(string cmd)
    {
        if (AlwaysAnswered(cmd)) return "OK";
        if (cmd == "ALL_REP_EN")
        {
            _allReply = true;
            return "OK";
        }
        if (cmd == "ALL_REP_DS")
        {
            _allReply = false;
            return null;
        }
        bool ok = Operate(cmd) || SetPreset(cmd) || SetCollection(cmd) || SetMisc(cmd);
        return _allReply ? (ok ? "OK" : "NG") : null;
    }

    private bool AlwaysAnswered(string cmd)
    {
        Match m;
        if ((m = M(cmd, "(?<k>THI|T50|NIM) (?<c>ALL|\\d{1,2})")).Success)
        {
            string mode = m.Groups["k"].Value switch { "THI" => "TTL_Hi", "T50" => "TTL_50", _ => "NIM" };
            if (m.Groups["c"].Value == "ALL")
                for (int i = 0; i < _n; i++) _inputMode[i] = mode;
            else
            {
                int c = Int(m, "c");
                if (c % 2 != 0 || c >= _n) return false;
                _inputMode[c] = _inputMode[c + 1] = mode;
            }
            return true;
        }
        if ((m = M(cmd, "P(?<k>GATE|START|STOP|RUN)(?<v>[PN])")).Success)
        {
            _positive[m.Groups["k"].Value] = m.Groups["v"].Value == "P";
            return true;
        }
        return false;
    }

    private bool Operate(string cmd)
    {
        switch (cmd)
        {
            case "STRT": Start(); return true;
            case "STOP": Stop(); return true;
            case "CLAL": ClearAll(); return true;
            case "CLPC": Clear(PresetChannel); return true;
            case "CLTM": ClearTimer(); return true;
            case "ENTS": _stopMode = 'T'; return true;
            case "ENCS": _stopMode = 'C'; return true;
            case "DSAS": _stopMode = 'N'; return true;
            case "GATEIN_EN": _gateInput = true; return true;
            case "GATEIN_DS": _gateInput = false; return true;
        }
        var m = M(cmd, "CLCT(?<a>\\d\\d)(?<b>\\d\\d)?");
        if (!m.Success) return false;
        int a = Int(m, "a"), b = m.Groups["b"].Success ? Int(m, "b") : a;
        if (a > b || b >= _n) return false;
        for (int i = a; i <= b; i++) Clear(i);
        return true;
    }

    /// <summary>SCPR: Kcts, SCPRF: cts, STPR: ms, STPRF: us。</summary>
    private bool SetPreset(string cmd)
    {
        var m = M(cmd, "S(?<k>CPR|CPRF|TPR|TPRF)(?<v>\\d+)");
        if (!m.Success) return false;
        string k = m.Groups["k"].Value;
        long max = k switch { "CPR" => 4294967, "CPRF" => uint.MaxValue, "TPR" => TimerPresetMax / 1000, _ => TimerPresetMax };
        if (!Num(m.Groups["v"].Value, max, out long v)) return false;
        if (k == "CPR") _counterPreset = v * 1000;
        else if (k == "CPRF") _counterPreset = v;
        else if (k == "TPR") _timerPreset = v * 1000;
        else _timerPreset = v;
        return true;
    }

    private bool SetCollection(string cmd)
    {
        switch (cmd)
        {
            case "CLGSDN": _dataNo = 0; return true;
            case "CLGSAL": ClearData(); return true;
            case "GT_ACQ_DIF": _difference = true; return true;
            case "GT_ACQ_FUL": _difference = false; return true;
            case "GSTRT": StartCollection(Collect.Gate); return true;
            case "GESTRT": StartCollection(Collect.Edge); return true;
            case "GTSTRT": StartCollection(Collect.Timer); return true;
        }
        var m = M(cmd, "(?<k>GSDN|GSED|GTRUN|GTOFF)(?<v>\\d+)");
        if (!m.Success) return false;
        string k = m.Groups["k"].Value;
        if (!Num(m.Groups["v"].Value, k.StartsWith("GS", StringComparison.Ordinal) ? MaxData - 1 : uint.MaxValue, out long v))
            return false;
        if (k == "GSDN") _dataNo = (int)v;
        else if (k == "GSED") _endNo = (int)v;
        else if (k == "GTRUN") _gateRun = v;
        else _gateOff = v;
        return true;
    }

    private bool SetMisc(string cmd)
    {
        switch (cmd)
        {
            case "MIN10U_EN": _minimum10u = true; return true;
            case "MIN10U_DS": _minimum10u = false; return true;
            case "BKON": case "BKOFF": return true;
            case "REST":
                Stop();
                ClearAll();
                _gateInput = true;
                _difference = false;
                _dataNo = 0;
                return true;
        }
        if (M(cmd, "SD[UL](\\d\\d|TM|CP|TP)").Success) return true;      // LCD の表示
        Match m;
        if ((m = M(cmd, "(?<k>IPA|GTW|SNM)(?<v>\\d{3}_\\d{3}_\\d{3}_\\d{3})")).Success)
        {
            _lan[m.Groups["k"].Value] = m.Groups["v"].Value;    // 保持するだけで、待ち受けは変えない
            return true;
        }
        if ((m = M(cmd, "PRT ?(?<v>\\d{1,5})")).Success)
        {
            _lanPort = Int(m, "v");
            return true;
        }
        return false;
    }
}
