using System.Globalization;
using System.Text.RegularExpressions;

namespace Pm16c16Client;

/// <summary>
/// VER? の応答 (ファームウェア情報)。"版 日付 機種名" の形。
/// PM16C-16 は "1.19 23-09-28 PM16C-16"、PM16C-16A は版の前に V が付き "V1.00 25-08-10 PM16C-16A"。
/// </summary>
internal sealed class FirmwareInfo
{
    /// <summary>加速レートコード表 (Python の str() と同じ表記)。</summary>
    private static readonly string[] AccRateText = BuildAccRateText();

    private static string[] BuildAccRateText()
    {
        const string src =
            "1000,  910,  820,  750,  680,  620,  560,  510,  470,  430,  390,  360,  330,  300,  270,  240,  220,  200,  180,  160, 150, 130, 120, 110, 100,   91,   82,   75,   68,   62,   56,   51,   47,   43,   39,   36,   33,   30,   27,   24,   22,   20,   18,   16,  15,  13,  12,  11,  10" +
            ",  9.1,  8.2,  7.5,  6.8,  6.2,  5.6,  5.1,  4.7,  4.3,  3.9,  3.6,  3.3,  3.0,  2.7,  2.4,  2.2,  2.0,  1.8,  1.6, 1.5, 1.3, 1.2, 1.1, 1.0, 0.91, 0.82, 0.75, 0.68, 0.62, 0.56, 0.51, 0.47, 0.43, 0.39, 0.36, 0.33, 0.30, 0.27, 0.24, 0.22, 0.20, 0.18, 0.16,0.15,0.13,0.12,0.11,0.10,0.091,0.082,0.075,0.068,0.062,0.056,0.051,0.047,0.043,0.039,0.036,0.033,0.030,0.027,0.024,0.022,0.020,0.018,0.016";
        var list = new List<string>();
        foreach (var t in src.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (t.Contains('.'))
            {
                // Python の str(float) と同じ: 最短表記で、整数値なら ".0" を付ける
                double d = double.Parse(t, CultureInfo.InvariantCulture);
                string s = d.ToString("R", CultureInfo.InvariantCulture);
                if (!s.Contains('.') && !s.Contains('E')) s += ".0";
                list.Add(s);
            }
            else list.Add(t);
        }
        return list.ToArray();
    }

    public bool VersionDetected;
    public string Version;
    public double VersionNo;
    public string VersionDate = "";
    public string DeviceName = "";
    public int NumberOfChannel = 16;
    public bool HasError = true;
    public string Error = "Uninitialized";
    public bool IsPm16c16;

    public long PositionMax = 2147483647;
    public long PositionMin = -2147483647;
    public long SpeedMax = 5000000;
    public long SpeedMin = 1;

    private readonly Dictionary<string, bool> _supported = new()
    {
        ["VERH"] = false,
        ["ALL_REP"] = false,
        ["TMGFX"] = false,
    };

    /// <summary>加速レートの表記 (コード順)。</summary>
    public IReadOnlyList<string> AccRateCodeText => AccRateText;

    /// <summary>加速レートの数値 (コード順)。</summary>
    public double AccRateValue(int code) => double.Parse(AccRateText[code], CultureInfo.InvariantCulture);

    public int AccRateCount => AccRateText.Length;

    public FirmwareInfo(string versionStr)
    {
        Version = versionStr;
        var m = Regex.Match(versionStr, @"^(\S+)\s+(\S+)\s+(\S+)\z");
        if (m.Success)
        {
            string number = Regex.Replace(m.Groups[1].Value, @"^[Vv](?=\d)", "");
            if (double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out double no))
            {
                VersionNo = no;
                VersionDate = m.Groups[2].Value;
                DeviceName = m.Groups[3].Value;
                if (Regex.IsMatch(DeviceName, "^PM16C-16"))
                {
                    IsPm16c16 = true;
                    VersionDetected = true;
                    HasError = false;
                }
                else
                {
                    VersionDetected = false;
                    HasError = true;
                    Error = $"Unexpected version reply.('{versionStr}'). ";
                }
            }
            else Error = $"Unexpected version reply.('{versionStr}'). ";
        }
        else Error = $"Unexpected version reply.('{versionStr}'). ";

        if (IsPm16c16)
        {
            _supported["VERH"] = true;
            _supported["ALL_REP"] = true;
            // PM16C-16 は版 1.01 以降。PM16C-16A は版番号が改めて 1.00 から始まり、最初の版から使える
            if (VersionNo >= 1.01 || DeviceName.StartsWith("PM16C-16A", StringComparison.Ordinal)) _supported["TMGFX"] = true;
        }
    }

    public bool IsCommandSupported(string command)
    {
        if (command.Length == 0) return false;
        return _supported.TryGetValue(command, out var b) ? b : true;
    }

    public void SetCommandSupported(string command, bool b)
    {
        if (command.Length > 0) _supported[command] = b;
    }
}

/// <summary>VERH? の応答 (ハードウェア情報)。</summary>
internal sealed class HardwareInfo
{
    public bool VersionDetected;
    public string HardwareVersion;
    public double HardwareVersionNo;
    public bool HasError = true;
    public string Error = "Uninitialized";

    public HardwareInfo(string hwVersionStr)
    {
        HardwareVersion = hwVersionStr;
        string up = hwVersionStr.ToUpperInvariant();
        var m = Regex.Match(up, @"^HD-VER\s(\d+)\z");
        if (!m.Success) m = Regex.Match(up, @"^HD-VER\.(\d+)\z");
        if (m.Success)
        {
            VersionDetected = true;
            HardwareVersionNo = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            HasError = false;
        }
        else Error = $"Hardware version reply error ('{hwVersionStr}'). Unexpected reply format.";
    }
}

/// <summary>STS(x)? の応答 (チャネル状態)。</summary>
internal sealed class ChannelStatus
{
    public bool StatusDetected;
    public string Status;
    public int ChannelNo;
    public string RL = "-";
    public string PSN = "-";
    public string LS = "-";
    public string MT = "-";
    public long Position;
    public string BusyStatus = "-";
    public string HoldOffStatus = "-";
    public string HoldOnStatus = "-";
    public string LimitStatus = "-";
    public bool HasError = true;
    public string Error = "Uninitialized";

    public ChannelStatus(string statusStr)
    {
        Status = statusStr;
        var m = Regex.Match(statusStr, @"^([RL])(\S)(\S)(\S)(\S\S)(.+)\z");
        if (!m.Success)
        {
            Error = $"Unexpected version reply.('{statusStr}'). ";
            return;
        }
        try
        {
            RL = m.Groups[1].Value;
            ChannelNo = Convert.ToInt32(m.Groups[2].Value, 16);
            PSN = m.Groups[3].Value;
            LS = m.Groups[4].Value;
            MT = m.Groups[5].Value;
            Position = long.Parse(m.Groups[6].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
            BusyStatus = (Convert.ToInt32(MT, 16) & 0x1).ToString(CultureInfo.InvariantCulture);
            int ls = Convert.ToInt32(LS, 16);
            HoldOffStatus = ((ls & 0b1000) >> 3).ToString(CultureInfo.InvariantCulture);
            HoldOnStatus = (((ls & 0b1000) >> 3) ^ 0x1).ToString(CultureInfo.InvariantCulture);
            LimitStatus = (ls & 0b0111).ToString(CultureInfo.InvariantCulture);
            StatusDetected = true;
            HasError = false;
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException)
        {
            Error = $"Unexpected version reply.('{statusStr}'). ";
        }
    }
}
