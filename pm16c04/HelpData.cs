namespace Pm16c04Client;

/// <summary>旧 pm16c04 の __DATA__ 部 / pm16c04X.pl の add_help_listX の説明文。そのまま移植。</summary>
internal static class HelpData
{
    /// <summary>pm16c04 本体 (__DATA__)。</summary>
    public const string Base = """
#STARS Commands
Usage: help [Commmand]
Target: Controller, Motor
    List commands or show usage (with "command")

Usage: hello
Target: Controller, Motor
    The client returns "@hello nice to meet you."

Usage: flushdata
Target: Controller
    Get all status of PM16C-04 and sends event messages to "System".

Usage: flushdatatome
Target: Controller
    Get all status of PM16C-04 and sends event messages to me.

#Status read
Usage: GetAccRate MotorNumber
Target: Controller
    Get acceleration rate of "MotorNumber" (0 to 16).

Usage: GetAccRate
Target: Motor
    Get acceleration rate.

Usage: GetAccRateCode MotorNumber
Target: Controller
    Get acceleration rate code of "MotorNumber" (0 to 16).

Usage: GetAccRateCode
Target: Motor
    Get acceleration rate code.

Usage: GetCancelBacklash MotorNumber
Target: Controller
    Get cancel backlash of "MotorNumber" (0 to 16).

Usage: GetCancelBacklash
Target: Motor
    Get cancel backlash.

Usage: GetDigitalCcwLs MotorNumber
Target: Controller
    Get CCW software limit switch (DIGITAL LS) of "MotorNumber" (0 to 16).

Usage: GetDigitalCcwLs
Target: Motor
    Get CCW software limit switch (DIGITAL LS).

Usage: GetDigitalCwLs MotorName|MotorNumber
Target: Controller
    Get CW software limit switch (DIGITAL LS) of "MotorNumber" (0 to 16).

Usage: GetDigitalCwLs
Target: Motor
    Get CW software limit switch (DIGITAL LS).

Usage: GetFunction
Target: Controller
    Get function "1=Remote/0=Local".

Usage: GetFunctionStatus
Target: Controller
    Get limit switch and "remote/local" status on channel A and B.
    bit 0: C POS CW LS, 1: C POS CCW LS, 2: C POS Z. LS,
        4: D POS CW LS, 5: D POS CCW LS, 6: D POS Z. LS,
        8: A POS CW LS, 9: A POS CCW LS, A: A POS Z. LS, B: STATUS CPU/MANU
        C: B POS CW LS, D: B POS CCW LS, E: B POS Z. LS

Usage: GetHighSpeed MotorNumber
Target: Controller
    Get high speed value of "MotorNumber" (0 to 16).

Usage: GetHighSpeed
Target: Motor
    Get high speed value.

Usage: GetJogPulse MotorNumber
Target: Controller
    Get jog pulse value of "MotorNumber" (0 to 16).

Usage: GetJogPulse
Target: Motor
    Get jog pulse value.

Usage: GetLimits MotorNumber
Target: Controller
    Get limit switches value of "MotorNumber" (0 to 16) in register.
    bit 0: CW LS A/B, 1: CCW LS A/B, 2: Z LS A/B, 3: CW LS ENABLE
        4: CCW LS ENABLE, 5: DIGITAL LS ENABLE, 6: HOLD, 7: MOTOR OFF

Usage: GetLimits
Target: Motor
    Get limit switches value in register.
    bit 0: CW LS A/B, 1: CCW LS A/B, 2: Z LS A/B, 3: CW LS ENABLE
        4: CCW LS ENABLE, 5: DIGITAL LS ENABLE, 6: HOLD, 7: MOTOR OFF

Usage: GetLowSpeed MotorNumber
Target: Controller
    Get low speed value of "MotorNumber" (0 to 16).

Usage: GetLowSpeed
Target: Motor
    Get low speed value of "MotorName" or "MotorNumber" (0 to 16).

Usage: GetMiddleSpeed MotorNumber
Target: Controller
    Get middle speed value of "MotorNumber" (0 to 16).

Usage: GetMiddleSpeed
Target: Motor
    Get middle speed value.

Usage: GetValue Channel MotorNumber
Target: Controller
    Get postion data of "Channle" (A, B, C, D) or "MotorNumber" (0 to 16).

Usage: GetValue
Target: Motor
    Get postion data.

Usage: GetStatus Channel
Target: Controller
    Get status register value of "Channel" (A, B, C, D). 
    bit 0: BUSY, 1: DRIVE, 2: not used, 3: not used
        4: COMERR, 5: LDEND, 6: SSEND, 7: ESEND

Usage: IsBusy Channel|MotorNumber
Target: Controller
    Check, is motor busy?

Usage: IsBusy
Target: Motor
    Check, is motor busy?

Usage: GetCtlIsBusy
Target: Controller
	Check, is controller busy? 

Usage: GetSelected Channel|MotorNumber
Target: Controller
    Get selected channel (A, B, C, D or N = not selected) with
    "MotorName" or "MotorNumber" (0 to 16) or get selected motor number with
    "Channel" (A, B, C, D).

Usage: GetSelected
Target: Motor
    Get selected channel (A, B, C, D or N = not selected).

#PM16C Commands
Usage: GetRomVersion
Target: Controller
    Get firmware virsion of PM16C-04.

Usage: Standby
Target: Controller
    Standby motor(s). The "Standby" command is used for starting 2 motors at
    the same time with "SyncRun" command.

Usage: SyncRun
Target: Controller
    Start motor(s). The "SyncRun" command is used for starting 2 motors at
    the same time with "Standby" command.

Usage: Remote
Target: Controller
    Set function to "Remote". (Same as "SetFunction 1")

Usage: Local
Target: Controller
    Set function to "Local". (Same as "SetFunction 0")

Usage: SpeedLow
Target: Controller
    Set speed to "Low".

Usage: SpeedMiddle
Target: Controller
    Set speed to "Middle".

Usage: SpeedHigh
Target: Controller
    Set speed to "High".

Usage: GetSpeedList
Target: Controller, Motor
    Get list of settable motor speed.

Usage: GetAccRateList
Target: Controller, Motor
    Get list of settable motor acceleration rate.

Usage: GetMotorList
Target: Controller
    List motor names.

Usage: GetMotorName MotorNumber
Target: Controller
    Get motor name of "MotorNumber".

Usage: GetMotorNumber MotorName
Target: Controller
    Get motor number of "MotorName".

Usage: GetMotorNumber
Target: Motor
    Get motor number of motorname.

#Set Commandst
Usage: Preset MotorNumber Value
Target: Controller
    Set motor position data of "MotorNumber" (0 to 16) into "Value".

Usage: Preset Value
Target: Motor
    Set motor position data into "Value".

Usage: Select Channel MotorNumber
Target: Controller
    Select "MotorName" or "MotorNumber" (0 to 16) on "Channel" (A, B, C, D).

Usage: SetAccRate MotorNumber Value
Target: Controller
    Set acceleration rate of "MotorNumber" (0 to 16) into "Value".

Usage: SetAccRate Value
Target: Motor
    Set acceleration rate into "Value".

Usage: SetCancelBacklash MotorNumber Value
Target: Controller
    Set cancel backlash value of "MotorNumber" (0 to 16) into "Value".

Usage: SetCancelBacklash Value
Target: Motor
    Set cancel backlash value into "Value".

Usage: SetDigitalCcwLs MotorNumber Value
Target: Controller
    Set CCW software limit switch (DIGITAL LS) of "MotorNumber" (0 to 16)
    into "Value".

Usage: SetDigitalCcwLs Value
Target: Motor
    Set CCW software limit switch (DIGITAL LS) into "Value".

Usage: SetDigitalCwLs MotorNumber Value
Target: Controller
    Set CW software limit switch (DIGITAL LS) of "MotorNumber" (0 to 16)
    into "Value".

Usage: SetDigitalCwLs Value
Target: Motor
    Set CW software limit switch (DIGITAL LS) into "Value".

Usage: SetFunction 1|0
Target: Controller
    Set function (Remote=1, Local=0).

Usage: SetHighSpeed MotorNumber Value
Target: Controller
    Set high speed of "MotorNumber" (0 to 16) into "Value".

Usage: SetHighSpeed Value
Target: Motor
    Set high speed into "Value".

Usage: SetHold Channel 1|0
Target: Controller
    Set hold (=1) or free (=0) motor on "Channel" (A, B, C, D).

Usage: SetJogPulse MotorNumber Value
Target: Controller
    Set jog pulse value of "MotorNumber" (0 to 16) into "Value".

Usage: SetJogPulse Value
Target: Motor
    Set jog pulse value into "Value".

Usage: SetLimits MotorNumber Value
Target: Controller
    Set limit switches value of "MotorNumber" (0 to 16) into "Value".
    bit 0: CW LS A/B, 1: CCW LS A/B, 2: Z LS A/B, 3: CW LS ENABLE
        4: CCW LS ENABLE, 5: DIGITAL LS ENABLE, 6: HOLD, 7: MOTOR OFF

Usage: SetLimits Value
Target: Motor
    Set limit switches value into "Value".
    bit 0: CW LS A/B, 1: CCW LS A/B, 2: Z LS A/B, 3: CW LS ENABLE
        4: CCW LS ENABLE, 5: DIGITAL LS ENABLE, 6: HOLD, 7: MOTOR OFF

Usage: SetLowSpeed MotorNumber Value
Target: Controller
    Set low speed of "MotorNumber" (0 to 16) into "Value".

Usage: SetLowSpeed Value
Target: Motor
    Set low speed into "Value".

Usage: SetMiddleSpeed MotorNumber Value
Target: Controller
    Set middle speed of "MotorNumber" (0 to 16) into "Value".

Usage: SetMiddleSpeed Value
Target: Motor
    Set middle speed into "Value".

#Move and stop
Usage: SetValue Channel|MotorNumber Value
Target: Controller
    Move motor which is shown "MotorNumber" or "Channel" to "Value" absolutely.

Usage: SetValue Value
Target: Motor
    Move motor to "Value" absolutely.

Usage: SetValueREL Channel|MotorNumber Value
Target: Controller
    Move motor which is shown "MotorNumber" or "Channel" to "Value" relatively.

Usage: SetValueREL Value
Target: Motor
    Move motor to "Value" relatively.

Usage: JogCw Channel|MotorNumber
Target: Controller
    Send CW jog command to "Channel" (A, B, C, D) or "MotorNumber" (0 to 16).

Usage: JogCw
Target: Motor
    Send CW jog command.

Usage: JogCcw Channel|MotorNumber
Target: Controller
    Send CCW jog command to "Channel" (A, B, C, D) or "MotorNumber" (0 to 16).

Usage: JogCcw
Target: Motor
    Send CCW jog command.

Usage: ScanCw Channel|MotorNumber
Target: Controller
    Move "Channel" (A, B, C, D) or "MotorNumber" (0 to 16) to "CW" with scan mode.

Usage: ScanCw
Target: Motor
    Move "CW" direction with scan mode.

Usage: ScanCcw Channel|MotorNumber
Target: Controller
    Move "Channel" (A, B, C, D) or "MotorNumber" (0 to 16) to "CCW" with scan mode.

Usage: ScanCcw
Target: Motor
    Move "CCW" direction with scan mode.

Usage: ScanCwConst Channel|MotorNumber
Target: Controller
    Move "Channel" (A, B, C, D) or "MotorNumber" (0 to 16) to "CW" with
    constant scan mode.

Usage: ScanCwConst
Target: Motor
    Move "CW" direction with constant scan mode.

Usage: ScanCcwConst Channel|MotorNumber
Target: Controller
    Move "Channel" (A, B, C, D) or "MotorNumber" (0 to 16) to "CCW" with
    constant scan mode.

Usage: ScanCcwConst
Target: Motor
    Move "CCW" direction with constant scan mode.

Usage: ScanCwHome Channel|MotorNumber
Target: Controller
    Move "Channel" (A, B, C, D) or "MotorNumber" (0 to 16) to "CW" for finding
    home position.

Usage: ScanCwHome
Target: Motor
    Move "CW" direction for finding home position.

Usage: ScanCcwHome Channel|MotorNumber
Target: Controller
    Move "Channel" (A, B, C, D) or "MotorNumber" (0 to 16) to "CCW" for finding
    home position.

Usage: ScanCcwHome
Target: Motor
    Move "CCW" direction for finding home position.

Usage: Stop [Channel|MotorNumber]
Target: Controller
    Stop motors(s) which shown "Channel" or "MotorNumber". If they are
    not specified, all motors will be stopped.

Usage: Stop
Target: Motor
    Stop motor.

Usage: StopEmergency [Channel|MotorNumber]
Target: Controller
    Make a sudden stop which shown "Channel" or "MotorNumber". If they are
    not specified, all motors will be stopped.

Usage: StopEmergency
Target: Motor
    Make a sudden stop.

#Events
Event: _ChangedIsBusy Value
    _ChangedIsBusy event shows that the status of motor has been changed.
    1 is busy, 0 is free.

Event: _ChangedCtlIsBusy Value
    _ChangedIsBusy event shows that the status of motor has been changed.
    1 is busy, 0 is free.

Event: _ChangedValue Value
    _ChangedValue event shows that the position of motor has been changed.

Event: _ChangedFunction Value
    _ChangedFunction event event shows that the function has been changed.
    0 is Local, 1 is Remote.
""";

    /// <summary>PM16C-04X 用の追加分 (pm16c04X.pl の add_help_listX)。</summary>
    public const string X = """
Usage: DrawLine [ChannelSet] MotorNumberX MotorNumberY EndValueX EndValueY
Target: Controller
    Draw straight line, using "ChannelSet" ({AB or 0} or {CD or 1})
    by moving "MotorNumberX" (0 to 16) from it's current to absolute "EndValueX",
    and "MotorNumberY" (0 to 16) from it's current to absolute "EndValueY".
	"ChannelSet" can be omitted to be selected automatically.

Usage: DrawLineREL [ChannelSet] MotorNumberX MotorNumberY ValueX ValueY
Target: Controller
    Draw straight line, using "ChannelSet" ({AB or 0} or {CD or 1})
    by moving "MotorNumberX" (0 to 16) from it's current to relative "ValueX",
    and "MotorNumberY" (0 to 16) from it's current to relative "ValueY".
	"ChannelSet" can be omitted to be selected automatically.

Usage: DrawCircularCw [ChannelSet] MotorNumberX MotorNumberY EndValueX EndValueY CenterValueX CenterValueY
Target: Controller
    Draw cw direction circlular with absolute center position data("CenterValueX", "CenterValueY"),
    using "ChannelSet" ({AB or 0} or {CD or 1})
    by moving "MotorNumberX" (0 to 16) from it's current to absolute "EndValueX",
    and "MotorNumberY" (0 to 16) from it's current to absolute "EndValueY".
	"ChannelSet" can be omitted to be selected automatically.

Usage: DrawCircularCwREL [ChannelSet] MotorNumberX MotorNumberY EndValueX EndValueY CenterValueX CenterValueY
Target: Controller
    Draw cw direction circlular with relative center position data("CenterValueX", "CenterValueY"),
    using "ChannelSet" ({AB or 0} or {CD or 1})
    by moving "MotorNumberX" (0 to 16) from it's current to relative "EndValueX",
    and "MotorNumberY" (0 to 16) from it's current to relative "EndValueY".
	"ChannelSet" can be omitted to be selected automatically.

Usage: DrawCircularCcw [ChannelSet] MotorNumberX MotorNumberY EndValueX EndValueY CenterValueX CenterValueY
Target: Controller
    Draw ccw direction circlular with absolute center position data("CenterValueX", "CenterValueY"),
    using "ChannelSet" ({AB or 0} or {CD or 1})
    by moving "MotorNumberX" (0 to 16) from it's current to absolute "EndValueX",
    and "MotorNumberY" (0 to 16) from it's current to absolute "EndValueY".
	"ChannelSet" can be omitted to be selected automatically.

Usage: DrawCircularCcwREL [ChannelSet] MotorNumberX MotorNumberY EndValueX EndValueY CenterValueX CenterValueY
Target: Controller
    Draw ccw direction circlular with relative center position data("CenterValueX", "CenterValueY"),
    using "ChannelSet" ({AB or 0} or {CD or 1})
    by moving "MotorNumberX" (0 to 16) from it's current to relative "EndValueX",
    and "MotorNumberY" (0 to 16) from it's current to relative "EndValueY".
	"ChannelSet" can be omitted to be selected automatically.

Usage: DrawArc [ChannelSet] MotorNumberX MotorNumberY EndValueX EndValueY ByPassPointX ByPassPointY
Target: Controller
    Draw arc using "ChannelSet" ({AB or 0} or {CD or 1})
    by moving "MotorNumberX" (0 to 16) from it's current to absolute "EndValueX" passing by absolute "ByPassPointX",
    and "MotorNumberY" (0 to 16) from it's current to absolute "EndValueY" passing by absolute "ByPassPointY".
	"ChannelSet" can be omitted to be selected automatically.

Usage: DrawArcREL [ChannelSet] MotorNumberX MotorNumberY EndValueX EndValueY ByPassPointX ByPassPointY
Target: Controller
    Draw arc using "ChannelSet" ({AB or 0} or {CD or 1})
    by moving "MotorNumberX" (0 to 16) from it's current to relative "EndValueX" passing by relative "ByPassPointX",
    and "MotorNumberY" (0 to 16) from it's current to relative "EndValueY" passing by relative "ByPassPointY".
	"ChannelSet" can be omitted to be selected automatically.

Usage: DrawCircle [ChannelSet] MotorNumberX MotorNumberY ByPassPointX1 ByPassPointY1 ByPassPointX2 ByPassPointY2
Target: Controller
    Draw arc using "ChannelSet" ({AB or 0} or {CD or 1})
    by moving "MotorNumberX" (0 to 16) from it's current to current passing by absolute "ByPassPointX1" and "ByPassPointX2",
    and "MotorNumberY" (0 to 16) from it's current passing by absolute "ByPassPointY1" and "ByPassPointY2".
	"ChannelSet" can be omitted to be selected automatically.

Usage: DrawCircleREL [ChannelSet] MotorNumberX MotorNumberY ByPassPointX1 ByPassPointY1 ByPassPointX2 ByPassPointY2
Target: Controller
    Draw arc using "ChannelSet" ({AB or 0} or {CD or 1})
    by moving "MotorNumberX" (0 to 16) from it's current to current passing by relative "ByPassPointX1" and "ByPassPointX2",
    and "MotorNumberY" (0 to 16) from it's current passing by relative "ByPassPointY1" and "ByPassPointY2".
	"ChannelSet" can be omitted to be selected automatically.

Usage: SpeedLow [MotorNumber]
Target: Controller
    Set speed to "Low" to "MotorNumber" (0 to 16).
    If it's not specified, all motors will be set to "Low".

Usage: SpeedMiddle [MotorNumber]
Target: Controller
    Set speed to "Middle" to "MotorNumber" (0 to 16).
    If it's not specified, all motors will be set to "Middle".

Usage: SpeedHigh [MotorNumber]
Target: Controller
    Set speed to "High" to "MotorNumber" (0 to 16).
    If it's not specified, all motors will be set to "High".

Usage: SpeedLow
Target: Motor
    Set speed to "Low".

Usage: SpeedMiddle
Target: Motor
    Set speed to "Middle".

Usage: SpeedHigh
Target: Motor
    Set speed to "High".

Usage: GetSpeedSelected MotorNumber
Target: Controller
    Return selected speed ("H" (high), "M" (middle), "L" (low)) of "MotorNumber" (0 to 16).

Usage: GetSpeedSelected
Target: Motor
    Return selected speed ("H" (high), "M" (middle), "L" (low)).

Usage: SetSpeedCurrent MotorNumber SpeedValue
Target: Controller
    Change speed to "SpeedValue" of "MotorNumber" (0 to 16) only while motor running.

Usage: SetSpeedCurrent SpeedValue
Target: Motor
    Change speed to "SpeedValue" only while motor running.

Usage: SetTimingOutMode MotorNumber Value
Target: Controller
    Set timing out mode value of "MotorNumber" (0 to 16) into "Value".
    Value 0: disable, 1: TTL gate , 2: TTL interval 200ns
          3: TTL interval 10us 4: TTL interval 100us, 5: TTL interval 1ms

Usage: SetTimingOutMode Value
Target: Motor
    Set timing out mode value into "Value".
    Value 0: disable, 1: TTL gate , 2: TTL interval 200ns
          3: TTL interval 10us 4: TTL interval 100us, 5: TTL interval 1ms

Usage: SetTimingOutStart MotorNumber Value
Target: Controller
    Set timing out start position value of "MotorNumber" (0 to 16) into "Value".

Usage: SetTimingOutStart Value
Target: Motor
    Set timing out start position value into "Value".

Usage: SetTimingOutEnd MotorNumber Value
Target: Controller
    Set timing out end position value of "MotorNumber" (0 to 16) into "Value".

Usage: SetTimingOutEnd Value
Target: Motor
    Set timing out end position value into "Value".

Usage: SetTimingOutInterval MotorNumber Value
Target: Controller
    Set timing out interval value of "MotorNumber" (0 to 16) into "Value".

Usage: SetTimingOutInterval Value
Target: Motor
    Set timing out interval value into "Value".

Usage: SetTimingOutReady MotorNumber 1|0
Target: Controller
    Set timing out ready (set=1, clear=0) of "MotorNumber" (0 to 16).

Usage: SetTimingOutReady 1|0
Target: Motor
    Set timing out ready (set=1, clear=0).

Usage: GetTimingOutMode MotorNumber
Target: Controller
    Return timing out mode value of "MotorNumber" (0 to 16).

Usage: GetTimingOutMode
Target: Motor
    Return timing out mode value.

Usage: GetTimingOutStart MotorNumber
Target: Controller
    Return timing out start position value of "MotorNumber" (0 to 16).

Usage: GetTimingOutStart
Target: Motor
    Return timing out start position value.

Usage: GetTimingOutEnd MotorNumber
Target: Controller
    Return timing out end position value of "MotorNumber" (0 to 16).

Usage: GetTimingOutEnd
Target: Motor
    Return timing out end position value.

Usage: GetTimingOutInterval MotorNumber
Target: Controller
    Return timing out interval value of "MotorNumber" (0 to 16).

Usage: GetTimingOutInterval
Target: Motor
    Return timing out interval value.

Usage: GetTimingOutReady MotorNumber
Target: Controller
    Return timing out ready value of "MotorNumber" (0 to 16).

Usage: GetTimingOutReady
Target: Motor
    Return timing out ready value.

Usage: SetHPMode MotorNumber 0XYZ
Target: Controller
    Set home position scan mode and status 4 digits value of "MotorNumber" (0 to 16) into "0XYZ" as
        0: preserved, always 0
        X: found status, 0/not found 1/found
        Y: found direction, 0/cw 1/ccw
        Z: auto start direction, 0/cw 1/ccw

Usage: SetHPMode 0XYZ
Target: Motor
    Set home position scan mode and status 4 digits value into "0XYZ" as
        0: preserved, always 0
        X: found status, 0/not found 1/found
        Y: found direction, 0/cw 1/ccw
        Z: auto start direction, 0/cw 1/ccw

Usage: GetHPMode MotorNumber
Target: Controller
    Return home position scan mode and status 4 digits value of "MotorNumber" (0 to 16).

Usage: GetHPMode
Target: Motor
    Return home position scan mode and status 4 digits value.

Usage: SetHomePosition MotorNumber Value
Target: Controller
    Write home position pulse of "MotorNumber" (0 to 16) into "Value".

Usage: SetHomePosition Value
Target: Motor
    Write home position pulse into "Value".

Usage: GetHomePosition MotorNumber
Target: Controller
    Return home position pulse value of "MotorNumber" (0 to 16).

Usage: GetHomePosition
Target: Motor
    Return home position pulse value.

Usage: SetHPOffset MotorNumber Value
Target: Controller
    Set home position offset value used in rescanning of "MotorNumber" (0 to 16) into "Value".

Usage: SetHPOffset Value
Target: Motor
    Set home position offset value used in rescanning into "Value".

Usage: GetHPOffset MotorNumber
Target: Controller
    Return home position offset value used in rescanning of "MotorNumber" (0 to 16).

Usage: GetHPOffset
Target: Motor
    Return home position offset value used in rescanning.

Usage: SetMotorSetup MotorNumber ABCD
Target: Controller
    Set motor basic properties 4 digits value of "MotorNumber" (0 to 16) into "ABCD" as
        A: 1/drive enable 0/drive disable
        B: 1/hold on 0/hold off
        C: 0/const 1/trapezoidal 2/S character
        D: 0/Pulse-Pulse 1/Pulse-Direction

Usage: SetMotorSetup ABCD
Target: Motor
    Set motor basic properties 4 digits value into "ABCD" as
        A: 1/drive enable 0/drive disable
        B: 1/hold on 0/hold off
        C: 0/const 1/trapezoidal 2/S character
        D: 0/Pulse-Pulse 1/Pulse-Direction

Usage: GetMotorSetup MotorNumber
Target: Controller
    Return motor basic properties 4 digits value of "MotorNumber" (0 to 16).

Usage: GetMotorSetup
Target: Motor
    Return motor basic properties 4 digits value.

Usage: SetStopMode MotorNumber AB
Target: Controller
    Set stop mode 2 digits value of "MotorNumber" (0 to 16) into "AB" as
        A: how to stop for cw/ccw limit switch, 0/LS slow stop 1/LS fast stop
        B: how to stop for panel stop button , 0/PB slow stop 1/PB fast stop

Usage: SetStopMode AB
Target: Motor
    Set stop mode 2 digits value into "AB" as
        A: how to stop for cw/ccw limit switch, 0/LS slow stop 1/LS fast stop
        B: how to stop for panel stop button , 0/PB slow stop 1/PB fast stop

Usage: GetStopMode MotorNumber
Target: Controller
    Get stop mode 2 digits value of "MotorNumber" (0 to 16).

Usage: GetStopMode
Target: Motor
    Get stop mode 2 digits value.

Usage: ReScanHome MotorNumber
Target: Controller
    Move "MotorNumber" (0 to 16) near to the home position previously found fastly, then start finding home position.

Usage: ReScanHome
Target: Motor
    Move near to the home position previously found fastly, then start finding home position.

Usage: GetChannelStatus
Target: Controller
    Return information of selected channels.
    Return Data Format: [R|L]abcd/PNNS/VVVV/HHJJKKLL/+-uu.../+-vv.../+-ww.../+-xx...
    "R" or "L"  Remote or Local
    "abcd"      Selected MotorNumbers(0 - F) of Channel A,B,C,D
    "PNNS"      Drive status ("P":cw "N":ccw "S":Stop) of Channel A,B,C,D
    "VVVV"      Ls status and Hold off Status (bit0:cw ls bit1:ccw ls bit2:hp ls bit3:hold off(1/hold off 0/hold on) of Channel A,B,C,D
    "HHJJKKLL"  Motor current status
        bit 0: BUSY, 1: Pulse output running, 2: Accelerating, 3: Decelerating
            4: Error, 5: Stopped by LS, 6: Stopped slowly 7: Stopped fastly
    "+-uu..."   current of Channel A
    "+-vv..."   current of Channel B
    "+-ww..."   current of Channel C
    "+-xx..."   current of Channel D

Usage: ScanHome MotorNumber
Target: Controller
    Move "MotorNumber" (0 to 16) for finding home position.

Usage: ScanHome
Target: Motor
    Move for finding home position.

Usage: SetAutoChangeSpeed MotorNumber DataNumber ConditionCode ConditionValue FunctionCode FunctionValue
Target: Controller
    Set parameters of Auto-Change-Speed function of "MotorNumber" (0 to 16).

        DataNumber    0 to 127.

        ConditionCode ConditionValue     Set condition to execute function.
        ----------------------------------------------------------------------------
            "ADD"   within +-2147483647  relative address from start point.   
            "TIM"      0 to 65535        relative time(ms) from previous point.   
            "ACC"     1 to 5000000       speed data(pps) while acceleration.
            "DEC"     1 to 5000000       speed data(pps) while deceleration.
            "END"      N/A,ignored       End of record.

        FunctionCode FunctionValue       Action speed.
        -----------------------------------------------------------------------
            "SPD"     1 to 5000000       speed in pps.   
            "RTE"      0 to 115          rate code number.   
            "SLW"      N/A,ignored       slow stop.
            "FST"      N/A,ignored       fast stop.
            "NOP"      N/A,ignored       no operation.
         N/A,ignored   N/A,ignored       when "ConditionCode" equals "END".

Usage: SetAutoChangeSpeed DataNumber ConditionCode ConditionValue FunctionCode FunctionValue
Target: Motor
    Set parameters of Auto-Change-Speed function.

        DataNumber    0 to 127.

        ConditionCode ConditionValue     Set condition to execute function.
        ----------------------------------------------------------------------------
            "ADD"   within +-2147483647  relative address from start point.   
            "TIM"      0 to 65535        relative time(ms) from previous point.   
            "ACC"     1 to 5000000       speed data(pps) while acceleration.
            "DEC"     1 to 5000000       speed data(pps) while deceleration.
            "END"      N/A,ignored       End of record.

        FunctionCode FunctionValue       Action speed.
        -----------------------------------------------------------------------
            "SPD"     1 to 5000000       speed in pps.   
            "RTE"      0 to 115        rate code number.   
            "SLW"      N/A,ignored       slow stop.
            "FST"      N/A,ignored       fast stop.
            "NOP"      N/A,ignored       no operation.
         N/A,ignored   N/A,ignored       when "ConditionCode" equals "END".

Usage: SetAutoChangeSpeedReady MotorNumber 1|0
Target: Controller
    Set Auto-Change-Speed function ready (set=1, clear=0) of "MotorNumber" (0 to 16).

Usage: SetAutoChangeSpeedReady 1|0
Target: Motor
    Set Auto-Change-Speed function ready (set=1, clear=0).

Usage: GetAutoChangeSpeed MotorNumber DataNumber
Target: Controller
    Get parameters of Auto-Change-Speed function of "DataNumber" of "MotorNumber" (0 to 16).

        DataNumber    0 to 127.

    Return Value:
        ConditionCode ConditionValue     Set condition to execute function.
        ----------------------------------------------------------------------------
            "ADD"   within +-2147483647  relative address from start point.   
            "TIM"      0 to 65535        relative time(ms) from previous point.   
            "ACC"     1 to 5000000       speed data(pps) while acceleration.
            "DEC"     1 to 5000000       speed data(pps) while deceleration.
            "END"      N/A,ignored       End of record.

        FunctionCode FunctionValue       Action speed.
        -----------------------------------------------------------------------
            "SPD"     1 to 5000000       speed in pps.   
            "RTE"      0 to 115          rate code number.   
            "SLW"      N/A,ignored       slow stop.
            "FST"      N/A,ignored       fast stop.
            "NOP"      N/A,ignored       no operation.
         N/A,ignored   N/A,ignored       when "ConditionCode" equals "END".

Usage: GetAutoChangeSpeed DataNumber
Target: Motor
    Get parameters of Auto-Change-Speed function of "DataNumber".

        DataNumber    0 to 127.

    Return Value:
        ConditionCode ConditionValue     Set condition to execute function.
        ----------------------------------------------------------------------------
            "ADD"   within +-2147483647  relative address from start point.   
            "TIM"      0 to 65535        relative time(ms) from previous point.   
            "ACC"     1 to 5000000       speed data(pps) while acceleration.
            "DEC"     1 to 5000000       speed data(pps) while deceleration.
            "END"      N/A,ignored       End of record.

        FunctionCode FunctionValue       Action speed.
        -----------------------------------------------------------------------
            "SPD"     1 to 5000000       speed in pps.   
            "RTE"      0 to 115          rate code number.   
            "SLW"      N/A,ignored       slow stop.
            "FST"      N/A,ignored       fast stop.
            "NOP"      N/A,ignored       no operation.
         N/A,ignored   N/A,ignored       when "ConditionCode" equals "END".

Usage: GetAutoChangeSpeedReady MotorNumber
Target: Controller
    Get Auto-Change-Speed function ready (set=1, clear=0) of "MotorNumber" (0 to 16).

Usage: GetAutoChangeSpeedReady
Target: Motor
    Get Auto-Change-Speed function ready (set=1, clear=0).
""";
}
