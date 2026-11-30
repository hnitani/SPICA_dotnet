namespace NctxClient;

// コマンド名の大文字小文字を区別しないための正規化。
internal sealed partial class NctxApp
{
    // ハンドラが解釈するコマンド名 (正規の綴り)。help 表のコマンド名も実行時に加える。
    private static readonly string[] KnownCommands =
    [
        "CLGSAL",
        "CounterReset",
        "CountStart",
        "devact",
        "devsend",
        "flushdata",
        "flushdatatome",
        "GateSyncDataReset",
        "GateSyncEdgeModeStart",
        "GateSyncGateModeStart",
        "GateSyncGateTimerModeStart",
        "GateSyncStartAddressReset",
        "GetAllControllerNodeNameList",
        "GetAllCounterNodeNameList",
        "GetAllCounterTopNodeNameList",
        "GetAllNodeNameList",
        "GetControllerNumber",
        "GetCounterList",
        "GetCounterName",
        "GetCounterNodeName",
        "GetCounterNodeNameList",
        "GetCounterNumber",
        "GetCounterNumberByNodeName",
        "GetCountPreset",
        "GetCountPresetK",
        "GetDeviceType",
        "GetGateEnable",
        "GetGateSyncData",
        "GetGateSyncDataAddressFromTo",
        "GetGateSyncDataChannelFromToAddressFromTo",
        "GetGateSyncDataMode",
        "GetGateSyncEndAddress",
        "GetGateSyncGateTimerOffTime",
        "GetGateSyncGateTimerOnTime",
        "GetGateSyncHexData",
        "GetGateSyncHexDataAddressFromTo",
        "GetGateSyncHexDataChannelFromToAddressFromTo",
        "GetGateSyncStartAddress",
        "GetGateSyncStatus",
        "GetGateSyncStatusFlg",
        "GetHardwareVersion",
        "GetInternalMonitorEnable",
        "GetReadValueFormat",
        "GetRomVersion",
        "GetStopMode",
        "GetTimerPreset",
        "GetTimerPresetK",
        "GetValue",
        "GetValuePresetCounter",
        "GetValueTimer",
        "hello",
        "help",
        "IsBusy",
        "IsInternalMonitorEnable",
        "IsOverflow",
        "IsOverflowPresetCounter",
        "IsOverflowTimer",
        "PresetCounterReset",
        "SendRawCommand",
        "SetCountPreset",
        "SetCountPresetK",
        "SetGateEnable",
        "SetGateSyncEndAddress",
        "SetGateSyncGateTimerOffTime",
        "SetGateSyncGateTimerOnTime",
        "SetGateSyncStartAddress",
        "SetInternalMonitorEnable",
        "SetStopMode",
        "SetTimerPreset",
        "SetTimerPresetK",
        "Stop",
        "TimerReset",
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
            foreach (var c in KnownCommands.Concat(_help.Values.SelectMany(t => t.Keys))) d.TryAdd(c, c);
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
