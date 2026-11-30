namespace MonoClient;

/// <summary>
/// 指令の前処理: er4c の値を読み直してから指令を実行する。
/// エンコーダは定期的に読まないので、G / M2 の値を返す指令と、G / M2 を動かす指令は、
/// ここで値を最新にしてから処理する。
/// </summary>
internal sealed partial class Ctx
{
    // 読み直しを待っている移動指令は、Stop で取り消す
    private CancellationTokenSource _preMoveCancel = new();

    /// <summary>
    /// child 宛ての指令 mess の前に読み直すエンコーダと、移動指令かどうか。
    /// 読み直しの要らない指令は (false, false, false)。
    /// </summary>
    private static (bool g, bool m, bool move) EncodersFor(string child, string mess)
    {
        bool energy = child is "Energy" or "Wavelength" or "EnergyRaw" or "Gr.Energy";
        bool angleG = child is "Gr.Angle";
        bool angleM = child is "M2.Angle";
        if (!(energy || angleG || angleM)) return (false, false, false);

        if (Perl.IsMatch(mess, @"^(SetValue|SetValueF|SetValueM2fix)\s")) return (true, true, true);
        if (mess == "GetValue") return (energy || angleG, energy || angleM, false);
        // 引数が 1 つの CalcAngleM2fix は、現在の M2 角に対する G 角を返す
        if (energy && Perl.IsMatch(mess, @"^CalcAngleM2fix\s+\S+$"))
            return (false, true, false);
        return (false, false, false);
    }

    /// <summary>エンコーダを読み直してから cmd を実行し、その結果を応答する。</summary>
    private async Task RunAfterEncoderRefreshAsync(CommandHandler cmd, string from, string to, string mess,
                                                   (bool g, bool m, bool move) need)
    {
        var cancel = need.move ? _preMoveCancel.Token : CancellationToken.None;
        try
        {
            var g = need.g ? RefreshEncAsync(Cm.EncoderG, cancel) : Task.FromResult(true);
            var m = need.m ? RefreshEncAsync(Cm.EncoderM, cancel) : Task.FromResult(true);
            await Task.WhenAll(g, m);
            cancel.ThrowIfCancellationRequested();

            if (!g.Result || !m.Result)
            {
                Error = $"Encoder '{(g.Result ? Cm.EncoderM : Cm.EncoderG)}' read error.";
                Respond(from, to, mess, "");
                return;
            }
            string? rt = cmd(from, to, mess);
            if (rt != null) Respond(from, to, mess, rt);
        }
        catch (OperationCanceledException)
        {
            Error = "Stopped.";
            Respond(from, to, mess, "");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[error] {ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>
    /// エンコーダを読み、値が反映されるまで待つ。読めなければ false。
    /// 接続されていないエンコーダは読まずに true (指令側の処理に任せる)。
    /// </summary>
    private async Task<bool> RefreshEncAsync(string node, CancellationToken cancel)
    {
        if (_connectedEnc.GetValueOrDefault(node) == 0) return true;
        var done = NewWaiter();
        ReqValueEnc(node, "REFRESH", done);
        return await WaitAsync(done, DeviceTimeoutMs, cancel) == "ok";
    }

    /// <summary>実行前の (エンコーダを読み直し中の) 移動指令を取り消す。</summary>
    public void CancelPendingMoveCommands()
    {
        var old = _preMoveCancel;
        _preMoveCancel = new CancellationTokenSource();
        old.Cancel();
    }
}
