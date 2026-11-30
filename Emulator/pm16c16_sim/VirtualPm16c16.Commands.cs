using System.Globalization;
using System.Text.RegularExpressions;

namespace Pm16c16Sim;

// 装置コマンドの解釈。戻り値は応答 (null は応答なし)。
internal sealed partial class VirtualPm16c16
{
    private const string Ok = "OK";
    private const string Ng = "NG";
    private const string ParameterError = "PARAMETER ERROR";
    private const string CommandError = "COMMAND ERROR";

    private static Match M(string cmd, string pattern) => Regex.Match(cmd, "^(?:" + pattern + @")\z");

    private static int Ch(Match m) => Convert.ToInt32(m.Groups["c"].Value, 16);

    private static bool Num(string s, long min, long max, out long v) =>
        long.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out v) && v >= min && v <= max;

    /// <summary>設定・動作コマンドの応答。全応答モードでなければ何も返さない。</summary>
    private string? Done(string result) => _allRep ? result : null;

    private string? Execute(string cmd) => Query(cmd) ?? Control(cmd);

    // ------------------------------------------------------------------
    // 問い合わせ (必ず応答する)
    // ------------------------------------------------------------------
    private string? Query(string cmd)
    {
        switch (cmd)
        {
            case "VER?": return _version;
            case "VERH?": return "HD-VER 111111";
            case "STS?": return DisplayStatus();
            case "STS_16?":
                return string.Concat(_m.Select(Direction)) + "/" + string.Concat(_m.Select(m => MotorBits(m).ToString("X2")));
            case "PS_16?": return string.Join("/", _m.Select(m => Pos(Current(m))));
            case "LS_16?": return string.Concat(_m.Select(m => LimitBits(m).ToString("X")));
            case "LS_16?H": return string.Concat(_m.Select(m => LimitBits(m, soft: false).ToString("X")));
            case "LS_16?S": return string.Concat(_m.Select(m => LimitBits(m, hard: false).ToString("X")));
            case "PAUSE?": return _pause ? "ON" : "OFF";
            case "ALL_REP?": return _allRep ? "EN" : "DS";
            case "TMGFX?": return _timingFixed ? "EN" : "DS";
            case "TMGCH?": return _timingChannels;
            case "SETCH?": return _display;
            case "LN_SRQ?G":
                return Enumerable.Range(0, Channels).Where(i => _m[i].Srq != null).Sum(i => 1 << i).ToString("X4");
        }

        Match m;
        if ((m = M(cmd, "STS(?<c>[0-9A-F])\\?")).Success) return Status(Ch(m));
        if ((m = M(cmd, "PS\\?(?<c>[0-9A-F])")).Success) return Pos(Current(_m[Ch(m)]));
        if ((m = M(cmd, "LN_SRQ\\?(?<c>[0-9A-F])")).Success) return _m[Ch(m)].Srq != null ? "1" : "0";
        if ((m = M(cmd, "B(?<c>[0-9A-F])\\?")).Success) return Pos(_m[Ch(m)].Backlash, 4);
        if ((m = M(cmd, "SPD\\?(?<c>[0-9A-F])")).Success) return _m[Ch(m)].SpeedSel + "SPD";
        if ((m = M(cmd, "SPD(?<s>[HML])\\?(?<c>[0-9A-F])")).Success)
        {
            var mt = _m[Ch(m)];
            int v = m.Groups["s"].Value switch { "H" => mt.SpeedH, "M" => mt.SpeedM, _ => mt.SpeedL };
            return v.ToString("D6", CultureInfo.InvariantCulture);
        }
        if ((m = M(cmd, "(?<d>[FB])L\\?(?<c>[0-9A-F])")).Success)
            return Pos(m.Groups["d"].Value == "F" ? _m[Ch(m)].DigitalCw : _m[Ch(m)].DigitalCcw, 7);
        if ((m = M(cmd, "TMG(?<k>[MSEIR])\\?(?<c>[0-9A-F])")).Success)
        {
            var mt = _m[Ch(m)];
            return m.Groups["k"].Value switch
            {
                "M" => mt.TimingMode,
                "S" => Pos(mt.TimingStart, 7),
                "E" => Pos(mt.TimingEnd, 7),
                "I" => mt.TimingInterval.ToString("D8", CultureInfo.InvariantCulture),
                _ => mt.TimingReady ? "READY" : "NOT READY",
            };
        }
        if ((m = M(cmd, "(?<k>HOLD|SETMT|SETLS|SETHP|STOPMD|SHP|SHPF|RTE|SETJG|ACSP)\\?(?<c>[0-9A-F])")).Success)
        {
            var mt = _m[Ch(m)];
            return m.Groups["k"].Value switch
            {
                "HOLD" => mt.Hold,
                "SETMT" => mt.Setup,
                "SETLS" => mt.LsSetup,
                "SETHP" => mt.HpMode,
                "STOPMD" => mt.StopMode,
                "SHP" => mt.HomeData is { } p ? Pos(p, 7) : "NO H.P",
                "SHPF" => mt.HomeOffset.ToString("D4", CultureInfo.InvariantCulture),
                "RTE" => mt.RateCode.ToString("D3", CultureInfo.InvariantCulture),
                "SETJG" => mt.JogPulse.ToString("D4", CultureInfo.InvariantCulture),
                _ => mt.AcsReady ? "READY" : "NOT READY",
            };
        }
        // オートチェンジスピード (PM16C-16A には無いが、pm16c16 のコマンドを試せるように保持する)
        if ((m = M(cmd, "ACS\\?(?<c>[0-9A-F])(?<n>\\d{3})")).Success)
        {
            var mt = _m[Ch(m)];
            int no = int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture);
            string data = mt.Acs.TryGetValue(no, out var d) ? d : "END";
            return $"{m.Groups["c"].Value}{m.Groups["n"].Value}/{data}";
        }
        return null;
    }

    // ------------------------------------------------------------------
    // 設定・動作
    // ------------------------------------------------------------------
    private string? Control(string cmd)
    {
        // リモート / ローカルによらず受け付けるもの
        switch (cmd)
        {
            case "REM":
            case "LOC":
                if (_m.Any(x => x.Moving)) return Done(Ng);
                _remote = cmd == "REM";
                return Done(Ok);
            case "ASSTP":
            case "AESTP":
                _held.Clear();
                for (int i = 0; i < Channels; i++) Halt(i, cmd == "ASSTP" ? StopCause.Slow : StopCause.Fast);
                return Done(Ok);
            case "ALL_REP EN": case "ALL_REP_EN": _allRep = true; return Ok;
            case "ALL_REP DS": case "ALL_REP_DS": _allRep = false; return null;
        }
        Match m;
        if ((m = M(cmd, "(?<k>[SE])STP(?<c>[0-9A-F])")).Success)
        {
            Halt(Ch(m), m.Groups["k"].Value == "S" ? StopCause.Slow : StopCause.Fast);
            return Done(Ok);
        }
        if ((m = M(cmd, "LN_SRQG0")).Success)
        {
            foreach (var x in _m) x.Srq = null;
            return Done(Ok);
        }
        if ((m = M(cmd, "LN_SRQ(?<c>[0-9A-F])(?<v>[01])")).Success)
        {
            _m[Ch(m)].Srq = m.Groups["v"].Value == "1" ? _source : null;
            return Done(Ok);
        }

        string? result = RemoteOnly(cmd);
        if (result == null) return Done(CommandError);
        return Done(_remote ? result : Ng);
    }

    /// <summary>リモート時だけ有効なコマンド。知らないコマンドは null。ローカル時は何も変えない。</summary>
    private string? RemoteOnly(string cmd)
    {
        Match m;
        switch (cmd)
        {
            case "PAUSE ON":
                if (_remote) _pause = true;
                return Ok;
            case "PAUSE OFF":
                if (_remote)
                {
                    _pause = false;
                    foreach (var start in _held) start();
                    _held.Clear();
                }
                return Ok;
            case "TMGFX EN":
            case "TMGFX DS":
                if (_m.Any(x => x.Moving)) return Ng;
                if (_remote) _timingFixed = cmd.EndsWith("EN", StringComparison.Ordinal);
                return Ok;
        }

        if ((m = M(cmd, "(?<k>SETCH|TMGCH)(?<v>[0-9A-F-]{4})")).Success)
        {
            bool display = m.Groups["k"].Value == "SETCH";
            string cur = display ? _display : _timingChannels;
            string val = string.Concat(m.Groups["v"].Value.Select((c, i) => c == '-' ? cur[i] : c));
            if (val.Distinct().Count() != 4) return ParameterError;
            if (_remote)
            {
                if (display) _display = val;
                else _timingChannels = val;
            }
            return Ok;
        }

        // ---- 移動 ----
        if ((m = M(cmd, "(?<k>ABS|REL)(?<c>[0-9A-F])[BS]?(?<v>[+-]?\\d+)")).Success)
        {
            if (!Num(m.Groups["v"].Value, -PosLimit, PosLimit, out long v)) return ParameterError;
            if (!_remote) return Ng;
            int ch = Ch(m);
            return Move(ch, m.Groups["k"].Value == "ABS" ? v : _m[ch].Position + v) ? Ok : Ng;
        }
        if ((m = M(cmd, "(?<k>JOG|SCAN|CSCAN|SCANH)(?<d>[PN])(?<c>[0-9A-F])")).Success)
        {
            if (!_remote) return Ng;
            int ch = Ch(m);
            var mt = _m[ch];
            long sign = m.Groups["d"].Value == "P" ? 1 : -1;
            long target = sign * PosLimit;
            bool home = false;
            if (m.Groups["k"].Value == "JOG") target = mt.Position + sign;
            else if (m.Groups["k"].Value == "SCANH" && (mt.Home - mt.Position) * sign > 0)
            {
                target = mt.Home;                // 進行方向に原点センサがあればそこで止まる
                home = true;
            }
            return Move(ch, target, home) ? Ok : Ng;
        }
        if ((m = M(cmd, "(?<k>FDHP|GTHP)(?<c>[0-9A-F])")).Success)
        {
            if (!_remote) return Ng;
            int ch = Ch(m);
            if (m.Groups["k"].Value == "GTHP" && _m[ch].HomeData == null) return Ng;
            return Move(ch, _m[ch].Home, homeSearch: true) ? Ok : Ng;
        }
        if ((m = M(cmd, "SPC(?<c>[0-9A-F])(?<v>\\d+)")).Success)
        {
            if (!Num(m.Groups["v"].Value, 1, MaxSpeed, out long v)) return ParameterError;
            var mt = _m[Ch(m)];
            if (!_remote || !mt.Moving) return Ng;
            long now = Current(mt);              // 現在位置から新しい速度で移動し直す
            mt.From = now;
            mt.StartTick = System.Diagnostics.Stopwatch.GetTimestamp();
            mt.Speed = v;
            return Ok;
        }

        // ---- 設定 ----
        if ((m = M(cmd, "SPD(?<s>[HML])(?<c>[0-9A-F])(?<v>\\d*)")).Success)
        {
            var mt = _m[Ch(m)];
            char s = m.Groups["s"].Value[0];
            if (m.Groups["v"].Value.Length == 0) return Set(mt, () => mt.SpeedSel = s);
            if (!Num(m.Groups["v"].Value, 1, MaxSpeed, out long v)) return ParameterError;
            return Set(mt, () =>
            {
                if (s == 'H') mt.SpeedH = (int)v;
                else if (s == 'M') mt.SpeedM = (int)v;
                else mt.SpeedL = (int)v;
            });
        }
        if ((m = M(cmd, "PS(?<c>[0-9A-F])(?<v>[+-]?\\d+)")).Success)
        {
            if (!Num(m.Groups["v"].Value, -PosLimit, PosLimit, out long v)) return ParameterError;
            var mt = _m[Ch(m)];
            return Set(mt, () => mt.Position = v);
        }
        if ((m = M(cmd, "B(?<c>[0-9A-F])(?<v>[+-]?\\d+)")).Success)
        {
            if (!Num(m.Groups["v"].Value, -99999, 99999, out long v)) return ParameterError;
            var mt = _m[Ch(m)];
            return Set(mt, () => mt.Backlash = (int)v);
        }
        if ((m = M(cmd, "HOLD(?<c>[0-9A-F])(?<v>ON|OFF)")).Success)
        {
            var mt = _m[Ch(m)];
            string v = m.Groups["v"].Value;
            return Set(mt, () => mt.Hold = v);
        }
        if ((m = M(cmd, "(?<k>SETMT|SETLS|SETHP|STOPMD)(?<c>[0-9A-F])(?<v>\\d+)")).Success)
        {
            var mt = _m[Ch(m)];
            string k = m.Groups["k"].Value, v = m.Groups["v"].Value;
            int len = k switch { "SETLS" => 8, "STOPMD" => 2, _ => 4 };
            if (v.Length != len) return ParameterError;
            return Set(mt, () =>
            {
                if (k == "SETMT") mt.Setup = v;
                else if (k == "SETLS") mt.LsSetup = v;
                else if (k == "STOPMD") mt.StopMode = v;
                else
                {
                    mt.HpMode = v;
                    if (v[1] == '0') mt.HomeData = null;
                }
            });
        }
        if ((m = M(cmd, "(?<d>[FB])L(?<c>[0-9A-F])(?<v>[+-]?\\d+)")).Success)
        {
            if (!Num(m.Groups["v"].Value, -PosLimit, PosLimit, out long v)) return ParameterError;
            var mt = _m[Ch(m)];
            bool cw = m.Groups["d"].Value == "F";
            return Set(mt, () => { if (cw) mt.DigitalCw = v; else mt.DigitalCcw = v; });
        }
        if ((m = M(cmd, "(?<k>SHPF|SHP|RTE|SETJG)(?<c>[0-9A-F])(?<v>[+-]?\\d+)")).Success)
        {
            string k = m.Groups["k"].Value;
            (long min, long max) = k switch
            {
                "SHPF" => (0L, 99999L),
                "RTE" => (0L, 115L),
                "SETJG" => (1L, 99999L),
                _ => (-PosLimit, PosLimit),
            };
            if (!Num(m.Groups["v"].Value, min, max, out long v)) return ParameterError;
            var mt = _m[Ch(m)];
            return Set(mt, () =>
            {
                if (k == "SHPF") mt.HomeOffset = (int)v;
                else if (k == "RTE") mt.RateCode = (int)v;
                else if (k == "SETJG") mt.JogPulse = (int)v;
                else mt.HomeData = v;
            });
        }

        // ---- タイミング出力 (値を保持するだけで信号は出さない) ----
        if ((m = M(cmd, "TMGM(?<c>[0-9A-F])(?<v>[0-9A])")).Success)
        {
            var mt = _m[Ch(m)];
            string v = m.Groups["v"].Value;
            return Set(mt, () => mt.TimingMode = v);
        }
        if ((m = M(cmd, "TMG(?<k>[SEI])(?<c>[0-9A-F])(?<v>[+-]?\\d+)")).Success)
        {
            string k = m.Groups["k"].Value;
            if (!Num(m.Groups["v"].Value, k == "I" ? 1 : -PosLimit, PosLimit, out long v)) return ParameterError;
            var mt = _m[Ch(m)];
            return Set(mt, () =>
            {
                if (k == "S") mt.TimingStart = v;
                else if (k == "E") mt.TimingEnd = v;
                else mt.TimingInterval = v;
            });
        }
        if ((m = M(cmd, "TMG(?<k>[RC])(?<c>[0-9A-F])")).Success)
        {
            var mt = _m[Ch(m)];
            bool ready = m.Groups["k"].Value == "R";
            return Set(mt, () => mt.TimingReady = ready);
        }

        // ---- オートチェンジスピード (値を保持するだけで速度は変えない) ----
        if ((m = M(cmd, "ACS(?<k>[PC])(?<c>[0-9A-F])")).Success)
        {
            var mt = _m[Ch(m)];
            bool ready = m.Groups["k"].Value == "P";
            return Set(mt, () => mt.AcsReady = ready);
        }
        if ((m = M(cmd, "ACS(?<c>[0-9A-F])(?<n>\\d{3})/(?<v>.+)")).Success)
        {
            var mt = _m[Ch(m)];
            int no = int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture);
            string v = m.Groups["v"].Value;
            return Set(mt, () => mt.Acs[no] = v);
        }
        return null;
    }

    /// <summary>停止中かつリモートのときだけ設定を変える。</summary>
    private string Set(Motor m, Action apply)
    {
        if (!_remote || m.Moving) return Ng;
        apply();
        return Ok;
    }
}
