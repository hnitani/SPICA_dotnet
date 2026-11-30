namespace MonoClient;

/// <summary>
/// GrX (回折格子の並進ステージ) の移動 (Perl版の script-GrXSelection)。
/// モニタ (monitor.Drive) を In にしてから GrX モータを動かし、終わったらモニタを Out に戻す。
/// </summary>
internal sealed class GrXMove : MoveTask
{
    private const int MonitorSettleMs = 1000;   // モニタを動かした後の待ち時間

    private readonly string _positionName;
    private readonly Func<string>? _accept;
    private readonly bool _useMonitor;

    /// <param name="accept">
    /// 環境確認が済んで動き出す前に呼び、戻り値を指示元への応答にする ("" なら C.Error を返して中止)。
    /// 省略時の応答は "Ok:"。
    /// </param>
    /// <param name="useMonitor">false ならモニタの確認も出し入れもせず、GrX だけを動かす。</param>
    public GrXMove(Ctx c, ClientReply reply, string positionName, Func<string>? accept = null, bool useMonitor = true)
        : base(c, "GrXMove", MoveSlot.GrX, reply)
    {
        _positionName = positionName;
        _accept = accept;
        _useMonitor = useMonitor;
    }

    private string MonitorDrive => $"{Cm.MonitorCtlNode}.Drive";
    private string MonitorStatus => $"{Cm.MonitorCtlNode}.Status";

    protected override async Task ExecuteAsync()
    {
        Log($"[{Name}] Start: Position = ({_positionName})\n");
        if (!Cm.GxPositionValue.TryGetValue(_positionName, out double pulse))
        {
            Error = $"Undefined target pulse. [Name:{_positionName}]";
            Log($"[{Name}] Abend: {Error}\n");
            Abort(Error);
        }

        // 環境確認: モニタのノードが応答すること
        if (_useMonitor && await SendCommandAsync($"{MonitorStatus} GetValue") == "")
        {
            Log($"[{Name}] Abend: {Error}\n");
            SendStatus($"Er: {Error}");
            Abort(Error);
        }
        string accepted = _accept == null ? "Ok:" : _accept();
        if (accepted == "")
        {
            Log($"[{Name}] Abend: {C.Error}\n");
            SendStatus($"Er: {C.Error}");
            Abort(C.Error);
        }
        SendStatus(accepted);

        string target = Perl.Str(pulse);
        Log($"[{Name}] Change GrX to {target}.\n");

        // モニタ In → GrX 移動 → モニタ Out。GrX の移動に失敗しても、モニタは戻す。
        if (_useMonitor && !await DriveMonitorAsync("In")) return;
        await MoveMotorAsync(target);
        if (_useMonitor && !await DriveMonitorAsync("Out")) return;
        Log($"[{Name}] Normal end.\n");
    }

    /// <summary>モニタを In / Out する。状態が変わらなくても失敗にはせず、時間を置いて先へ進む (Perl版の SkipMonitorDrive)。</summary>
    private async Task<bool> DriveMonitorAsync(string position)
    {
        if (await SendCommandAsync($"{MonitorDrive} SetValue {position}") == "") return Fail();
        await DelayAsync(MonitorSettleMs);
        string status = await SendCommandAsync($"{MonitorStatus} GetValue");
        if (status == "") return Fail();
        if (status != position) await DelayAsync(MonitorSettleMs);
        Log($"[{Name}] Monitor: {position}\n");
        return true;
    }

    private async Task MoveMotorAsync(string target)
    {
        string motor = Cm.MotorGrX;
        if (await SendCommandAsync($"{motor} SetValue {target}") == "") { Fail(); return; }
        await WaitNotBusyAsync(new[] { motor });
        string now = await SendCommandAsync($"{motor} GetValue");
        if (now == "") { Fail(); return; }
        if (Perl.Str(Perl.Num(now)) != Perl.Str(Perl.Num(target)))
        {
            Error = $"Program error: Unable to set GrX to {target}.";
            Fail();
            return;
        }
        Log($"[{Name}] Target: {now}\n");
    }

    private bool Fail()
    {
        Log($"[{Name}] Abend: {Error}\n");
        return false;
    }
}
