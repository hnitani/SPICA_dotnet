namespace NctxClient;

/// <summary>旧 nctx の __DATA__ 部 (help コマンド用の説明文)。そのまま移植。</summary>
internal static class HelpData
{
    public const string Text = """
Usage: GetControllerNumber
Target: ControllerN
    Get a controller number.

Usage: GetCounterNodeNameList
Target: ControllerC
    List all counter names of the nodename.

Usage: GetCounterNodeName Number
Target: ControllerC
    Get a counter nodename of "Number" of the nodename.

Usage: GetCounterNumberByNodeName Name
Target: ControllerC
    Get a counter number of counter nodename - "Name".

Usage: CounterReset [Number|NumberFrom-NumberTo]
Target: Controller
    Reset all the counters/timer to 0 with no indication of the nodename.
    Reset a counter of counter - "Number" to 0.
    Reset the counters from counter - "NumberFrom" to counter - "NumberTo" to 0.
        "Number" Condition is between 0 and 8.
	
Usage: TimerReset
Target: Controller
    Reset a timer counter to 0.

Usage: PresetCounterReset
Target: Controller
    Reset a preset counter to 0.

Usage: GetValue [Number|NumberFrom-NumberTo]
Target: Controller
    Get all postion data of counters/timer with no indication.
        delimiter is ','.
    Get a postion data of counter - "Number".
    Get a postion data from counter - "CounterNumberFrom" to counter - "CounterNumberTo".
        "Number" Condition is between 0 and 8.

Usage: GetValuePresetCounter
Target: Controller
    Get a postion data of preset counter.

Usage: GetValueTimer
Target: Controller
    Get a postion data of timer counter.

Usage: IsOverflow [Number|NumberFrom-NumberTo]
Target: Controller
    Check, is counter overflow?, return 1(overflow) or 0(not overflow).
    Get all overflow data of counters/timer with no indication.
        delimiter is ','.
    Get a overflow data of counter - "Number".
    Get a overflow data from counter - "NumberFrom" to counter - "CounterNumberTo".
        "Number" Condition is between 0 and 8.

Usage: IsOverflowPresetCounter
Target: Controller
    Check, is preset counter overflow?, return 1(overflow) or 0(not overflow).
    Get a overflow data of preset counter.

Usage: IsOverflowTimer
Target: Controller
    Check, is counter overflow?, return 1(overflow) or 0(not overflow).
    Get a overflow data of timer counter.

Usage: GetHardwareVersion
Target: Controller
    Get hardware version of NCT08-0x.

Usage: GetRomVersion
Target: Controller
    Get firmware virsion of NCT08-0x.

Usage: IsBusy
Target: Controller
    Check, is counter busy?

Usage: CountStart
Target: Controller
    Start counting.

Usage: Stop
Target: Controller
    Stop counting.

Usage: GetStopMode
Target: Controller
    Get stop mode.
    C: Stop counting automatically when preset counter's reached preset counter value,
    T: Stop counting automatically when timer's reached timer preset value,
    N: stop manually.

Usage: GetCountPreset
Target: Controller
    Get preset counter value, unit is cts.

Usage: GetTimerPreset
Target: Controller
    Get timer preset value, unit is microseconds.

Usage: GetCountPresetK
Target: Controller
    Get preset counter value, unit is kcts.

Usage: GetTimerPresetK
Target: Controller
    Get timer preset value, unit is miliseconds.

Usage: SetStopMode C|T|N
Target: Controller
    Set stop mode.
    C: Stop counting automatically when preset counter's reached preset counter value,
    T: Stop counting automatically when timer's reached timer preset value,
    N: stop manually.

Usage: SetCountPreset Value
Target: Controller
    Set "Value"(cts) into preset counter value, Value <= 4294967925 (cts)

Usage: SetTimerPreset Value
Target: Controller
    Set "Value"(microsec) into timer preset value, Value <= 4294967925 (microsec)

Usage: SetCountPresetK Value
Target: Controller
    Set "Value"(kcts) into preset counter value, Value <= 4294967 (kcts)

Usage: SetTimerPresetK Value
Target: Controller
    Set "Value"(ms) into timer preset value, Value <= 4294967 (ms)

Usage: GetAllNodeNameList
Target: NodeName
    Get all valid nodenames.

Usage: GetAllControllerNodeNameList
Target: NodeName
    Get all valid nodenames indicating controllers.

Usage: GetAllCounterNodeNameList
Target: NodeName
    Get all valid nodenames indicating each counters.

Usage: GetAllCounterTopNodeNameList
Target: NodeName
    Get all valid nodenames indicating counter's modification.

Usage: GetCounterList
Target: CTag
    List all counter names of the nodename.

Usage: GetCounterName Number
Target: CTag
    Get a counter name of "Number" of the nodename.

Usage: GetCounterNumber CounterName
Target: CTag
    Get a number of "CounterName" of the nodename.

Usage: GetValue [Number]
Target: CTag
    Get all postion data of counters/timers of the nodename with no indication.
        delimiter is ','.
    Get a postion data of a counter/timer of "Number" of the nodename.

Usage: IsOverflow [Number]
Target: CTag
    Check, is counter overflow?, return 1(overflow) or 0(not overflow).
    Get all overflow data of counters/timers of the nodename with no indication.
        delimiter is ','.
    Get a overflow data of a counter/timer of "Number" of the nodename.

Usage: GetCounterNumber
Target: Counter
    Get a counter/timer number of the nodename.

Usage: CounterReset
Target: Counter
    Reset a counter/timer of the nodename to 0.

Usage: GetValue
Target: Counter
    Get a postion data of a counter/timer of the nodename.

Usage: IsOverflow
Target: Counter
    Check, is counter overflow?, return 1(overflow) or 0(not overflow).
    Get a overflow data of a counter/timer of the nodename.

Usage: CounterReset
Target: CTag
    Reset all counters/timers of the nodename to 0 with no indication.
    Reset a counter/timer of "Number" of the nodename to 0.

Usage: hello
Target: Controller, Counter, NodeName, CTag
    The client returns "@hello nice to meet you."

Usage: help [Commmand]
Target: Controller, Counter, NodeName, CTag
    List commands or show usage (with "command")

Usage: flushdata
Target: Controller, NodeName
    Get all status of NCT08-0x and sends event messages to "System".

Usage: flushdatatome
Target: Controller, NodeName
    Get all status of NCT08-0x and sends event messages to me.

Event: _ChangedIsBusy Value
Target: Controller
    _ChangedIsBusy event shows that the status of counting or not.
    1 is busy, 0 is free.

Event: _ChangedValue Value
Target: Counter
    _ChangedValue event shows that the counters/timer has been changed.

Event: _ChangedIsOverflow Value
Target: Counter
    _ChangedIsOverflow event shows that the overflow status of the counters/timer has been changed.
    1 for overflow, 0 for not.
"""
    ;
}
