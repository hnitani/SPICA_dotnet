using Lib_STARS;
using System.Text.RegularExpressions;

namespace MonoClient;

internal delegate string? CommandHandler(string from, string to, string mess);
internal delegate string ReplyHandler(string from, string to, string mess);
internal delegate void ChangedValueHandler(string from, string valG, string valM);
internal delegate void ChangedIsBusyHandler(bool flush);
internal delegate void ChangedMotorValueHandler(string from, string val);

/// <summary>
/// mono 全体の状態(Perl版の $::XXX グローバル変数群)と、各スレーブの登録表。
/// 処理本体は Mono.cs (受信ハンドラ)、EncoderMonitor.cs (エンコーダ監視)、Slaves/ (コマンド)、Moves/ (移動タスク) にある。
///
/// ハンドラの戻り値の約束事は Perl版と同じ:
///   null = 応答は後で非同期に返す / "" = エラー(<see cref="Error"/> の内容を返す) / それ以外 = 応答本文。
/// </summary>
internal sealed partial class Ctx
{
    // ---- 起動オプション/設定 --------------------------------------------
    public bool Debug;
    public string Error = "";

    /// <summary>設定ファイル (--config で変更)。</summary>
    public string ConfigFile = "mono.json";

    // 接続パラメータ。mono.json の connection で設定し、コマンドライン指定 (Cli*) があれば上書きする
    public string NodeName = "";
    public string Server = "";
    public string KeyFile = "";
    /// <summary>
    /// エンコーダ値の問い合わせ(blk_wt)の返信先に使う名前の前置き。メイン接続の子ノード名
    /// ("mono.blk.Energy.term1" など)で送り、返ってきた応答は Handler が BlkReply へ回す。
    /// </summary>
    public string BlockNode => NodeName + ".blk";
    public int Port;

    public double EncDiffMaxG = 0.000001;    // _ChangedValue を出す最小変化量
    public double EncDiffMaxM = 0.000001;
    // 起動したフォルダによらず同じ内容になるように、mono.exe のフォルダで読み書きする
    public string ParamFile = Path.Combine(AppContext.BaseDirectory, "parameters.txt");

    // ---- 状態 ------------------------------------------------------------
    public readonly Dictionary<string, string> Prm = new();

    // エンコーダ/モータの前回値。Perl版と同じく文字列で持つ (""=未取得, 比較は文字列一致)。
    public string PrevEncValueG = "";
    public string PrevEncValueM = "";
    public string PrevMotorValueG = "0";
    public string PrevMotorValueM = "0";
    public string PrevMotorValueGrX = "";

    // FlgBusyMoveOrGrX = Mono の移動 / GrX の移動 / GrX モータ のいずれかが動作中 (UpdateBusy で更新)
    public int FlgBusyMoveOrGrX, FlgBusyG, FlgBusyM, FlgBusyGrX;
    public bool FlgZerothHazard;
    public int FlgMainBusy, Master_PrevBusy;
    public int FlgConnectedG, FlgConnectedM, FlgConnectedGrX;
    public int FlgRemoteG, FlgRemoteM, FlgRemoteGrX;

    public readonly Common Cm;
    public StarsClient? Tak;      // STARS 接続 (Perl版の $::tak と $::tak_blk を 1 本にまとめたもの)

    /// <summary>
    /// 起動時の問い合わせ(BlkWtrd)の待ち中に届いた "@" 以外のメッセージ。
    /// 初期化が済む前に処理しないよう取っておき、初期化後にまとめて Handler へ渡す。
    /// </summary>
    public readonly List<(string from, string to, string mess)> Deferred = new();

    // ---- スレーブ登録表 ($::Command, $::Reply, ...) ----------------------
    public readonly Dictionary<string, CommandHandler> Command = new();
    public readonly Dictionary<string, ReplyHandler> Reply = new();
    public readonly Dictionary<string, ReplyHandler> BlkReply = new();
    public readonly Dictionary<string, ChangedMotorValueHandler> ChangedMotorValue = new();
    // sort(keys(...)) の順に呼ぶため並べ替え済みの辞書にする
    public readonly SortedDictionary<string, ChangedValueHandler> ChangedValue = new(StringComparer.Ordinal);
    public readonly SortedDictionary<string, ChangedIsBusyHandler> ChangedIsBusy = new(StringComparer.Ordinal);

    public Ctx()
    {
        Cm = new Common(this);
    }

    // ---- 共通ヘルパー ----------------------------------------------------
    /// <summary>メイン接続へ送信 (接続前なら何もしない)。</summary>
    public void Send(string msg) => Tak?.Send(ToEncoder(msg));

    /// <summary>送信して、応答は待たない (blk_wt)。応答は BlockNode 宛てで届き、BlkReply が処理する。</summary>
    public void BlkWt(string cmd)
    {
        if (Debug) Console.WriteLine("WT: " + cmd);
        Send(cmd);
    }

    /// <summary>送信して、"@" 応答を待つ (blk_wtrd。起動時の問い合わせ用)。失敗なら null。</summary>
    public (string from, string to, string mess)? BlkWtrd(string cmd)
    {
        if (Debug) Console.WriteLine("WT: " + cmd);
        var r = Tak?.Act(cmd, (f, t, m) => Deferred.Add((f, t, m)));
        if (r == null)
        {
            if (Debug) Console.WriteLine("Device error.");
            Error = "Device error.";
            return null;
        }
        if (Debug) Console.WriteLine($"{r.Value.from}>{r.Value.to} {r.Value.mess}");
        return r;
    }

    /// <summary>blk_wtrd のスカラー形式。"from>to mess"、失敗なら ""。</summary>
    public string BlkWtrdStr(string cmd)
    {
        var r = BlkWtrd(cmd);
        return r == null ? "" : $"{r.Value.from}>{r.Value.to} {r.Value.mess}";
    }

    /// <summary>parameters.txt の、選択中のグレーティング名の項目。</summary>
    public const string GratingKey = "Grating";
    /// <summary>parameters.txt の、回折格子ごとの EnergyOffset の項目 ("EnergyOffset.G800H=2.5")。</summary>
    public static string EnergyOffsetKey(string grating) => $"EnergyOffset.{grating}";

    /// <summary>選択中の回折格子の EnergyOffset を適用する。記録が無ければ 0。</summary>
    public void ApplyEnergyOffset()
    {
        string key = EnergyOffsetKey(Prm.GetValueOrDefault(GratingKey) ?? "");
        Cm.SetEnergyOffset("0");
        if (Prm.TryGetValue(key, out string? offset) && !Cm.SetEnergyOffset(offset))
            Console.Error.WriteLine($"[param] bad {key} '{offset}' in {ParamFile}; using 0");
    }

    // ---- parameters.txt --------------------------------------------------
    public void LoadParam()
    {
        if (!File.Exists(ParamFile)) return;
        foreach (string raw in File.ReadAllLines(ParamFile, Perl.Bytes))
        {
            string line = raw.TrimEnd('\r');
            if (line.StartsWith('#') || line == "") continue;
            var m = Perl.Match(line, @"^([^=]+)=(.+)");
            if (!m.Success) continue;
            Prm[m.Groups[1].Value] = m.Groups[2].Value;
        }
        // 以前の項目名 N0 で書かれたファイルは Grating に書き直す (定数の N0 と紛らわしいので改名した)
        if (Prm.Remove("N0", out string? old))
        {
            Prm.TryAdd(GratingKey, old);
            SaveParam();
        }
    }

    public void SaveParam()
    {
        try
        {
            using var w = new StreamWriter(ParamFile, false, Perl.Bytes) { NewLine = "\n" };
            w.WriteLine("#This file is generated by mono. Do not edit.");
            foreach (var kv in Prm) w.WriteLine($"{kv.Key}={kv.Value}");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[param] cannot write {ParamFile}: {ex.Message}");
        }
    }
}
