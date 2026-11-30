namespace Pm16c04Client;

// コマンド名の大文字小文字を区別しないための正規化。
internal sealed partial class Pm16c04App
{
    // ハンドラが解釈するコマンド名 (正規の綴り)。help 表のコマンド名も実行時に加える。
    private static readonly string[] KnownCommands =
    [
        "devact",
        "devsend",
        "DrawArc",
        "DrawArcREL",
        "DrawCircle",
        "DrawCircleREL",
        "DrawCircularCcw",
        "DrawCircularCcwREL",
        "DrawCircularCw",
        "DrawCircularCwREL",
        "DrawLine",
        "DrawLineREL",
        "flushdata",
        "flushdatatome",
        "GetAccRate",
        "GetAccRateCode",
        "GetAccRateList",
        "GetAutoChangeSpeed",
        "GetAutoChangeSpeedReady",
        "GetCancelBacklash",
        "GetChannelStatus",
        "GetCtlIsBusy",
        "GetDigitalCcwLs",
        "GetDigitalCwLs",
        "GetFunction",
        "GetFunctionStatus",
        "GetHighSpeed",
        "GetHomePosition",
        "GetHPMode",
        "GetHPOffset",
        "GetJogPulse",
        "GetLimits",
        "GetLowSpeed",
        "GetMiddleSpeed",
        "GetMotorList",
        "GetMotorName",
        "GetMotorNumber",
        "GetMotorSetup",
        "GetRomVersion",
        "GetSelected",
        "GetSpeedList",
        "GetSpeedSelected",
        "GetStatus",
        "GetStopMode",
        "GetTimingOutEnd",
        "GetTimingOutInterval",
        "GetTimingOutMode",
        "GetTimingOutReady",
        "GetTimingOutStart",
        "GetValue",
        "hello",
        "help",
        "IsBusy",
        "JogCcw",
        "JogCw",
        "Local",
        "Preset",
        "Remote",
        "ReScanHome",
        "ScanCcw",
        "ScanCcwConst",
        "ScanCcwHome",
        "ScanCw",
        "ScanCwConst",
        "ScanCwHome",
        "ScanHome",
        "Select",
        "SendRawCommand",
        "SetAccRate",
        "SetAutoChangeSpeed",
        "SetAutoChangeSpeedReady",
        "SetCancelBacklash",
        "SetDigitalCcwLs",
        "SetDigitalCwLs",
        "SetFunction",
        "SetHighSpeed",
        "SetHold",
        "SetHomePosition",
        "SetHPMode",
        "SetHPOffset",
        "SetJogPulse",
        "SetLimits",
        "SetLowSpeed",
        "SetMiddleSpeed",
        "SetMotorSetup",
        "SetSpeedCurrent",
        "SetStopMode",
        "SetTimingOutEnd",
        "SetTimingOutInterval",
        "SetTimingOutMode",
        "SetTimingOutReady",
        "SetTimingOutStart",
        "SetValue",
        "SetValueREL",
        "SpeedHigh",
        "SpeedLow",
        "SpeedMiddle",
        "Standby",
        "Stop",
        "StopEmergency",
        "SyncRun",
    ];

    private Dictionary<string, string>? _canonCommands;

    /// <summary>
    /// 先頭のコマンド名 (と "help コマンド名" の引数) を正規の綴りにそろえる。未知の語はそのまま。
    /// 返答に使うコマンド文字列は呼び出し側が元の文字列を保持する。
    /// </summary>
    private string CanonCommand(string mess)
    {
        if (_canonCommands == null)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in KnownCommands.Concat(_helpCntrl.Keys.Concat(_helpMotor.Keys))) d.TryAdd(c, c);
            _canonCommands = d;
        }

        string Fix(string word) => _canonCommands.TryGetValue(word, out var c) ? c : word;

        int sp = mess.IndexOfAny([' ', '	']);
        if (sp < 0) return Fix(mess);
        string head = Fix(mess[..sp]);
        string rest = mess[sp..];
        if (head == "help")
        {
            string t = rest.TrimStart();
            int e = t.IndexOfAny([' ', '	']);
            string arg = e < 0 ? t : t[..e];
            rest = rest[..(rest.Length - t.Length)] + Fix(arg) + (e < 0 ? "" : t[e..]);
        }
        return head + rest;
    }
}
