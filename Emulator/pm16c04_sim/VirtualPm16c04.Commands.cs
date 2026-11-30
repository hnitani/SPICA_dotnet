using System.Globalization;
using System.Text.RegularExpressions;

namespace Pm16c04Sim;

// PM16C-04XD(L) で追加されたコマンド。チャネル番号 (0-F) を直接指定する。戻り値は応答 (null は応答なし)。
// 装置は設定・動作のコマンドには応答しない。受け付けないときは何もしない。
internal sealed partial class VirtualPm16c04
{
    private const int CommandErrorBit = 1;   // ERRF? の b0
    private const int BadAbsBit = 4;         // ERRF? の b2

    private int _errors;
    private int _lcdBrightness = 100;
    private string _rom = "FROM0";

    private static Match M(string cmd, string pattern) => Regex.Match(cmd, "^(?:" + pattern + @")\z");

    private static int Hex(Match m, string group = "c") => Convert.ToInt32(m.Groups[group].Value, 16);

    private static bool Num(string s, long min, long max, out long v) =>
        long.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out v) && v >= min && v <= max;

    private string? Execute(string cmd)
    {
        if (cmd == "VER?") return _version;
        if (Legacy(cmd, out string? reply)) return reply;
        if (_isX)
        {
            if (Query(cmd) is { } answer) return answer;
            if (Control(cmd)) return null;
        }
        _errors |= CommandErrorBit;
        return null;
    }

    // ------------------------------------------------------------------
    // 問い合わせ (リモート / ローカルによらず応答する)
    // ------------------------------------------------------------------
    private string? Query(string cmd)
    {
        switch (cmd)
        {
            case "VERH?": return _hardwareVersion;
            case "STS?": return Status();
            case "STQ?": return $"{RemoteFlag}{Enumerable.Range(0, 4).Count(i => !At(i).Busy)}";
            case "LS?": return Selected + string.Concat(_pos.Select(p => LimitBits(_m[p]).ToString("X")));
            case "HDSTLS?":
                return Selected + string.Concat(_pos.Select(p => LimitBits(_m[p], soft: false).ToString("X")))
                       + string.Concat(_pos.Select(p => LimitBits(_m[p], hard: false).ToString("X")));
            case "SPDAL?":
                return Selected + "/" + string.Join("/", _pos.Select(p => _m[p]).Select(
                    m => m.SpeedSel + Digits(m.Busy ? 0 : SelectedSpeed(m), 7)));
            case "PAUSE?": return _pause ? "ON" : "OFF";
            case "SETCH?": return Selected;
            case "SRQ?G": return Flags(m => m.GpibSrq);
            case "RS_SRQ?G": return Flags(m => m.RsSrq);
            case "LN_SRQ?G": return Flags(m => m.Srq != null);
            case "LCDB?": return $"LCD BRIGHT {_lcdBrightness}";
            case "FROM?": return _rom;
            case "ERRF?": return _errors.ToString("X2");
            case "ERR?":
                return (_errors & 1) != 0 ? "COMMAND ERROR" : (_errors & 2) != 0 ? "MCC06 BUSY ERROR"
                    : (_errors & BadAbsBit) != 0 ? "BAD ABS COMMAND" : "NO ERROR";
            case "CHCMNT?a": return string.Join(" ", _m.Select(m => m.Comment));
        }

        Match m;
        if ((m = M(cmd, "STS(?<c>[0-9A-F])\\?")).Success) return ChannelStatus(Hex(m));
        if ((m = M(cmd, "PS\\?(?<c>[0-9A-F])")).Success) return Signed(Current(_m[Hex(m)]));
        if ((m = M(cmd, "(?<d>[FB])L\\?(?<c>[0-9A-F])")).Success)
            return Signed(m.Groups["d"].Value == "F" ? _m[Hex(m)].DigitalCw : _m[Hex(m)].DigitalCcw);
        if ((m = M(cmd, "B\\?(?<c>[0-9A-F])")).Success) return Signed(_m[Hex(m)].Backlash, 4);
        if ((m = M(cmd, "SPD\\?(?<c>[0-9A-F])")).Success) return _m[Hex(m)].SpeedSel + "SPD";
        if ((m = M(cmd, "SPD(?<s>[HML])\\?(?<c>[0-9A-F])")).Success)
        {
            var mt = _m[Hex(m)];
            return Digits(m.Groups["s"].Value switch { "H" => mt.SpeedH, "M" => mt.SpeedM, _ => mt.SpeedL }, 6);
        }
        if ((m = M(cmd, "STOPMD(?<c>[0-9A-F])\\?")).Success) return _m[Hex(m)].StopMode;
        if ((m = M(cmd, "(?<k>SRQ|RS_SRQ|LN_SRQ)\\?(?<c>[0-9A-F])")).Success)
        {
            var mt = _m[Hex(m)];
            bool on = m.Groups["k"].Value switch { "SRQ" => mt.GpibSrq, "RS_SRQ" => mt.RsSrq, _ => mt.Srq != null };
            return on ? "1" : "0";
        }
        if ((m = M(cmd, "TMG(?<k>[MSEIR])\\?(?<c>[0-9A-F])")).Success)
        {
            var mt = _m[Hex(m)];
            return m.Groups["k"].Value switch
            {
                "M" => mt.TimingMode,
                "S" => Signed(mt.TimingStart),
                "E" => Signed(mt.TimingEnd),
                "I" => Digits(mt.TimingInterval, 7),
                _ => mt.TimingReady ? "YES" : "NO",
            };
        }
        if ((m = M(cmd, "(?<k>SETMT|SETLS|SETHP|STOPMD|SHPF|SHP|RTE|SETJG|SABS|SREL|SPRS|SBKL|SACT|HOLDTM|HOLD|ACSP|CHCMNT)"
                        + "\\?(?<c>[0-9A-F])")).Success)
        {
            var mt = _m[Hex(m)];
            return m.Groups["k"].Value switch
            {
                "SETMT" => mt.Setup,
                "SETLS" => mt.LsSetup,
                "SETHP" => mt.HpMode,
                "STOPMD" => mt.StopMode,
                "SHPF" => Digits(mt.HomeOffset, 4),
                "SHP" => mt.HomeData is { } p ? Signed(p) : "NO H.P",
                "RTE" => Digits(mt.RateCode, 3),
                "SETJG" => Digits(mt.JogPulse, 4),
                "SABS" => Signed(mt.LocalAbs),
                "SREL" => Signed(mt.LocalRel),
                "SPRS" => Signed(mt.LocalPreset),
                "SBKL" => mt.LocalBacklash ? "EN" : "DS",
                "SACT" => mt.LocalActive ? "1" : "0",
                "HOLDTM" => Digits(mt.HoldTime, 3) + "ms",
                "HOLD" => mt.Hold,
                "ACSP" => mt.AcsReady ? "ready" : "not ready",
                _ => mt.Comment,
            };
        }
        if ((m = M(cmd, "ACS\\?(?<c>[0-9A-F])(?<n>\\d{3})")).Success)
        {
            var mt = _m[Hex(m)];
            int no = int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture);
            string data = mt.Acs.TryGetValue(no, out var d) ? d : "END";
            return $"{m.Groups["c"].Value}{m.Groups["n"].Value}/{data}";
        }
        return null;
    }

    private string Flags(Func<Motor, bool> on) =>
        Enumerable.Range(0, Channels).Where(i => on(_m[i])).Sum(i => 1 << i).ToString("X4");

    // ------------------------------------------------------------------
    // 設定・動作。知らないコマンドは false。
    // ------------------------------------------------------------------
    private bool Control(string cmd) => AlwaysAccepted(cmd) || RemoteOnly(cmd);

    /// <summary>リモート / ローカルによらず受け付けるもの。</summary>
    private bool AlwaysAccepted(string cmd)
    {
        switch (cmd)
        {
            case "REM":
            case "LOC":
                SetRemote(cmd == "REM");
                return true;
            case "ASSTP": HaltAll(StopCause.Slow); return true;
            case "AESTP": HaltAll(StopCause.Fast); return true;
            case "SRQG0": foreach (var x in _m) x.GpibSrq = false; return true;
            case "RS_SRQG0": foreach (var x in _m) x.RsSrq = false; return true;
            case "LN_SRQG0": foreach (var x in _m) x.Srq = null; return true;
            case "ERRC": _errors = 0; return true;
        }
        Match m;
        if ((m = M(cmd, "(?<k>[SE])STP(?<c>[0-9A-F])")).Success)
        {
            Halt(Hex(m), m.Groups["k"].Value == "S" ? StopCause.Slow : StopCause.Fast);
            return true;
        }
        if ((m = M(cmd, "(?<k>SRQ|RS_SRQ|LN_SRQ)(?<c>[0-9A-F])(?<v>[01])")).Success)
        {
            var mt = _m[Hex(m)];
            bool on = m.Groups["v"].Value == "1";
            if (m.Groups["k"].Value == "SRQ") mt.GpibSrq = on;
            else if (m.Groups["k"].Value == "RS_SRQ") mt.RsSrq = on;
            else mt.Srq = on ? _source : null;
            return true;
        }
        if ((m = M(cmd, "ERRC(?<v>[0-2])")).Success)
        {
            _errors &= ~(1 << Hex(m, "v"));
            return true;
        }
        return false;
    }

    private void SetRemote(bool remote)
    {
        if (!_m.Any(x => x.Busy)) _remote = remote;    // 全モータが停止している間だけ変えられる
    }

    /// <summary>リモートのときだけ有効なもの。ローカルでは何もしない。</summary>
    private bool RemoteOnly(string cmd)
    {
        switch (cmd)
        {
            case "PAUSE ON":
            case "PAUSE OFF":
                if (_remote) SetPause(cmd == "PAUSE ON");
                return true;
            case "LCD_DISP T":
            case "LCD_DISP C":
                return true;
            case "FROM0":
            case "FROM1":
                if (_remote) _rom = cmd;
                return true;
        }

        Match m;
        if ((m = M(cmd, "SETCH(?<v>[0-9A-F-]{4})")).Success)
        {
            SetChannels(m.Groups["v"].Value);
            return true;
        }
        if ((m = M(cmd, "LCDB (?<v>\\d{1,3})")).Success)
        {
            if (_remote && Num(m.Groups["v"].Value, 1, 100, out long v)) _lcdBrightness = (int)v;
            return true;
        }
        return Motion(cmd) || Interpolation(cmd) || Settings(cmd);
    }

    /// <summary>SETCHabcd: コントローラ A-D のチャネルを一度に指定する ("-" は変えない)。</summary>
    private void SetChannels(string value)
    {
        var next = _pos.Select((cur, i) => value[i] == '-' ? cur : Convert.ToInt32(value[i].ToString(), 16)).ToArray();
        if (!_remote || next.Distinct().Count() != 4) return;
        for (int i = 0; i < 4; i++)
            if (next[i] != _pos[i] && (At(i).Busy || _m[next[i]].Busy)) return;
        next.CopyTo(_pos, 0);
    }

    private bool Motion(string cmd)
    {
        Match m;
        if ((m = M(cmd, "(?<k>ABS|REL)(?<c>[0-9A-F])(?<b>[BS]?)(?<v>[+-]?\\d+)")).Success)
        {
            if (!_remote) return true;
            int ch = Hex(m);
            bool abs = m.Groups["k"].Value == "ABS";
            if (!Num(m.Groups["v"].Value, -_posLimit, _posLimit, out long v))
                _errors |= m.Groups["b"].Value.Length > 0 ? BadAbsBit : CommandErrorBit;
            else Move(ch, abs ? v : _m[ch].Position + v);
            return true;
        }
        if ((m = M(cmd, "(?<k>JOG|SCANH|CSCAN|SCAN)(?<d>[PN])(?<c>[0-9A-F])")).Success)
        {
            if (!_remote) return true;
            int ch = Hex(m);
            int sign = m.Groups["d"].Value == "P" ? 1 : -1;
            switch (m.Groups["k"].Value)
            {
                case "JOG": Jog(ch, sign); break;
                case "SCANH": ScanToHome(ch, sign); break;
                default: Scan(ch, sign); break;
            }
            return true;
        }
        if ((m = M(cmd, "(?<k>FDHP|GTHP)(?<c>[0-9A-F])")).Success)
        {
            if (!_remote) return true;
            if (m.Groups["k"].Value == "FDHP") FindHome(Hex(m));
            else ReturnHome(Hex(m));
            return true;
        }
        if ((m = M(cmd, "SPC(?<c>[0-9A-F])(?<v>\\d+)")).Success)
        {
            if (_remote && Num(m.Groups["v"].Value, 1, MaxSpeed, out long v)) ChangeSpeed(_m[Hex(m)], v);
            return true;
        }
        return false;
    }

    private bool Settings(string cmd)
    {
        Match m;
        // 速度の選択 (値なし) と設定 (値あり)
        if ((m = M(cmd, "SPD(?<s>[HML])(?<c>[0-9A-F])(?<v>\\d*)")).Success)
        {
            var mt = _m[Hex(m)];
            char s = m.Groups["s"].Value[0];
            if (m.Groups["v"].Value.Length == 0) Set(mt, () => mt.SpeedSel = s);
            else if (Num(m.Groups["v"].Value, 1, MaxSpeed, out long v)) Set(mt, () => SetSpeed(mt, s, (int)v));
            return true;
        }
        if ((m = M(cmd, "PS(?<c>[0-9A-F])(?<v>[+-]?\\d+)")).Success)
        {
            var mt = _m[Hex(m)];
            if (Num(m.Groups["v"].Value, -_posLimit, _posLimit, out long v)) Set(mt, () => mt.Position = v);
            return true;
        }
        if ((m = M(cmd, "(?<d>[FB])L(?<c>[0-9A-F])(?<v>[+-]?\\d+)")).Success)
        {
            var mt = _m[Hex(m)];
            bool cw = m.Groups["d"].Value == "F";
            if (Num(m.Groups["v"].Value, -_posLimit, _posLimit, out long v))
                Set(mt, () => { if (cw) mt.DigitalCw = v; else mt.DigitalCcw = v; });
            return true;
        }
        if ((m = M(cmd, "HOLD(?<c>[0-9A-F])(?<v>ON|OFF)")).Success)
        {
            var mt = _m[Hex(m)];
            string v = m.Groups["v"].Value;
            Set(mt, () => mt.Hold = v);
            return true;
        }
        if ((m = M(cmd, "SBKL(?<c>[0-9A-F]) (?<v>EN|DS)")).Success)
        {
            var mt = _m[Hex(m)];
            bool on = m.Groups["v"].Value == "EN";
            Set(mt, () => mt.LocalBacklash = on);
            return true;
        }
        if ((m = M(cmd, "CHCMNT(?<c>[0-9A-F]) (?<v>.{1,3})")).Success)
        {
            var mt = _m[Hex(m)];
            string v = m.Groups["v"].Value;
            Set(mt, () => mt.Comment = v);
            return true;
        }
        if ((m = M(cmd, "(?<k>SETMT|SETLS|SETHP|STOPMD)(?<c>[0-9A-F])(?<v>\\d+)")).Success)
        {
            var mt = _m[Hex(m)];
            string k = m.Groups["k"].Value, v = m.Groups["v"].Value;
            if (v.Length != (k switch { "SETLS" => 8, "STOPMD" => 2, _ => 4 })) return false;
            Set(mt, () =>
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
            return true;
        }
        if ((m = M(cmd, "(?<k>SHPF|SHP|RTE|SETJG|SABS|SREL|SPRS|SACT|HOLDTM)(?<c>[0-9A-F])(?<v>[+-]?\\d+)")).Success)
        {
            string k = m.Groups["k"].Value;
            (long min, long max) = k switch
            {
                "SHPF" or "SETJG" => (0L, 9999L),
                "RTE" => (0L, 115L),
                "SACT" => (0L, 1L),
                "HOLDTM" => (50L, 500L),
                _ => (-_posLimit, _posLimit),
            };
            if (!Num(m.Groups["v"].Value, min, max, out long v)) return true;
            var mt = _m[Hex(m)];
            Set(mt, () =>
            {
                switch (k)
                {
                    case "SHPF": mt.HomeOffset = (int)v; break;
                    case "SHP": mt.HomeData = v; break;
                    case "RTE": mt.RateCode = (int)v; break;
                    case "SETJG": mt.JogPulse = (int)v; break;
                    case "SABS": mt.LocalAbs = v; break;
                    case "SREL": mt.LocalRel = v; break;
                    case "SPRS": mt.LocalPreset = v; break;
                    case "SACT": mt.LocalActive = v == 1; break;
                    default: mt.HoldTime = (int)v; break;
                }
            });
            return true;
        }
        return TimingAndAutoChange(cmd);
    }

    /// <summary>タイミング出力とオートチェンジスピード。値を保持するだけで、信号の出力や速度の変更はしない。</summary>
    private bool TimingAndAutoChange(string cmd)
    {
        Match m;
        if ((m = M(cmd, "TMGM(?<c>[0-9A-F])(?<v>[0-5])")).Success)
        {
            var mt = _m[Hex(m)];
            string v = m.Groups["v"].Value;
            Set(mt, () => mt.TimingMode = v);
            return true;
        }
        if ((m = M(cmd, "TMG(?<k>[SEI])(?<c>[0-9A-F])(?<v>[+-]?\\d+)")).Success)
        {
            string k = m.Groups["k"].Value;
            if (!Num(m.Groups["v"].Value, k == "I" ? 0 : -_posLimit, _posLimit, out long v)) return true;
            var mt = _m[Hex(m)];
            Set(mt, () =>
            {
                if (k == "S") mt.TimingStart = v;
                else if (k == "E") mt.TimingEnd = v;
                else mt.TimingInterval = v;
            });
            return true;
        }
        if ((m = M(cmd, "TMG(?<k>[RC])(?<c>[0-9A-F])")).Success)
        {
            var mt = _m[Hex(m)];
            bool ready = m.Groups["k"].Value == "R";
            Set(mt, () => mt.TimingReady = ready);
            return true;
        }
        if ((m = M(cmd, "ACS(?<k>[PC])(?<c>[0-9A-F])")).Success)
        {
            var mt = _m[Hex(m)];
            bool ready = m.Groups["k"].Value == "P";
            // 終わりの END が無いデータは準備できない
            Set(mt, () => mt.AcsReady = ready && mt.Acs.Values.Contains("END"));
            return true;
        }
        if ((m = M(cmd, "ACS(?<c>[0-9A-F])(?<n>\\d{3})/(?<v>.+)")).Success)
        {
            var mt = _m[Hex(m)];
            int no = int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture);
            // 読み返すときは、数値を 6 桁にそろえる
            string v = string.Join("/", m.Groups["v"].Value.TrimEnd('/').Split('/').Select(
                s => long.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long n)
                    ? n.ToString("D6", CultureInfo.InvariantCulture) : s));
            if (no <= 127) Set(mt, () => { mt.Acs[no] = v; mt.AcsReady = false; });
            return true;
        }
        return false;
    }

    private static void SetSpeed(Motor m, char select, int speed)
    {
        if (select == 'H') m.SpeedH = speed;
        else if (select == 'M') m.SpeedM = speed;
        else m.SpeedL = speed;
    }

    /// <summary>停止中かつリモートのときだけ設定を変える。</summary>
    private void Set(Motor m, Action apply)
    {
        if (_remote && !m.Busy) apply();
    }
}
