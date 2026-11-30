using System.Globalization;
using System.Text.RegularExpressions;

namespace Pm16c16Client;

// STARS コマンド → 装置コマンドの表 (旧 _command_config)。
internal sealed partial class Pm16cDevice
{
    private static DeviceCommand Cmd(string tag, string help, bool helpOnly = false, bool global = false, bool reference = true,
        bool motion = false, int argnum = 0, string? reply = null, bool allowBusy = true, bool? allowLocal = null,
        CheckFunc? check = null, PostFunc? post = null, string globalTag = "")
    {
        return new DeviceCommand
        {
            CommandTag = tag,
            IsHelpOnly = helpOnly,
            IsChannelCommand = true,
            IsGlobalCommand = global,
            IsReferenceCommand = reference,
            IsMotionCommand = motion,
            IsAllowBusy = allowBusy,
            IsAllowLocal = allowLocal ?? reference,
            ReplyTag = string.IsNullOrEmpty(reply) ? null : reply,
            ArgNum = argnum,
            IsCheckArgNum = argnum >= 0,
            Check = check,
            Post = post,
            HelpString = help,
        };
    }

    private bool ConfigCommands()
    {
        if (Fw == null) return false;
        var ctl = new Dictionary<string, DeviceCommand>(StringComparer.Ordinal);
        var cha = new Dictionary<string, DeviceCommand>(StringComparer.Ordinal);

        // ---- コントローラ
        ctl["Remote"] = Cmd("REM", "Remote mode change.", global: true, reference: false, allowBusy: false, allowLocal: true, post: PostSetCommand);
        ctl["Local"] = Cmd("LOC", "Local mode change.", global: true, reference: false, allowBusy: false, allowLocal: true, post: PostSetCommand);
        ctl["SetFunction"] = Cmd("-", "Change remote/local mode. (0:local 1:remote)", global: true, reference: false, allowBusy: false, allowLocal: true, argnum: 1, check: CheckSetRemLocByArg, post: PostSetCommand);
        ctl["Standby"] = Cmd("PAUSE ON", "Send before motion start for synchronous start of multi channels.", global: true, reference: false, allowBusy: false);
        ctl["SyncRun"] = Cmd("PAUSE OFF", "Send after motion start for synchronous start of multi channels.", global: true, reference: false);
        ctl["Stop"] = Cmd("ASSTP", "Stop all moving motors.", global: true, reference: false, allowLocal: true);
        ctl["StopEmergency"] = Cmd("AESTP", "Fast stop all moving motors.", global: true, reference: false, allowLocal: true);

        ctl["GetFunction"] = Cmd("STS0?", "Retun the remote/local mode. (0:local 1:remote)", global: true, post: PostGetRemote);
        ctl["IsStandby"] = Cmd("PAUSE?", "Return synchronous start state of multi channels enable or not.", global: true, post: PostGetOnOff);
        ctl["GetFirmwareVersion"] = Cmd("VER?", "Return the controller firmware version string.", global: true);
        ctl["GetRomVersion"] = Cmd("VER?", "Return the controller firmware version string.", global: true);
        ctl["GetHardwareVersion"] = Cmd("VERH?", "Return the controller hardware version string.", global: true);

        ctl["GetDispChannel"] = Cmd("SETCH?", "Return the no. of channels in hex assigned to the control window Apos to Dpos by 4 letters string.", global: true);
        ctl["SetDispChannel"] = Cmd("SETCH%s", "Assign the channels to the control window Apos to Dpos by 4 letters string, each letter is the channel no. in hex or '-' for the auto selection.", global: true, reference: false, argnum: 1, check: CheckSetChannel);
        ctl["GetTimingOutChannelFixEnable"] = Cmd("TMGFX?", "Return the timing output channel control fix state.", global: true, check: CheckSetTimingOut, reply: "OFF", post: PostGetTimingOutFixChannel);
        ctl["SetTimingOutChannelFixEnable"] = Cmd("TMGFX %s", "Set the timing output channel control fix state enable or not.", global: true, reference: false, allowBusy: false, argnum: 1, check: CheckSetTimingOut);

        if (Fw.IsCommandSupported("TMGFX"))
        {
            ctl["GetTimingOutChannel"] = Cmd("TMGCH?", "Return the no. of channels in hex assigned to the timing output from TP0 to TP3 by 4 letters string.", global: true, check: CheckSetChannel);
            ctl["SetTimingOutChannel"] = Cmd("TMGCH%s", "Assign the channels of the timing output from TP0 to TP3 by 4 letters string, each letter is the channel no. in hex or '-' for the auto selection.", global: true, reference: false, argnum: 1, check: CheckSetChannel);
            ctl["Select"] = Cmd("TMGCH%s", "Assign the channels of the timing output from TP0 to TP3 by 4 letters string, each letter is the channel no. in hex or '-' for the auto selection.", global: true, reference: false, argnum: 1, check: CheckSetChannel);
            cha["Select"] = Cmd("TMGCH%s", "Assign the channel of the timing output by A to TP0, B to TP1, C to TP2 or D to TP3.", global: true, reference: false, argnum: 1, check: CheckSetChannel);
        }
        else
        {
            ctl["GetTimingOutChannel"] = Cmd("SETCH?", "Return the no. of channels in hex assigned to both the timing output TP0 to TP3 and  the control window from Pos.A to Pos.D by 4 letters string.", global: true, check: CheckSetChannel);
            ctl["SetTimingOutChannel"] = Cmd("SETCH%s", "Assign the channels to the timing output from TP0 to TP3 and also to the control window from Pos.A to Pos.D by 4 letters string, each letter is the channel no. in hex or '-' for the auto selection.", global: true, reference: false, argnum: 1, check: CheckSetChannel);
            ctl["Select"] = Cmd("SETCH%s", "Assign the channels to the timing output from TP0 to TP3 and also to the control window from Pos.A to Pos.D by 4 letters string, each letter is the channel no. in hex or '-' for the auto selection.", global: true, reference: false, argnum: 1, check: CheckSetChannel);
            cha["Select"] = Cmd("SETCH%s", "Assign the channel to both the timing output and the control window by A(pos and TP0), B(pos and TP1), C(pos and TP2), D(pos and TP3).", global: true, reference: false, argnum: 1, check: CheckSetChannel);
        }
        cha["GetSelected"] = Cmd("", "Return 'A' to 'D' if assigned to the timing output TP0 to TP3, or return N.", global: true, check: CheckSetChannel);

        if (Fw.IsPm16c16)
        {
            ctl["GetValue"] = Cmd("PS_16?", "Return the position value of all channels.", global: true, post: PostGetValue);
            ctl["IsBusy"] = Cmd("STS_16?", "Return the busy status of all channels.", global: true, post: PostGetBusyStatus);
            ctl["GetLimitStatus"] = Cmd("LS_16?", "Return the limit status of all channels.", global: true, post: PostGetLimitStatus);
            ctl["GetHoldStatus"] = Cmd("LS_16?", "Return the hold status of all channels.", global: true, post: PostGetHoldStatus);
            ctl["GetLANSRQFlag"] = Cmd("LN_SRQ?G", "Return the lan srq flag of all channels.", global: true, post: PostGetLanSrq);
            ctl["ResetLANSRQFlag"] = Cmd("LN_SRQG0", "Reset the lan srq flag of all channels.", global: true, reference: false);
        }
        if (Fw.IsCommandSupported("ALL_REP"))
        {
            ctl["GetAllReplyEnable"] = Cmd("ALL_REP?", "Return the all reply state.", global: true, post: PostGetOnOff);
            ctl["SetAllReplyEnable"] = Cmd("ALL_REP %s", "Set the all reply state enable or not.", global: true, reference: false, argnum: 1, check: CheckSetOnOff);
        }

        ctl["GetChannelStatus"] = Cmd("STS?", "Return the reply of STS? command. (Deprecated for any use other than checking local status of PM16C-16.)", global: true);

        // ---- チャネル
        cha["Stop"] = Cmd("SSTP%s", "Stop the moving motor.", check: CheckChSetCommand, reference: false, allowLocal: true);
        cha["StopEmergency"] = Cmd("ESTP%s", "Fast stop the moving motor.", check: CheckChSetCommand, reference: false, allowLocal: true);
        cha["GetValue"] = Cmd("STS%s?", "Return the position value.", check: CheckChSetCommand, post: PostGetValue);
        cha["IsBusy"] = Cmd("STS%s?", "Return the busy status.", check: CheckChSetCommand, post: PostGetBusyStatus);
        cha["GetCancelBacklash"] = Cmd("B%s?", "Return the cancel backlash.", check: CheckChSetCommand, post: PostGetValue);
        cha["GetLimitStatus"] = Cmd("STS%s?", "Return the limit status.", check: CheckChSetCommand, post: PostGetLimitStatus);
        cha["GetHoldStatus"] = Cmd("STS%s?", "Return the hold status.", check: CheckChSetCommand, post: PostGetHoldStatus);
        cha["GetSpeedSelected"] = Cmd("SPD?%s", "Return the speed selection 'H/M/L'.", check: CheckChSetCommand, post: PostGetSpeedSelection);
        cha["GetHold"] = Cmd("HOLD?%s", "Return the hold on/off set.", check: CheckChSetCommand, post: PostGetOnOff);
        cha["GetMotorSetup"] = Cmd("SETMT?%s", "Return the motor setup.", check: CheckChSetCommand);
        cha["GetLimits"] = Cmd("SETLS?%s", "Return the LS setting.", check: CheckChSetCommand);
        cha["GetHPMode"] = Cmd("SETHP?%s", "Return the HP find information set.", check: CheckChSetCommand);
        cha["GetStopMode"] = Cmd("STOPMD?%s", "Return the stop mode setting.", check: CheckChSetCommand);
        cha["GetDigitalCwLs"] = Cmd("FL?%s", "Return the cw digital limit position.", check: CheckChSetCommand, post: PostGetValue);
        cha["GetDigitalCcwLs"] = Cmd("BL?%s", "Return the ccw digital limit position.", check: CheckChSetCommand, post: PostGetValue);
        cha["GetHPOffset"] = Cmd("SHPF?%s", "Return the home position offset.", check: CheckChSetCommand, post: PostGetValue);
        cha["GetHomePosition"] = Cmd("SHP?%s", "Return the home position.", check: CheckChSetCommand, post: PostGetValue);
        cha["GetHighSpeed"] = Cmd("SPDH?%s", "Return the high speed value.", check: CheckChSetCommand, post: PostGetValue);
        cha["GetMiddleSpeed"] = Cmd("SPDM?%s", "Return the middle speed value.", check: CheckChSetCommand, post: PostGetValue);
        cha["GetLowSpeed"] = Cmd("SPDL?%s", "Return the low speed value.", check: CheckChSetCommand, post: PostGetValue);
        cha["GetAccRateCode"] = Cmd("RTE?%s", "Return the acc rate code.", check: CheckChSetCommand, post: PostGetAccRateCode);
        cha["GetAccRate"] = Cmd("RTE?%s", "Return the acc rate value.", check: CheckChSetCommand, post: PostGetAccRateValue);
        cha["GetJogPulse"] = Cmd("SETJG?%s", "Return the acc rate value.", check: CheckChSetCommand, post: PostGetValue);
        cha["Preset"] = Cmd("PS%s%s", "Preset the position value.", reference: false, allowBusy: false, argnum: 1, check: CheckSetRange);
        cha["SetValue"] = Cmd("ABS%s%s%s", "Move to the absolute position.", reference: false, allowBusy: false, motion: true, argnum: 1, check: CheckMovePosition);
        cha["SetValueREL"] = Cmd("REL%s%s%s", "Move to the relative position.", reference: false, allowBusy: false, motion: true, argnum: 1, check: CheckMovePosition);
        cha["SetCancelBacklash"] = Cmd("B%s%s", "Cancel backlash set.", reference: false, allowBusy: false, argnum: 1, check: CheckSetRange);
        cha["JogCw"] = Cmd("JOGP%s", "Jog move to the Cw position.", reference: false, allowBusy: false, motion: true, check: CheckChSetCommand);
        cha["JogCcw"] = Cmd("JOGN%s", "Jog move to the Ccw position.", reference: false, allowBusy: false, motion: true, check: CheckChSetCommand);
        cha["ScanCw"] = Cmd("SCANP%s", "Accelerative scan to the Cw position.", reference: false, allowBusy: false, motion: true, check: CheckChSetCommand);
        cha["ScanCcw"] = Cmd("SCANN%s", "Accelerative scan to the Ccw position.", reference: false, allowBusy: false, motion: true, check: CheckChSetCommand);
        cha["ScanCwConst"] = Cmd("CSCANP%s", "Constant speed scan to the Cw position.", reference: false, allowBusy: false, motion: true, check: CheckChSetCommand);
        cha["ScanCcwConst"] = Cmd("CSCANN%s", "Constant speed scan to the Ccw position.", reference: false, allowBusy: false, motion: true, check: CheckChSetCommand);
        cha["ScanCwHome"] = Cmd("SCANHP%s", "Accelerative scan to the Cw position if HP switch then stop.", reference: false, allowBusy: false, motion: true, check: CheckChSetCommand);
        cha["ScanCcwHome"] = Cmd("SCANHN%s", "Accelerative scan to the Ccw position if HP switch then stop.", reference: false, allowBusy: false, motion: true, check: CheckChSetCommand);
        cha["ScanHome"] = Cmd("FDHP%s", "Find home position (start auto find sequence).", reference: false, allowBusy: false, motion: true, check: CheckChSetCommand);
        cha["ReScanHome"] = Cmd("GTHP%s", "Go to home position if it exists.", reference: false, allowBusy: false, motion: true, check: CheckRescanHome);
        cha["SetSpeedCurrent"] = Cmd("SPC%s%s", "Change speed while moving.", reference: false, argnum: 1, check: CheckSetSpeedCurrent);
        cha["SpeedLow"] = Cmd("SPDL%s", "Change to low speed.", reference: false, allowBusy: false, check: CheckChSetCommand);
        cha["SpeedMiddle"] = Cmd("SPDM%s", "Change to middle speed.", reference: false, allowBusy: false, check: CheckChSetCommand);
        cha["SpeedHigh"] = Cmd("SPDH%s", "Change to high speed.", reference: false, allowBusy: false, check: CheckChSetCommand);
        cha["SetHold"] = Cmd("HOLD%s%s", "Hold on/off set.", reference: false, allowBusy: false, argnum: 1, check: CheckSetOnOff);
        cha["SetMotorSetup"] = Cmd("SETMT%s%s", "Change the motor drive setting by 4 letters string ABCD(=A:1/drive enable 0/disable B:1/hold on 0/hold off C:0/const 1/trapezoidal 2/S character D:0/Pulse-Pulse 1/Pulse-Direction.", reference: false, allowBusy: false, argnum: 1, check: CheckChSetup);
        cha["SetLimits"] = Cmd("SETLS%s%s", "Change the LS settingby 8 letters string  DYYY0yyy(=D:digital limit enable/1, disable/0 Y:LS(HP/Ccw/CW) enable/1, disable/0 y:LS(HP/Ccw/CW) N.C/1, N.O/0.", reference: false, allowBusy: false, argnum: 1, check: CheckChSetup);
        cha["SetHPMode"] = Cmd("SETHP%s%s", "HP find information set by 4 letters string 0XYZ(=X:found/1,not found/0 Y:found dir. 0/cw,1/ccw Z:auto start dir. 0/cw,1/ccw).", reference: false, allowBusy: false, argnum: 1, check: CheckChSetup);
        cha["SetStopMode"] = Cmd("STOPMD%s%s", "Set PB and LS stop mode by 2 letters string AB(=A:0/LS slow stop 1/LS fast stop B:0/PB slow stop 1/PB fast stop).", reference: false, allowBusy: false, argnum: 1, check: CheckChSetup);
        cha["SetDigitalCwLs"] = Cmd("FL%s%s", "Cw digital limit position set.", reference: false, allowBusy: false, argnum: 1, check: CheckSetRange);
        cha["SetDigitalCcwLs"] = Cmd("BL%s%s", "Ccw digital limit position set.", reference: false, allowBusy: false, argnum: 1, check: CheckSetRange);
        cha["SetHPOffset"] = Cmd("SHPF%s%s", "Home position offset set.", reference: false, allowBusy: false, argnum: 1, check: CheckSetRange);
        cha["SetHomePosition"] = Cmd("SHP%s%s", "Home position data set.", reference: false, allowBusy: false, argnum: 1, check: CheckSetHpValue);
        cha["SetHighSpeed"] = Cmd("SPDH%s%s", "High speed set.", reference: false, allowBusy: false, argnum: 1, check: CheckSetSpeedValue);
        cha["SetMiddleSpeed"] = Cmd("SPDM%s%s", "Middle speed set.", reference: false, allowBusy: false, argnum: 1, check: CheckSetSpeedValue);
        cha["SetLowSpeed"] = Cmd("SPDL%s%s", "Low speed set.", reference: false, allowBusy: false, argnum: 1, check: CheckSetSpeedValue);
        cha["SetAccRateCode"] = Cmd("RTE%s%s", "Acc rate code set.", reference: false, allowBusy: false, argnum: 1, check: CheckSetAccRateCode);
        cha["SetAccRate"] = Cmd("RTE%s%s", "Acc rate code set by value(=ms/1000pps).", reference: false, allowBusy: false, argnum: 1, check: CheckSetAccRateValue);
        cha["SetJogPulse"] = Cmd("SETJG%s%s", "Jog pulse set for manual PB.", reference: false, allowBusy: false, argnum: 1, check: CheckSetRange);

        cha["SetTimingOutMode"] = Cmd("TMGM%s%s", "Set the timing out mode 0-5(0/disable 1/gate 2/200ns pulse out 3/10us pulse out 4/100us pulse out  5/1ms pulse out).", reference: false, allowBusy: false, argnum: 1, check: CheckSetTimingOut);
        cha["SetTimingOutStart"] = Cmd("TMGS%s%s", "Set the timing out start position.", reference: false, allowBusy: false, argnum: 1, check: CheckSetTimingOut);
        cha["SetTimingOutEnd"] = Cmd("TMGE%s%s", "Set the timing out end position.", reference: false, allowBusy: false, argnum: 1, check: CheckSetTimingOut);
        cha["SetTimingOutInterval"] = Cmd("TMGI%s%s", "Set the timing out interval.", reference: false, allowBusy: false, argnum: 1, check: CheckSetTimingOut);
        cha["SetTimingOutReady"] = Cmd("TMG%s%s", "Set the timing out ready 1:Ready 0:Clear.", reference: false, allowBusy: false, argnum: 1, check: CheckSetTimingOut);

        cha["GetTimingOutMode"] = Cmd("TMGM?%s", "Return the timing out mode.", check: CheckChSetCommand);
        cha["GetTimingOutStart"] = Cmd("TMGS?%s", "Return the timing out start position.", check: CheckChSetCommand, post: PostGetValue);
        cha["GetTimingOutEnd"] = Cmd("TMGE?%s", "Return the timing out end position.", check: CheckChSetCommand, post: PostGetValue);
        cha["GetTimingOutInterval"] = Cmd("TMGI?%s", "Return the timing out interval.", check: CheckChSetCommand, post: PostGetValue);
        cha["GetTimingOutReady"] = Cmd("TMGR?%s", "Return the timing out ready state.", check: CheckChSetCommand, post: PostGetOnOff);

        cha["SetAutoChangeSpeed"] = Cmd("ACS%s%s", "Set the no. of the auto change speed data.", reference: false, allowBusy: false, argnum: -1, check: CheckSetAcsControl);
        cha["SetAutoChangeSpeedReady"] = Cmd("ACS%s%s", "Set the auto change speed ready 1:Ready 0:Clear.", reference: false, allowBusy: false, argnum: 1, check: CheckSetOnOff);
        cha["GetAutoChangeSpeed"] = Cmd("ACS?%s%s", "Return no. of the auto change speed data.", check: CheckSetAcsControl, argnum: 1, post: PostSetAcsControl);
        cha["GetAutoChangeSpeedReady"] = Cmd("ACSP?%s", "Return the auto change ready state.", check: CheckChSetCommand, post: PostGetOnOff);

        // ---- ヘルプ専用 (プログラム自身が処理するコマンド)
        ctl["hello"] = Cmd("", "Return 'hello Nice to meet you.'", helpOnly: true, global: true);
        ctl["help"] = Cmd("", "Return the list or the explanation of stars command.", helpOnly: true, global: true);
        ctl["getversion"] = Cmd("", "Return this program version.", helpOnly: true, global: true);
        ctl["getversionno"] = Cmd("", "Return the version number of this program.", helpOnly: true, global: true);
        ctl["terminate"] = Cmd("", "Terminate this program.", helpOnly: true, global: true);
        ctl["listnodes"] = Cmd("", "Return the list of channels.", helpOnly: true, global: true);
        ctl["flushdatatome"] = Cmd("", "Send the stars events to the sender node.", helpOnly: true, global: true);
        ctl["flushdata"] = Cmd("", "Send the stars events to the node 'System'.", helpOnly: true, global: true);
        ctl["GetMotorList"] = Cmd("", "Return the list of the motor name.'", helpOnly: true, global: true);
        ctl["GetChannelList"] = Cmd("", "Return the list of the motor name.'", helpOnly: true, global: true);
        ctl["GetMotorName"] = Cmd("", "Return the motor name of the specifed motor no.'", helpOnly: true, global: true);
        ctl["GetCtlIsBusy"] = Cmd("", "Return 0 (PM16C-04 series emulation).'", helpOnly: true, global: true);
        ctl["SendRawCommand"] = Cmd("", "Send the device native command. (Set RawEnable in the config file)", helpOnly: true, global: true);
        ctl["GetAccRateList"] = Cmd("", "Return the acc rate list.", helpOnly: true, global: true);
        cha["hello"] = Cmd("", "Return 'hello Nice to meet you.'", helpOnly: true);
        cha["help"] = Cmd("", "Return the list or the explanation of stars command.", helpOnly: true);
        cha["getversion"] = Cmd("", "Return this program version.", helpOnly: true);
        cha["GetMotorNumber"] = Cmd("", "Return the motor no.'", helpOnly: true);
        cha["GetAccRateList"] = Cmd("", "Return the acc rate list.", helpOnly: true, global: true);

        ctl["_ChangedCtlIsBusy"] = Cmd("", "Event message of 'GetCtlIsBusy' command. (Set PM16C04Compatible in the config file)", helpOnly: true);
        ctl["_ChangedFunction"] = Cmd("", "Event message of 'GetFunction' command.", helpOnly: true);
        cha["_ChangedIsBusy"] = Cmd("", "Event message of 'IsBusy' command.", helpOnly: true);
        cha["_ChangedValue"] = Cmd("", "Event message of 'GetValue' command.", helpOnly: true);
        cha["_ChangedLimitStatus"] = Cmd("", "Event message of 'GetLimitStatus' command.  (Set LimitStatusChannelList in the config file)", helpOnly: true);

        CmdCtl = ctl;
        CmdCha = cha;
        return true;
    }
}
