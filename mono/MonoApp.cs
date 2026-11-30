using Lib_STARS;
namespace MonoClient;

/// <summary>mono のトップレベル (起動シーケンスとメインループ)。</summary>
internal sealed class MonoApp
{
    private readonly Ctx _c;
    private volatile bool _stop;
    // StarsClient の受信/切断通知 (メインループの待機用)
    private readonly AutoResetEvent _signal = new(false);

    // 移動タスクの続きをメインスレッドで実行する
    private readonly MainThreadContext _context;

    public MonoApp(Ctx c)
    {
        _c = c;
        _context = new MainThreadContext(_signal);
    }

    public int Run()
    {
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; _stop = true; };

        var cm = _c.Cm;
        try
        {
            _c.ConfigFile = ResolveConfigPath(_c.ConfigFile);   // 以後の書き換えも同じファイルに行う
            cm.LoadConfig(_c.ConfigFile);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"[config] {ex.Message}");
            return 255;
        }

        // ---- スレーブ登録 (Perl版の require 'slave_xxx.pl') ----
        new EnergySlave(_c).Register();
        new AngleSlave(_c, isG: true).Register();    // slave_GrAngle.pl
        new AngleSlave(_c, isG: false).Register();   // slave_M2Angle.pl
        new GrSpeedSlave(_c).Register();
        new GrXSlave(_c).Register();
        new ConfigSlave(_c).Register();

        // ---- パラメータ読み込み ----
        _c.LoadParam();
        if (cm.SelectG(_c.Prm.GetValueOrDefault(Ctx.GratingKey)) == "")
        {
            if (cm.SelectG(cm.LinesValue[0]) == "")
            {
                Console.Error.WriteLine(_c.Error);
                return 255;
            }
            _c.SetLinesValue(cm.LinesValue[0]);
        }
        _c.ApplyEnergyOffset();
        _c.Params = new ParamStore(_c);
        _c.Params.LoadTable();

        // ---- STARS サーバへ接続 (1 本) ----
        _c.Tak = StarsClient.Connect(_c.NodeName, _c.Server, _c.Port, _c.KeyFile, _signal);
        if (_c.Tak == null)
        {
            Console.Error.WriteLine("Could not connect Stars server");
            return 255;
        }

        // 初期状態の問い合わせ。待っている間に他のクライアントから届いたコマンドは _c.Deferred に取っておく
        InitDeviceStates();

        // モータの状態変化を監視する
        foreach (string n in new[] { cm.CtlG, cm.CtlM, cm.CtlGrX, cm.CtlEncG, cm.CtlEncM,
                                      cm.MotorG, cm.MotorM, cm.MotorGrX })
            _c.Send($"System flgon {n}");

        // エンコーダの初期化
        _c.InitEnc(cm.EncoderG, 0);
        _c.InitEnc(cm.EncoderM, 0);
        _c.Send($"System flgon {cm.EncoderG}");
        _c.Send($"System flgon {cm.EncoderM}");
        _c.ReqValueEnc(cm.EncoderG, "INIT");
        _c.ReqValueEnc(cm.EncoderM, "INIT");

        _c.FlushData(true);

        SynchronizationContext.SetSynchronizationContext(_context);

        // 初期化中に届いていたメッセージを、初期化が済んだ状態で処理する
        var deferred = _c.Deferred.ToList();
        _c.Deferred.Clear();
        foreach (var (f, t, m) in deferred) Dispatch(f, t, m);

        int rc = MainLoop();

        _c.Tak?.Dispose();
        return rc;
    }

    /// <summary>設定ファイルの場所 (カレント → 実行ファイルのフォルダ)。見つからなければそのまま返し、読み込み時にエラーにする。</summary>
    private static string ResolveConfigPath(string file)
    {
        if (Path.IsPathRooted(file) || File.Exists(file)) return file;
        string alt = Path.Combine(AppContext.BaseDirectory, file);
        return File.Exists(alt) ? alt : file;
    }

    /// <summary>
    /// 各デバイスに接続されているか・リモートか・動作中か・現在値を、応答を待ちながら問い合わせる。
    /// (Perl版 mono の「$::tak_blk で blk_wtrd」の並び)
    /// </summary>
    private void InitDeviceStates()
    {
        var cm = _c.Cm;

        string rt = _c.BlkWtrdStr($"{cm.MotorG} hello");
        if (!(rt == "" || rt.Contains("Er:")))
        {
            _c.FlgConnectedG = 1;
            rt = _c.BlkWtrdStr($"{cm.CtlG} GetFunction");
            if (Capture(rt, @"@GetFunction\s+(\d+).*$", out string v)) _c.FlgRemoteG = (int)Perl.Num(v);
            rt = _c.BlkWtrdStr($"{cm.MotorG} IsBusy");
            if (Capture(rt, @"@IsBusy\s+(\d+).*$", out v)) _c.FlgBusyG = (int)Perl.Num(v);
            rt = _c.BlkWtrdStr($"{cm.MotorG} GetValue");
            if (Capture(rt, @"@GetValue\s+(\S+).*$", out v))
            {
                _c.PrevMotorValueG = v;
                double a = cm.PulseG2AngleG(Perl.Num(v));
                _c.PrevEncValueG = double.IsNaN(a) ? "" : Perl.F(a, 6);
            }
        }

        rt = _c.BlkWtrdStr($"{cm.MotorM} hello");
        if (!(rt == "" || rt.Contains("Er:")))
        {
            _c.FlgConnectedM = 1;
            rt = _c.BlkWtrdStr($"{cm.CtlM} GetFunction");
            if (Capture(rt, @"@GetFunction\s+(\d+).*$", out string v)) _c.FlgRemoteM = (int)Perl.Num(v);
            rt = _c.BlkWtrdStr($"{cm.MotorM} IsBusy");
            if (Capture(rt, @"@IsBusy\s+(\d+).*$", out v)) _c.FlgBusyM = (int)Perl.Num(v);
            rt = _c.BlkWtrdStr($"{cm.MotorM} GetValue");
            if (Capture(rt, @"@GetValue\s+(\S+).*$", out v))
            {
                _c.PrevMotorValueM = v;
                double a = cm.PulseM2AngleM(Perl.Num(v));
                _c.PrevEncValueM = double.IsNaN(a) ? "" : Perl.F(a, 6);
            }
        }

        rt = _c.BlkWtrdStr($"{cm.MotorGrX} hello");
        if (!(rt == "" || rt.Contains("Er:")))
        {
            _c.FlgConnectedGrX = 1;
            rt = _c.BlkWtrdStr($"{cm.CtlGrX} GetFunction");
            if (Capture(rt, @"@GetFunction\s+(\d+).*$", out string v)) _c.FlgRemoteGrX = (int)Perl.Num(v);
            rt = _c.BlkWtrdStr($"{cm.MotorGrX} IsBusy");
            if (Capture(rt, @"@IsBusy\s+(\d+).*$", out v)) _c.FlgBusyGrX = (int)Perl.Num(v);
            rt = _c.BlkWtrdStr($"{cm.MotorGrX} GetValue");
            if (Capture(rt, @"@GetValue\s+(\S+).*$", out v)) _c.PrevMotorValueGrX = v;
        }

        _c.FlgBusyMoveOrGrX = _c.FlgBusyGrX;
        _c.FlgMainBusy = _c.FlgBusyMoveOrGrX | _c.FlgBusyG | _c.FlgBusyM;
        _c.Master_PrevBusy = _c.FlgMainBusy;
    }

    private static bool Capture(string text, string pattern, out string value)
    {
        var m = Perl.Match(text, pattern);
        value = m.Success ? m.Groups[1].Value : "";
        return m.Success;
    }

    // ======================================================================
    // Mainloop: 接続を監視し、受信ごとにハンドラを呼ぶ。定期的な処理は無い。
    // ======================================================================
    private int MainLoop()
    {
        var tak = _c.Tak!;

        while (!_stop)
        {
            // メッセージ到着/切断/移動タスクの再開で起きる (時間切れは終了要求の確認のため)
            if (!_signal.WaitOne(200)) continue;

            bool alive = tak.Pump(Dispatch);
            Guarded(_context.RunPending);
            if (!alive)
            {
                Console.Error.WriteLine($"Connection to STARS server closed ({tak.NodeName}).");
                return 1;
            }
        }
        return 0;
    }

    /// <summary>
    /// 受信 1 件を処理し、それで進めるようになった移動タスクを次の受信より先に進める
    /// (応答の直後に届くイベントを取りこぼさないため)。
    /// </summary>
    private void Dispatch(string from, string to, string mess)
    {
        Guarded(() => _c.Handler(from, to, mess));
        Guarded(_context.RunPending);
    }

    /// <summary>1 件の処理で例外が出ても、他のメッセージの処理を続ける。</summary>
    private void Guarded(Action a)
    {
        try { a(); }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[error] {ex.GetType().Name}: {ex.Message}");
            if (_c.Debug) Console.Error.WriteLine(ex.StackTrace);
        }
    }
}
