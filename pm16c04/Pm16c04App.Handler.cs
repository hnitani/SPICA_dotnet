using System.Globalization;
using System.Text.RegularExpressions;

namespace Pm16c04Client;

// STARS からのコマンド処理 (Perl 版 handler / Ctl_handler / Motor_handler)。
internal sealed partial class Pm16c04App
{
    // ------------------------------------------------------------------
    // 受信ハンドラ
    // ------------------------------------------------------------------
    private void Handler(string from, string to, string origMess)
    {
        // コマンド名は大文字小文字を区別しない。返答には受け取った文字列をそのまま使う
        string mess = CanonCommand(origMess);
        if (_debug) Console.WriteLine($"STARS RCV: {from}>{to} {origMess}");
        _error = "";
        _unconfirmed = false;

        string rt;
        string? mname = CheckMotorName(to);
        if (mess.Equals("getversion", StringComparison.OrdinalIgnoreCase) && (mname != null || to == _nodeName))
        {
            StarsSend($"{to}>{from} @{origMess} {Program.Version}");
            return;
        }
        if (mname != null) rt = MotorHandler(from, to, mname, mess);
        else if (to == _nodeName) rt = CtlHandler(from, to, mess);
        else
        {
            StarsSend($"@{origMess} Er: {to} is down.", from);
            return;
        }

        // 装置へ送っただけのコマンドは、装置が生きていなければ失敗にする (REST は装置が再起動する)
        if (!mess.StartsWith("SendRawCommand REST", StringComparison.OrdinalIgnoreCase) && !ConfirmDevice()) rt = "";

        // 応答
        if (mess.Length > 0 && (mess[0] == '_' || mess[0] == '@')) return;
        if (rt.Length == 0 && Regex.IsMatch(_error, "^(Er:|Ng:)")) StarsSend($"{to}>{from} @{origMess} {_error}");
        else if (rt.Length == 0) StarsSend($"{to}>{from} @{origMess} Er: {_error}");
        else StarsSend($"{to}>{from} @{origMess} {rt}");

        // 長く処理している間に定期処理の時刻を過ぎていたら実行する
        if (!_lost && Environment.TickCount64 - _elapsed >= _intervalTime)
        {
            if (_debug) Console.WriteLine("STARS INTERVAL_CALL");
            RunInterval();
        }
    }

    // 04X の 2 軸補間コマンド: (コマンド名, モード, 円弧系か)
    private static readonly (string name, string mode, bool extra)[] DrawCmds =
    [
        ("DrawLine", "ALN", false),
        ("DrawLineREL", "RLN", false),
        ("DrawCircularCw", "ACP", true),
        ("DrawCircularCcw", "ACN", true),
        ("DrawCircularCwREL", "RCP", true),
        ("DrawCircularCcwREL", "RCN", true),
        ("DrawArc", "AAC", true),
        ("DrawArcREL", "RAC", true),
        ("DrawCircle", "ACC", true),
        ("DrawCircleREL", "RCC", true),
    ];

    /// <summary>04X の Draw* コマンドなら実行して true。</summary>
    private bool TryDraw(string mess, out string rt)
    {
        rt = "";
        foreach (var (name, mode, extra) in DrawCmds)
        {
            string tail = @"\s(-?\d+)\s(-?\d+)" + (extra ? @"\s(-?\d+)\s(-?\d+)" : "") + "$";
            Match? m = Rx(mess, $@"^{name}\s(\d+)\s(\d+)" + tail);   // チャネル省略形
            if (m != null)
            {
                rt = CtlX2DriveAxis("", mode, m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value,
                                    extra ? m.Groups[5].Value : "", extra ? m.Groups[6].Value : "");
                return true;
            }
            m = Rx(mess, $@"^{name}\s(0|1|(?i:AB|CD))\s(\d+)\s(\d+)" + tail);   // チャネルセット指定
            if (m != null)
            {
                rt = CtlX2DriveAxis(m.Groups[1].Value, mode, m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value, m.Groups[5].Value,
                                    extra ? m.Groups[6].Value : "", extra ? m.Groups[7].Value : "");
                return true;
            }
        }
        return false;
    }

    // ------------------------------------------------------------------
    // コントローラ宛
    // ------------------------------------------------------------------
    private string CtlHandler(string from, string to, string mess)
    {
        string rt = "";
        Match? m;

        if (mess == "hello") rt = "@hello nice to meet you.";
        else if (mess == "help") rt = GetHelpList("Cntrl", null);
        else if ((m = Rx(mess, @"^help\s+(\S+)")) != null) rt = GetHelpList("Cntrl", m.Groups[1].Value);
        else if (mess == "GetMotorList") rt = string.Join(" ", _motorName);
        else if ((m = Rx(mess, @"^GetMotorName\s+(\d+)$")) != null) rt = Num2Name(ParseInt(m.Groups[1].Value));
        else if ((m = Rx(mess, @"^GetMotorNumber\s+(\S+)$")) != null)
        {
            int n = Name2Num(m.Groups[1].Value);
            rt = n == -1 ? "" : Str(n);
        }
        else if (mess == "GetSpeedList")
            rt = _px ? "Ng: Set number from 1 to 5000000 in PM16C-04X." : string.Join(" ", Speed);
        else if (mess == "GetAccRateList")
            rt = string.Join(" ", (_px ? RateX : Rate).Select(Fmt));
        else if (mess == "GetRomVersion") rt = GetRomVersion();
        else if (mess == "GetFunctionStatus") rt = CtlGetFunctionStatus();
        else if (mess == "GetFunction") {
            int function = CtlGetFunction();
            rt = function < 0 ? "" : Str(function);
        }
        else if ((m = Rx(mess, @"^SetFunction\s+(\d+)$")) != null) rt = CtlSetFunction(ParseInt(m.Groups[1].Value));
        else if (mess == "Remote") rt = CtlSetFunction(1);
        else if (mess == "Local") rt = CtlSetFunction(0);
        else if (mess == "SpeedLow") rt = CtlSpeed(0);
        else if (mess == "SpeedMiddle") rt = CtlSpeed(1);
        else if (mess == "SpeedHigh") rt = CtlSpeed(2);
        else if ((m = Rx(mess, @"^Select\s+((?i:[ABCD]))\s+(\d+)$")) != null)
            rt = _px ? CtlXSelectForce(m.Groups[1].Value, ParseInt(m.Groups[2].Value))
                     : CtlSelect(m.Groups[1].Value, ParseInt(m.Groups[2].Value));
        else if ((m = Rx(mess, @"^GetSelected\s+((?i:[ABCD]))$")) != null) rt = CtlGetSelectedStr(m.Groups[1].Value);
        else if ((m = Rx(mess, @"^GetValue\s+((?i:[ABCD]))$")) != null) rt = CtlGetValue(m.Groups[1].Value);
        else if ((m = Rx(mess, @"^SetValue\s+((?i:[ABCD]))\s+(-?\d+)$")) != null) rt = CtlSetValue(m.Groups[1].Value, m.Groups[2].Value, "ABS");
        else if ((m = Rx(mess, @"^SetValueREL\s+((?i:[ABCD]))\s+(-?\d+)$")) != null) rt = CtlSetValue(m.Groups[1].Value, m.Groups[2].Value, "REL");
        else if ((m = Rx(mess, @"^SetHold\s+((?i:[ABCD]))\s+(\d)$")) != null) rt = CtlSetHold(m.Groups[1].Value, ParseInt(m.Groups[2].Value));
        else if ((m = Rx(mess, @"^GetStatus\s+((?i:[ABCD]))$")) != null) rt = CtlGetStatus(m.Groups[1].Value);
        else if ((m = Rx(mess, @"^IsBusy\s+((?i:[ABCD]))$")) != null) rt = Str(CtlIsBusy(m.Groups[1].Value));
        else if (mess == "GetCtlIsBusy") rt = Str(CtlIsBusy(null));
        else if (mess == "Standby") rt = CtlStandby();
        else if (mess == "SyncRun") rt = CtlSyncRun();
        else if (mess == "Stop") rt = CtlStop(null, false);
        else if ((m = Rx(mess, @"^Stop\s+((?i:[ABCD]))$")) != null) rt = CtlStop(m.Groups[1].Value, false);
        else if (mess == "StopEmergency") rt = CtlStop(null, true);
        else if ((m = Rx(mess, @"^StopEmergency\s+((?i:[ABCD]))$")) != null) rt = CtlStop(m.Groups[1].Value, true);
        else if (mess == "flushdata") rt = FlushData(null);
        else if (mess == "flushdatatome") rt = FlushData(from);
        else if ((m = Rx(mess, @"^JogCw\s+((?i:[ABCD]))$")) != null) rt = CtlScan(m.Groups[1].Value, 8);
        else if ((m = Rx(mess, @"^JogCcw\s+((?i:[ABCD]))$")) != null) rt = CtlScan(m.Groups[1].Value, 9);
        else if ((m = Rx(mess, @"^ScanCw\s+((?i:[ABCD]))$")) != null) rt = CtlScan(m.Groups[1].Value, 0x0e);
        else if ((m = Rx(mess, @"^ScanCcw\s+((?i:[ABCD]))$")) != null) rt = CtlScan(m.Groups[1].Value, 0x0f);
        else if ((m = Rx(mess, @"^ScanCwConst\s+((?i:[ABCD]))$")) != null) rt = CtlScan(m.Groups[1].Value, 0x0c);
        else if ((m = Rx(mess, @"^ScanCcwConst\s+((?i:[ABCD]))$")) != null) rt = CtlScan(m.Groups[1].Value, 0x0d);
        else if ((m = Rx(mess, @"^ScanCwHome\s+((?i:[ABCD]))$")) != null) rt = CtlScan(m.Groups[1].Value, 0x1e);
        else if ((m = Rx(mess, @"^ScanCcwHome\s+((?i:[ABCD]))$")) != null) rt = CtlScan(m.Groups[1].Value, 0x1f);
        else if (_px && mess == "GetChannelStatus") rt = PmXGetSTS();
        else if (_px && TryDraw(mess, out string drawRt)) rt = drawRt;
        else if (_test && (m = Rx(mess, @"^devact\s(\S+)$")) != null)
        {
            DevWrite(m.Groups[1].Value);
            rt = DevRead();
        }
        else if (_test && (m = Rx(mess, @"^devsend\s(\S+)$")) != null)
        {
            DevWrite(m.Groups[1].Value);
            rt = "1";
        }
        else if (_rawEnable && (m = Rx(mess, @"^SendRawCommand\s(.*)$")) != null) rt = SendRawCommand(m.Groups[1].Value);
        else if ((m = Rx(mess, @"^(\S+)\s+(\d+)\s*(.*)$")) != null)
        {
            string cmd = m.Groups[3].Value.Length == 0 ? m.Groups[1].Value : $"{m.Groups[1].Value} {m.Groups[3].Value}";
            string name = Num2Name(ParseInt(m.Groups[2].Value));
            if (name.Length != 0) rt = MotorHandler(from, to, name, cmd);
            else _error = "Bad command or parameter";
        }
        else if (mess.Length > 0 && (mess[0] == '_' || mess[0] == '@')) return "";
        else _error = "Bad command or parameter";
        return rt;
    }

    // ------------------------------------------------------------------
    // モータ宛
    // ------------------------------------------------------------------
    private string MotorHandler(string from, string to, string mname, string mess)
    {
        string rt = "";
        int mn = Name2Num(mname);
        Match? m;

        if (mess == "hello") rt = "@hello nice to meet you.";
        else if (mess == "help") rt = GetHelpList(mname, null);
        else if ((m = Rx(mess, @"^help\s+(\S+)")) != null) rt = GetHelpList(mname, m.Groups[1].Value);
        else if (mess == "GetMotorNumber") rt = Str(mn);
        else if (mess == "GetSpeedList")
            rt = _px ? "Ng: Set number from 1 to 5000000 in PM16C-04X." : string.Join(" ", Speed);
        else if (mess == "GetAccRateList")
            rt = string.Join(" ", (_px ? RateX : Rate).Select(Fmt));
        else if (_px && mess == "SpeedLow") rt = MotorXSetSpeed(mn, "L");
        else if (_px && mess == "SpeedMiddle") rt = MotorXSetSpeed(mn, "M");
        else if (_px && mess == "SpeedHigh") rt = MotorXSetSpeed(mn, "H");
        else if (_px && mess == "GetSpeedSelected") rt = MotorXGetSpeedSelect(mn);
        else if (_px && (m = Rx(mess, @"^SetSpeedCurrent\s+(-?\d+)$")) != null) rt = MotorXChangeSpeed(mn, m.Groups[1].Value);
        else if (_px && (m = Rx(mess, @"^SetAutoChangeSpeed\s(\d+)\s((?i:END))$")) != null)
            rt = MotorXSetAutoChangeSpeed(mn, m.Groups[1].Value, m.Groups[2].Value);
        else if (_px && (m = Rx(mess, @"^SetAutoChangeSpeed\s(\d+)\s(\S+)\s(\S+)\s((?i:NOP|FST|SLW))$")) != null)
            rt = MotorXSetAutoChangeSpeed(mn, m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value);
        else if (_px && (m = Rx(mess, @"^SetAutoChangeSpeed\s(\d+)\s(\S+)\s(\S+)\s(\S+)\s(\S+)$")) != null)
            rt = MotorXSetAutoChangeSpeed(mn, m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value, m.Groups[5].Value);
        else if (_px && (m = Rx(mess, @"^GetAutoChangeSpeed\s(\d+)$")) != null) rt = MotorXGetAutoChangeSpeed(mn, m.Groups[1].Value);
        else if (_px && (m = Rx(mess, @"^SetAutoChangeSpeedReady\s(0|1)$")) != null) rt = MotorXSetAutoChangeSpeedReady(mn, m.Groups[1].Value);
        else if (_px && mess == "GetAutoChangeSpeedReady") rt = MotorXGetAutoChangeSpeedReady(mn);
        else if (mess == "GetAccRateCode") rt = MotorGetAccRateCode(mn);
        else if (mess == "GetSelected") rt = MotorGetSelected(mn);
        else if (mess == "GetValue") rt = MotorGetValue(mn);
        else if ((m = Rx(mess, @"^SetValue\s+(-?\d+)$")) != null) rt = MotorSetValue(mn, m.Groups[1].Value, "ABS");
        else if ((m = Rx(mess, @"^SetValueREL\s+(-?\d+)$")) != null) rt = MotorSetValue(mn, m.Groups[1].Value, "REL");
        else if (mess == "IsBusy") rt = Str(MotorIsBusy(mn));
        else if (mess == "Stop") rt = MotorStop(mn, false);
        else if (mess == "StopEmergency") rt = MotorStop(mn, true);
        else if (mess == "JogCw") rt = MotorScan(mn, 8);
        else if (mess == "JogCcw") rt = MotorScan(mn, 9);
        else if (mess == "ScanCw") rt = MotorScan(mn, 0x0e);
        else if (mess == "ScanCcw") rt = MotorScan(mn, 0x0f);
        else if (mess == "ScanCwConst") rt = MotorScan(mn, 0x0c);
        else if (mess == "ScanCcwConst") rt = MotorScan(mn, 0x0d);
        else if (mess == "ScanCwHome") rt = MotorScan(mn, 0x1e);
        else if (mess == "ScanCcwHome") rt = MotorScan(mn, 0x1f);
        else if (_px && mess == "ScanHome") rt = MotorXScanHome(mn, "FD");
        else if (_px && mess == "ReScanHome") rt = MotorXScanHome(mn, "GT");
        else if ((m = Rx(mess, @"^Preset\s+(-?\d+)$")) != null) rt = MotorPreset(mn, m.Groups[1].Value);
        else if (mess == "GetDigitalCwLs") rt = PmGetM3Bytes(mn, "3");
        else if ((m = Rx(mess, @"^SetDigitalCwLs\s+(-?\d+)$")) != null) rt = PmSetM3Bytes(mn, "3", m.Groups[1].Value);
        else if (mess == "GetDigitalCcwLs") rt = PmGetM3Bytes(mn, "6");
        else if ((m = Rx(mess, @"^SetDigitalCcwLs\s+(-?\d+)$")) != null) rt = PmSetM3Bytes(mn, "6", m.Groups[1].Value);
        else if (mess == "GetHighSpeed") rt = MotorGetSpeed(mn, "9");
        else if ((m = Rx(mess, @"^SetHighSpeed\s+(-?\d+)$")) != null) rt = PmSetSpeedCommon(mn, m.Groups[1].Value, "9");
        else if (mess == "GetMiddleSpeed") rt = MotorGetSpeed(mn, "A");
        else if ((m = Rx(mess, @"^SetMiddleSpeed\s+(-?\d+)$")) != null) rt = PmSetSpeedCommon(mn, m.Groups[1].Value, "A");
        else if (mess == "GetLowSpeed") rt = MotorGetSpeed(mn, "B");
        else if ((m = Rx(mess, @"^SetLowSpeed\s+(-?\d+)$")) != null) rt = PmSetSpeedCommon(mn, m.Groups[1].Value, "B");
        else if (mess == "GetAccRate") rt = MotorGetAccRate(mn);
        else if (_px && (m = Rx(mess, @"^SetAccRate\s+(-?\d+\.?\d*|-?\d*\.?\d+)$")) != null) rt = MotorXSetAccRate(mn, m.Groups[1].Value);
        else if (!_px && (m = Rx(mess, @"^SetAccRate\s+(-?\d+)$")) != null) rt = MotorSetAccRate(mn, m.Groups[1].Value);
        else if (mess == "GetLimits") rt = MotorGetLimits(mn);
        else if ((m = Rx(mess, @"^SetLimits\s+(-?\d+)$")) != null) rt = MotorSetLimits(mn, m.Groups[1].Value);
        else if (mess == "GetJogPulse") rt = MotorGetJogPulse(mn);
        else if ((m = Rx(mess, @"^SetJogPulse\s+(-?\d+)$")) != null) rt = MotorSetJogPulse(mn, m.Groups[1].Value);
        else if (mess == "GetCancelBacklash") rt = MotorGetCancelBacklash(mn);
        else if ((m = Rx(mess, @"^SetCancelBacklash\s+(-?\d+)$")) != null) rt = MotorSetCancelBacklash(mn, m.Groups[1].Value);
        else if (_px && mess == "GetMotorSetup") rt = MotorXGetMotorSettings(mn);
        else if (_px && (m = Rx(mess, @"^SetMotorSetup\s+(-?\d+)$")) != null) rt = MotorXSetMotorSettings(mn, m.Groups[1].Value);
        else if (_px && mess == "GetStopMode") rt = MotorXGetMotorStop(mn);
        else if (_px && (m = Rx(mess, @"^SetStopMode\s+(-?\d+)$")) != null) rt = MotorXSetMotorStop(mn, m.Groups[1].Value);
        else if (_px && (m = Rx(mess, @"^SetTimingOutMode\s+(\d+)$")) != null) rt = MotorXSetTimingOutSettings(mn, "M", m.Groups[1].Value);
        else if (_px && mess == "GetTimingOutMode") rt = MotorXGetTimingOutSettings(mn, "M");
        else if (_px && (m = Rx(mess, @"^SetTimingOutStart\s+(-?\d+)$")) != null) rt = MotorXSetTimingOutSettings(mn, "S", m.Groups[1].Value);
        else if (_px && mess == "GetTimingOutStart") rt = MotorXGetTimingOutSettings(mn, "S");
        else if (_px && (m = Rx(mess, @"^SetTimingOutEnd\s+(-?\d+)$")) != null) rt = MotorXSetTimingOutSettings(mn, "E", m.Groups[1].Value);
        else if (_px && mess == "GetTimingOutEnd") rt = MotorXGetTimingOutSettings(mn, "E");
        else if (_px && (m = Rx(mess, @"^SetTimingOutInterval\s+(-?\d+)$")) != null) rt = MotorXSetTimingOutSettings(mn, "I", m.Groups[1].Value);
        else if (_px && mess == "GetTimingOutInterval") rt = MotorXGetTimingOutSettings(mn, "I");
        else if (_px && Rx(mess, @"^SetTimingOutReady\s+1$") != null) rt = MotorXSetTimingOutReady(mn, 1);
        else if (_px && Rx(mess, @"^SetTimingOutReady\s+0$") != null) rt = MotorXSetTimingOutReady(mn, 0);
        else if (_px && mess == "GetTimingOutReady") rt = MotorXGetTimingOutReady(mn);
        else if (_px && mess == "GetHPMode") rt = MotorXGetHPSettings(mn);
        else if (_px && (m = Rx(mess, @"^SetHPMode\s+(\d+)$")) != null) rt = MotorXSetHPSettings(mn, m.Groups[1].Value);
        else if (_px && mess == "GetHomePosition") rt = MotorXGetHPValue(mn);
        else if (_px && (m = Rx(mess, @"^SetHomePosition\s+(-?\d+)$")) != null) rt = MotorXHPPreset(mn, m.Groups[1].Value);
        else if (_px && mess == "GetHPOffset") rt = MotorXGetHPOffset(mn);
        else if (_px && (m = Rx(mess, @"^SetHPOffset\s+(-?\d+)$")) != null) rt = MotorXSetHPOffset(mn, m.Groups[1].Value);
        else if (mess.Length > 0 && (mess[0] == '_' || mess[0] == '@')) return "";
        else _error = "Bad command or parameter";
        return rt;
    }
}
