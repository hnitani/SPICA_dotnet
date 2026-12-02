using System.Globalization;
using System.Text.RegularExpressions;

namespace Pm16c04Sim;

// PM16C-02N / -04 / -04S と互換の旧コマンド。多くはコントローラ A-D を指定する。
// PM16C-04 の設定のときは、このコマンド (と VER?) だけを受け付ける。
internal sealed partial class VirtualPm16c04
{
    private static readonly string[] PositionCommands = ["S30", "S31", "S38", "S39"];

    /// <summary>S4xy / S5xy の速度コードが表す速度 (pps)。</summary>
    private static readonly int[] SpeedTable =
    [
        5, 10, 25, 50, 75, 100, 150, 200, 250, 300,
        350, 400, 450, 500, 550, 600, 650, 700, 750, 800,
        900, 1000, 1100, 1200, 1300, 1400, 1500, 1600, 1700, 1800,
        1900, 2000, 2100, 2200, 2300, 2400, 2500, 2600, 2700, 2800,
        2900, 3000, 3100, 3200, 3300, 3400, 3500, 3600, 3700, 3800,
        3900, 4000, 4100, 4200, 4300, 4400, 4500, 4600, 4700, 4800,
        4900, 5000, 5100, 5200, 5300, 5400, 5500, 5600, 5700, 5800,
        5900, 6000, 6100, 6200, 6300, 6400, 6500, 6600, 6700, 6800,
        6900, 7000, 7100, 7200, 7300, 7400, 7500, 7600, 7700, 7800,
        7900, 8000, 8200, 8400, 8600, 8800, 9000, 9200, 9400, 9600,
        9800, 10000, 10200, 10400, 10600, 10800, 11010, 11210, 11410, 11600,
        11800, 11990, 12200, 12400, 12600, 12790, 12990, 13200, 13400, 13620,
        13810, 14000, 14200, 14400, 14620, 14830, 15010, 15200, 15390, 15580,
        15770, 15970, 16180, 16400, 16610, 16830, 17060, 17240, 17420, 17600,
        17800, 17990, 18180, 18380, 18660, 18940, 19230, 19530, 19840, 20160,
        20500, 20830, 21190, 21550, 21930, 22320, 22730, 23150, 23590, 24040,
        24510, 25000, 25510, 26040, 26600, 27170, 27620, 28090, 28570, 29070,
        29590, 30120, 30680, 31250, 31850, 32470, 33110, 33780, 34480, 35210,
        35970, 36500, 37040, 37600, 38170, 38760, 39370, 40000,
    ];

    /// <summary>旧コマンドなら実行して true。reply は応答 (null は応答なし)。</summary>
    private bool Legacy(string cmd, out string? reply)
    {
        reply = null;
        switch (cmd)
        {
            case "S1R": SetRemote(true); return true;
            case "S1L": SetRemote(false); return true;
            case "S10": reply = "R" + Selected; return true;
            case "S14": reply = "R00"; return true;                       // GP-IB の SRQ フラグ
            case "S6": reply = _remote ? "R0800" : "R0000"; return true;   // b11: リモート
            case "S34": case "S35": case "S36":
                char s = cmd == "S34" ? 'L' : cmd == "S35" ? 'M' : 'H';
                foreach (var x in _m) Set(x, () => x.SpeedSel = s);
                return true;
        }
        return LegacyPosition(cmd, ref reply) || LegacyData(cmd, ref reply) || LegacyBacklash(cmd, ref reply)
               || LegacyChannel(cmd, ref reply);
    }

    // ---- コントローラ A-D を指定するコマンド ----
    private bool LegacyPosition(string cmd, ref string? reply)
    {
        Match m;
        // 位置 (S20 S22 S24 S26。末尾の D は 10 進) と状態 (S21 S23 S25 S27)
        if ((m = M(cmd, "S2(?<c>[0246])(?<d>D?)")).Success)
        {
            long p = Current(At(Hex(m) / 2));
            reply = m.Groups["d"].Value.Length > 0 ? Signed(p) : "R" + Hex24(p);
            return true;
        }
        if ((m = M(cmd, "S2(?<c>[1357])")).Success)
        {
            reply = "R" + MotorBits(At(Hex(m) / 2)).ToString("X2");
            return true;
        }
        // チャネルの選択
        if ((m = M(cmd, "S1(?<p>[1256])(?<c>[0-9A-F])")).Success)
        {
            int position = m.Groups["p"].Value switch { "1" => 0, "2" => 1, "5" => 2, _ => 3 };
            if (_remote) Select(position, Hex(m));
            return true;
        }
        if (M(cmd, "S13[0-9A-F]{2}").Success) return true;               // GP-IB の SRQ 指定
        // 2 バイトのコマンド
        if ((m = M(cmd, "(?<p>S3[0189])(?<v>0[89C-F]|1[6-9EF]|40|80)")).Success)
        {
            TwoByte(Array.IndexOf(PositionCommands, m.Groups["p"].Value), m.Groups["v"].Value);
            return true;
        }
        // 位置を指定する移動。16 進 (10/11: 定速の相対/絶対, 12/13: 相対/絶対) と 10 進 (A: 絶対, R: 相対)
        if ((m = M(cmd, "S3(?<p>[23AB])(?<x>[0-9A-F]{6})(?<k>1[0-3])B?")).Success)
        {
            string k = m.Groups["k"].Value;
            IndexMove(m.Groups["p"].Value, Signed24(m.Groups["x"].Value), absolute: k is "11" or "13");
            return true;
        }
        if ((m = M(cmd, "S3(?<p>[23AB])(?<k>[AR])(?<v>[+-]?\\d+)B?")).Success)
        {
            if (Num(m.Groups["v"].Value, -_posLimit, _posLimit, out long v))
                IndexMove(m.Groups["p"].Value, v, absolute: m.Groups["k"].Value == "A");
            return true;
        }
        // 原点検出 (FHPA-D) と原点への復帰 (RTHPA-D)
        if ((m = M(cmd, "(?<k>FHP|RTHP)(?<p>[ABCD])")).Success)
        {
            if (!_remote) return true;
            int ch = _pos[m.Groups["p"].Value[0] - 'A'];
            if (m.Groups["k"].Value == "FHP") FindHome(ch);
            else ReturnHome(ch);
            return true;
        }
        return false;
    }

    private void TwoByte(int position, string code)
    {
        int ch = _pos[position];
        var m = _m[ch];
        // 停止はローカルでも受け付ける
        if (code == "40") { Halt(ch, StopCause.Slow); return; }
        if (code == "80") { Halt(ch, StopCause.Fast); return; }
        if (!_remote) return;
        switch (code)
        {
            case "08": Jog(ch, 1); break;
            case "09": Jog(ch, -1); break;
            case "0C": case "0E": Scan(ch, 1); break;
            case "0D": case "0F": Scan(ch, -1); break;
            case "16": SetPause(true); break;
            case "17": SetPause(false); break;
            case "18": Set(m, () => m.Hold = "OFF"); break;
            case "19": Set(m, () => m.Hold = "ON"); break;
            case "1E": ScanToHome(ch, 1); break;
            case "1F": ScanToHome(ch, -1); break;
        }
    }

    private void IndexMove(string positionCode, long value, bool absolute)
    {
        if (!_remote) return;
        int ch = _pos[positionCode switch { "2" => 0, "3" => 1, "A" => 2, _ => 3 }];
        Move(ch, absolute ? value : _m[ch].Position + value);
    }

    // ---- チャネルのデータ (S4: 読み出し, S5: 書き込み) ----
    private bool LegacyData(string cmd, ref string? reply)
    {
        Match m;
        if ((m = M(cmd, "S4(?<c>[0-9A-F])(?<k>PS|FL|BL)")).Success)
        {
            var mt = _m[Hex(m)];
            reply = Signed(m.Groups["k"].Value switch { "PS" => Current(mt), "FL" => mt.DigitalCw, _ => mt.DigitalCcw });
            return true;
        }
        if ((m = M(cmd, "S4(?<c>[0-9A-F])(?<a>[0-9A-F])")).Success)
        {
            var mt = _m[Hex(m)];
            int a = Hex(m, "a");
            reply = "R" + string.Concat(Enumerable.Range(a, 3).Select(i => ReadByte(mt, i).ToString("X2")));
            return true;
        }
        if ((m = M(cmd, "S5(?<c>[0-9A-F])(?<k>PS|FL|BL)(?<v>[+-]?\\d+)")).Success)
        {
            var mt = _m[Hex(m)];
            string k = m.Groups["k"].Value;
            if (Num(m.Groups["v"].Value, -_posLimit, _posLimit, out long v))
                Set(mt, () =>
                {
                    if (k == "PS") mt.Position = v;
                    else if (k == "FL") mt.DigitalCw = v;
                    else mt.DigitalCcw = v;
                });
            return true;
        }
        if ((m = M(cmd, "S5(?<c>[0-9A-F])(?<a>[0-9A-F])(?<v>[0-9A-F]{2})")).Success)
        {
            var mt = _m[Hex(m)];
            int a = Hex(m, "a"), v = Hex(m, "v");
            Set(mt, () => WriteByte(mt, a, v));
            return true;
        }
        return false;
    }

    // アドレス 0-2: 位置, 3-5: CW デジタルリミット, 6-8: CCW デジタルリミット (いずれも 24 ビット),
    // 9/A/B: High/Middle/Low の速度コード, C: 加減速レートコード, D: LS の設定, E-F: ジョグパルス
    private static int ReadByte(Motor m, int address)
    {
        if (address <= 8)
        {
            long v = (address / 3) switch { 0 => Current(m), 1 => m.DigitalCw, _ => m.DigitalCcw };
            return (int)(v >> (8 * (2 - address % 3))) & 0xFF;
        }
        return address switch
        {
            9 => SpeedCode(m.SpeedH),
            0xA => SpeedCode(m.SpeedM),
            0xB => SpeedCode(m.SpeedL),
            0xC => m.RateCode,
            0xD => m.LsByte,
            0xE => (m.JogPulse >> 8) & 0xFF,
            0xF => m.JogPulse & 0xFF,
            _ => 0,
        };
    }

    private void WriteByte(Motor m, int address, int value)
    {
        // 24 ビットの値の 1 バイトを書き換える
        static long Replace(long v, int index, int b)
        {
            int shift = 8 * (2 - index);
            long u = (v & 0xFFFFFF & ~(0xFFL << shift)) | ((long)b << shift);
            return (u & 0x800000) != 0 ? u - 0x1000000 : u;
        }

        if (address <= 2) m.Position = Replace(m.Position, address, value);
        else if (address <= 5) m.DigitalCw = Replace(m.DigitalCw, address - 3, value);
        else if (address <= 8) m.DigitalCcw = Replace(m.DigitalCcw, address - 6, value);
        else if (address <= 0xB)
        {
            if (value >= SpeedTable.Length) return;
            SetSpeed(m, address == 9 ? 'H' : address == 0xA ? 'M' : 'L', SpeedTable[value]);
        }
        else if (address == 0xC) m.RateCode = value;
        else if (address == 0xD) m.LsByte = value;
        else if (address == 0xE) m.JogPulse = (value << 8) | (m.JogPulse & 0xFF);
        else m.JogPulse = (m.JogPulse & 0xFF00) | value;
    }

    private static int SpeedCode(int speed)
    {
        int code = Array.IndexOf(SpeedTable, speed);
        return code >= 0 ? code : Math.Max(0, Array.FindLastIndex(SpeedTable, s => s <= speed));
    }

    // ---- バックラッシュ ----
    private bool LegacyBacklash(string cmd, ref string? reply)
    {
        Match m;
        if ((m = M(cmd, "B(?<c>[0-9A-F])(?<h>H?)\\?")).Success)
        {
            int v = _m[Hex(m)].Backlash;
            reply = m.Groups["h"].Value.Length > 0 ? "R" + (v & 0xFFFF).ToString("X4") : Signed(v, 4);
            return true;
        }
        if ((m = M(cmd, "B(?<c>[0-9A-F])(?<v>[+-]\\d{1,4})")).Success)
        {
            var mt = _m[Hex(m)];
            int v = int.Parse(m.Groups["v"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
            Set(mt, () => mt.Backlash = v);
            return true;
        }
        if ((m = M(cmd, "B(?<c>[0-9A-F])(?<v>[0-9A-F]{4})")).Success)
        {
            var mt = _m[Hex(m)];
            int v = unchecked((short)Hex(m, "v"));
            if (Math.Abs(v) <= 9999) Set(mt, () => mt.Backlash = v);
            return true;
        }
        return false;
    }

    // ---- チャネル番号を指定する旧コマンド ----
    private bool LegacyChannel(string cmd, ref string? reply)
    {
        Match m;
        if ((m = M(cmd, "(?<k>G|GF|HP|SPH|SPM|SPL)\\?(?<c>[0-9A-F])")).Success)
        {
            var mt = _m[Hex(m)];
            reply = m.Groups["k"].Value switch
            {
                "G" => "R" + Convert.ToInt32(mt.HpMode, 2).ToString("X2"),
                "GF" => "R" + Digits(mt.HomeOffset, 4),
                "HP" => Signed(mt.HomeData ?? 0),
                "SPH" => "R" + Digits(mt.SpeedH, 5),
                "SPM" => "R" + Digits(mt.SpeedM, 5),
                _ => "R" + Digits(mt.SpeedL, 5),
            };
            return true;
        }
        if ((m = M(cmd, "D(?<d>[PN])(?<c>[0-9A-F])")).Success)          // 自動原点検出の開始方向
        {
            var mt = _m[Hex(m)];
            char d = m.Groups["d"].Value == "P" ? '0' : '1';
            Set(mt, () => mt.HpMode = mt.HpMode[..3] + d);
            return true;
        }
        if ((m = M(cmd, "GF(?<c>[0-9A-F])(?<v>\\d{1,4})")).Success)
        {
            var mt = _m[Hex(m)];
            int v = int.Parse(m.Groups["v"].Value, CultureInfo.InvariantCulture);
            Set(mt, () => mt.HomeOffset = v);
            return true;
        }
        if ((m = M(cmd, "SP(?<s>[HML])(?<c>[0-9A-F])(?<v>\\d{1,5})")).Success)
        {
            var mt = _m[Hex(m)];
            char s = m.Groups["s"].Value[0];
            if (Num(m.Groups["v"].Value, 1, MaxSpeed, out long v)) Set(mt, () => SetSpeed(mt, s, (int)v));
            return true;
        }
        // 移動中の速度変更。PM16C-04X では SPCx が新コマンドの書式と同じなので、そちらで処理する
        if (!_isX && (m = M(cmd, "SPC(?<c>[0-9A-F])(?<v>\\d{1,5})")).Success)
        {
            if (_remote && Num(m.Groups["v"].Value, 1, MaxSpeed, out long v)) ChangeSpeed(_m[Hex(m)], v);
            return true;
        }
        return false;
    }

    private static string Hex24(long v) => (v & 0xFFFFFF).ToString("X6", CultureInfo.InvariantCulture);

    private static long Signed24(string hex)
    {
        long v = Convert.ToInt64(hex, 16);
        return (v & 0x800000) != 0 ? v - 0x1000000 : v;
    }
}
