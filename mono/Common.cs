using System.Reflection;
using System.Text.Json;

namespace MonoClient;

/// <summary>
/// common.pl の移植。ノード名・機械定数・角度/パルス/エネルギーの変換式と範囲チェック。
/// ノード名・機械定数・グレーティング毎の定数・GrX 位置は外部ファイル mono.json にあり、
/// 起動時に <see cref="LoadConfig"/> で読み込む (コード側に既定値は持たない)。
/// </summary>
internal sealed class Common
{
    private readonly Ctx _c;

    public Common(Ctx c)
    {
        _c = c;
    }

    // 以下のフィールドは mono.json から LoadConfig がリフレクションで設定する
#pragma warning disable CS0649
    // ---- ノード名 -------------------------------------------------------
    public string CtlG = "";
    public string CtlM = "";
    public string CtlGrX = "";
    public string CtlEncG = "";
    public string CtlEncM = "";
    public string MotorG = "";
    public string MotorM = "";
    public string EncoderG = "";
    public string EncoderM = "";
    public string MotorGrX = "";
    public string MonitorCtlNode = "";   // GrX 移動時に出し入れするモニタ (GrXMove)

    /// <summary>エンコーダのカウント値から角度への換算 (mono.json の channels)。</summary>
    public EncoderChannel ChannelG { get; private set; } = null!;
    public EncoderChannel ChannelM { get; private set; } = null!;

    /// <summary>選べるグレーティング名 (mono.json の gratings の並び順)。</summary>
    public string[] LinesValue { get; private set; } = Array.Empty<string>();

    /// <summary>GrX の位置名 → パルス値 (各グレーティングの GxPosition。LoadConfig で作る)。</summary>
    public readonly Dictionary<string, double> GxPositionValue = new();

    // ---- 動作の指定 -----------------------------------------------------
    public bool SyncGrX;                      // SetLinesValue で GrX も動かす
    public bool SyncMonitor;                  // SetLinesValue で GrX を動かすときモニタ (MonitorCtlNode) も出し入れする

    // ---- 機械定数 -------------------------------------------------------
    /// <summary>選択中の回折格子の EnergyOffset (eV)。mono.json ではなく parameters.txt に記録する (プロパティなので読み込み対象外)。</summary>
    public double EnergyOffset { get; private set; }
    public double CollisionHazard;            // ThG > ThM + この値 => 衝突
    public double ZerothHazard;               // ThG < ThM + この値 => 0次光

    public double G_Angle_Max;
    public double G_Angle_Min;
    public double M_Angle_Max;
    public double M_Angle_Min;

    public double Energy_M_Angle_Min;        // M2,G連動駆動時のM2角度の最小値
    public double Energy_Min_for_M_Angle;   // M2角度の最大値を決めるエネルギー最小値(eV)

    public double G_Speed_Max;
    public double G_Speed_Min;

    public double hc;                    // λ(Å) = hc / Energy(eV)
    public double K0;                    // High Energy (Low Energy: 89.99905425)

    public double LG;
    public double ThG0;
    public double XG0;
    public double LM;
    public double ThM0;
    public double XM0;

    public double EPOffsetG;                // 2025.11.7
    public double EPOffsetM;               // 2025.11.7

    public double A2PFactorG;
    public double A2PFactorM;
    public double POffsetG;
    public double POffsetM;

    // ---- グレーティング選択で変わる値 ----------------------------------
    public double N0;                               // 1mmあたりの線の本数
    public double AOffsetG;
    public double AOffsetM;
    public double rA;                               // Gから0次光の焦点までの距離(負)
    public double rB;                               // Gから出射スリットまでの距離(正)
    public double n20;                              // defocusパラメータ
    public double GEncoderOffset;                   // エンコーダ換算式の OFFSET (G)
    public double M2EncoderOffset;                  // エンコーダ換算式の OFFSET (M2)

#pragma warning restore CS0649

    /// <summary>グレーティング毎の定数 (mono.json の gratings)。</summary>
    private sealed record Grating(double N0, double AOffsetG, double AOffsetM, double rA, double rB, double n20, double GxPosition,
                                  double GEncoderOffset, double M2EncoderOffset);
    private readonly Dictionary<string, Grating> _gratings = new(StringComparer.Ordinal);

    /// <summary>common_SelectG: グレーティングを切り替える。不正な名前なら Error を設定して "" を返す。</summary>
    public string SelectG(string? g)
    {
        if (g == null || !_gratings.TryGetValue(g, out var gr))
        {
            _c.Error = "Bad value. (must be " + string.Join(" ", LinesValue) + ")";
            return "";
        }
        N0 = gr.N0; AOffsetG = gr.AOffsetG; AOffsetM = gr.AOffsetM;
        rA = gr.rA; rB = gr.rB; n20 = gr.n20;
        GEncoderOffset = gr.GEncoderOffset; M2EncoderOffset = gr.M2EncoderOffset;
        return g;
    }

    // ---- gratings の参照と変更 (mono.Config 用。mono.json への書き込みは GratingFile) ----
    public static IReadOnlyList<string> AllGratingKeys => GratingKeys;
    public static bool IsGratingKey(string key) => Array.IndexOf(GratingKeys, key) >= 0;
    public bool HasGrating(string name) => _gratings.ContainsKey(name);

    public double GetGratingValue(string name, string key)
    {
        var g = _gratings[name];
        return key switch
        {
            "N0" => g.N0, "AOffsetG" => g.AOffsetG, "AOffsetM" => g.AOffsetM,
            "rA" => g.rA, "rB" => g.rB, "n20" => g.n20, "GxPosition" => g.GxPosition,
            "GEncoderOffset" => g.GEncoderOffset, "M2EncoderOffset" => g.M2EncoderOffset,
            _ => throw new ArgumentException(key),
        };
    }

    /// <summary>値を変える。選択中の回折格子に反映するには、続けて <see cref="SelectG"/> を呼ぶ。</summary>
    public void SetGratingValue(string name, string key, double v)
    {
        var g = _gratings[name];
        _gratings[name] = key switch
        {
            "N0" => g with { N0 = v }, "AOffsetG" => g with { AOffsetG = v }, "AOffsetM" => g with { AOffsetM = v },
            "rA" => g with { rA = v }, "rB" => g with { rB = v }, "n20" => g with { n20 = v },
            "GxPosition" => g with { GxPosition = v },
            "GEncoderOffset" => g with { GEncoderOffset = v }, "M2EncoderOffset" => g with { M2EncoderOffset = v },
            _ => throw new ArgumentException(key),
        };
        if (key == "GxPosition") GxPositionValue[name] = v;
    }

    /// <summary>source と同じ値のグレーティングを末尾に追加する。</summary>
    public void AddGrating(string name, string source)
    {
        _gratings.Add(name, _gratings[source]);
        LinesValue = LinesValue.Append(name).ToArray();
        GxPositionValue[name] = _gratings[name].GxPosition;
    }

    public void RemoveGrating(string name)
    {
        _gratings.Remove(name);
        LinesValue = LinesValue.Where(n => n != name).ToArray();
        GxPositionValue.Remove(name);
    }

    // ---- 角度 <=> パルス ------------------------------------------------
    public double AngleG2PulseG(double angle) =>
        Perl.CInt((LG * Math.Sin((angle + ThG0 + AOffsetG) * Math.PI / 180) - XG0) * A2PFactorG) + POffsetG + EPOffsetG;

    public double PulseG2AngleG(double pulse) =>
        Math.Asin(((pulse - POffsetG - EPOffsetG) / A2PFactorG + XG0) / LG) * 180 / Math.PI - ThG0 - AOffsetG;

    public double AngleM2PulseM(double angle) =>
        Perl.CInt((LM * Math.Sin((angle + ThM0 + AOffsetM) * Math.PI / 180) - XM0) * A2PFactorM) + POffsetM + EPOffsetM;

    public double PulseM2AngleM(double pulse) =>
        Math.Asin(((pulse - POffsetM - EPOffsetM) / A2PFactorM + XM0) / LM) * 180 / Math.PI - ThM0 - AOffsetM;

    // ---- 偏角同期モード (長さの単位が m) --------------------------------
    /// <summary>波長(Å) → (thG, thM)。計算不能(複素数)なら Error を設定して null。</summary>
    public (double thG, double thM)? Wavelength2SyncAngle(double lambdaa)
    {
        double lambda = lambdaa / 1e10;
        double n0 = N0 * 1e3;

        double maxlama = hc / Energy_Min_for_M_Angle;
        double maxlam = maxlama / 1e10;

        double a = -(1 / rA + 1 / rB);
        double b = 2 * n0 * maxlam / rA;
        double c = 1 / rA + 1 / rB - Math.Pow(n0, 2) * Math.Pow(maxlam, 2) / rA + n20 * maxlam;

        double beta = Math.Asin((-b - Math.Sqrt(b * b - 4 * a * c)) / (2 * a));
        double alpha = Math.Asin(n0 * maxlam - Math.Sin(beta));

        if (double.IsNaN(beta) || double.IsNaN(alpha)) return OutOfRange();

        beta = Math.Asin(n0 * lambda - Math.Sin(alpha));
        if (double.IsNaN(beta)) return OutOfRange();
        double thM = Round6((180 - alpha * 180 / Math.PI + beta * 180 / Math.PI) / 2);
        double thG = Round6(Wavelength2AngleG(lambdaa, thM));

        if (lambda > maxlam) return (thG, thM);

        a = -(1 / rA + 1 / rB);
        b = 2 * n0 * lambda / rA;
        c = 1 / rA + 1 / rB - Math.Pow(n0, 2) * Math.Pow(lambda, 2) / rA + n20 * lambda;

        beta = Math.Asin((-b - Math.Sqrt(b * b - 4 * a * c)) / (2 * a));
        alpha = Math.Asin(n0 * lambda - Math.Sin(beta));

        if (double.IsNaN(beta) || double.IsNaN(alpha)) return OutOfRange();

        thM = Round6((180 - alpha * 180 / Math.PI + beta * 180 / Math.PI) / 2);
        if (thM < Energy_M_Angle_Min) thM = Energy_M_Angle_Min;

        // K0 の反映が分かりにくいので、ここから偏角固定を呼ぶ (Perl版と同じ)
        thG = Round6(Wavelength2AngleG(lambdaa, thM));
        return (thG, thM);
    }

    private (double, double)? OutOfRange()
    {
        _c.Error = "Out of range.";
        return null;
    }

    /// <summary>sprintf("%f") で 6 桁に丸めた値へ (Perl版は文字列化してから再び数値として使う)。</summary>
    private static double Round6(double v) => Perl.Num(Perl.F(v, 6));

    public (double thG, double thM)? Energy2SyncAngle(double energy, bool raw)
    {
        if (!raw) energy -= EnergyOffset;
        double lambda = hc / energy;
        return Wavelength2SyncAngle(lambda);
    }

    // ---- 固定偏角モード (長さの単位が Å) --------------------------------
    public double Wavelength2AngleG(double lambda, double thM)
    {
        double k = K0 - thM;
        double n0 = N0 / 1e7;
        return 90 + Math.Asin((n0 * lambda) / (2 * Math.Cos(k * Math.PI / 180))) * 180 / Math.PI - k;
    }

    public double Energy2AngleG(double energy, double thM, bool raw)
    {
        if (!raw) energy -= EnergyOffset;
        double lambda = hc / energy;
        return Wavelength2AngleG(lambda, thM);
    }

    // ---- エンコーダの読み値から波長/エネルギー ---------------------------
    public double Angle2Wavelength(double thG, double thM)
    {
        double n0 = N0 / 1e7;
        thG *= Math.PI / 180;
        thM *= Math.PI / 180;
        double k0 = K0 * Math.PI / 180;
        return 2 * Math.Cos(k0 - thM) * Math.Sin(thG - thM + k0 - Math.PI / 2) / n0;
    }

    public double Angle2Energy(double thG, double thM, bool raw)
    {
        double lambda = Angle2Wavelength(thG, thM);
        if (lambda == 0) return 0;
        double energy = hc / lambda;
        if (!raw) energy += EnergyOffset;
        return energy;
    }

    // ---- Wavelength ノードの値 (Energy ノードが基準: λ = hc / Energy) ----
    // 上の Wavelength* / Angle2Wavelength は EnergyOffset を含まない回折格子の式の波長。
    public double Angle2NodeWavelength(double thG, double thM)
    {
        double energy = Angle2Energy(thG, thM, false);
        return energy == 0 ? 0 : hc / energy;
    }

    /// <summary>Wavelength ノードに指定された波長(Å) を Energy ノードの値(eV) にする。</summary>
    public double NodeWavelength2Energy(double lambda) => hc / lambda;

    /// <summary>換算後のエンコーダ値 (<see cref="Ctx"/> の FromEncoder 参照) を角度の文字列 (6 桁) にする。</summary>
    public string EncG2AngleG(string enc) => Perl.F(Perl.Num(enc), 6);
    public string EncM2AngleM(string enc) => Perl.F(Perl.Num(enc), 6);

    // ---- チェック -------------------------------------------------------
    /// <summary>範囲チェック。null は「指定なし」。NG なら Error を設定して false。</summary>
    public bool CheckAngle(double? thG, double? thM)
    {
        _c.Error = "";
        if (thG is double g0 && double.IsNaN(g0)) { _c.Error += $"ThG ({Perl.Str(g0)}) out of value)"; return false; }
        if (thM is double m0 && double.IsNaN(m0)) { _c.Error += $"ThM ({Perl.Str(m0)}) out of value)"; return false; }
        if (thG is double g && (g > G_Angle_Max || g < G_Angle_Min))
            _c.Error += $"ThG out of range ({Perl.Str(G_Angle_Min)} < ThG <{Perl.Str(G_Angle_Max)})";
        if (thM is double m && (m > M_Angle_Max || m < M_Angle_Min))
        {
            if (_c.Error != "") _c.Error += ", ";
            _c.Error += $"ThM out of range ({Perl.Str(M_Angle_Min)} < ThM <{Perl.Str(M_Angle_Max)})";
        }
        return _c.Error == "";
    }

    /// <summary>移動先の衝突と 0 次光のチェック。NG なら Error を設定して false。</summary>
    public bool CheckHazard(double thG, double thM)
    {
        _c.Error = "";
        if (thG - thM > CollisionHazard) _c.Error = "CollisionHazard.";
        else if (thG - thM < ZerothHazard) _c.Error = "Zero-th order light hazard.";
        return _c.Error == "";
    }

    /// <summary>G の速度が範囲内か。NG なら Error を設定して false。</summary>
    public bool CheckSpeed(string spd)
    {
        _c.Error = "";
        if (spd != "")
        {
            double v = Perl.Num(spd);
            if (v > G_Speed_Max || v < G_Speed_Min)
                _c.Error += $"Speed G out of range ({Perl.Str(G_Speed_Min)} <= SpeedG <= {Perl.Str(G_Speed_Max)})";
        }
        return _c.Error == "";
    }

    public bool SetEnergyOffset(string val)
    {
        _c.Error = "";
        if (!Perl.IsMatch(val, @"^[-+]?(\d+[\.]?\d*|\.\d+)$"))
        {
            _c.Error += "Bad parameter.";
            return false;
        }
        EnergyOffset = Perl.Num(val);
        return true;
    }

    // ---- mono.json ----------------------------------------------------
    private static readonly string[] GratingKeys = { "N0", "AOffsetG", "AOffsetM", "rA", "rB", "n20", "GxPosition",
                                                     "GEncoderOffset", "M2EncoderOffset" };

    /// <summary>
    /// mono.json を読み込んで、STARS 接続パラメータ (Ctx 側に設定)、ノード名・機械定数・グレーティング定数・GrX 位置 (グレーティング毎の GxPosition) を設定する。
    /// 形式: { "connection": {server,port,nodeName,keyFile}, "options": {名前:true/false}, "nodes": {名前:文字列}, "constants": {名前:数値},
    ///        "channels": {"G"/"M2":{Calc,Factor,Format}}, "gratings": {グレーティング名:{N0,AOffsetG,AOffsetM,rA,rB,n20,GxPosition,GEncoderOffset,M2EncoderOffset}} }
    /// (// コメントと末尾カンマ可)。名前は Common の public フィールド名。
    /// 足りない項目・未知の名前・型違いは <see cref="InvalidDataException"/>。
    /// </summary>
    public void LoadConfig(string path)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            });
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"{path}: JSON の書式が正しくありません ({ex.Message})");
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException($"{path}: 最上位はオブジェクトにしてください");
            foreach (var p in root.EnumerateObject())
                if (p.Name is not ("connection" or "options" or "nodes" or "constants" or "channels" or "gratings"))
                    throw new InvalidDataException($"{path}: 未知の項目 '{p.Name}' (connection / options / nodes / constants / channels / gratings のみ)");

            LoadConnection(Require(root, "connection", JsonValueKind.Object, path), path);

            // 設定対象のフィールド (グレーティング毎の値は gratings 側で設定する)
            var sections = new[] { (name: "options", type: typeof(bool)), (name: "nodes", type: typeof(string)),
                                   (name: "constants", type: typeof(double)) };
            var fields = typeof(Common).GetFields(BindingFlags.Public | BindingFlags.Instance)
                .Where(f => !f.IsInitOnly && sections.Any(s => s.type == f.FieldType))
                .Where(f => Array.IndexOf(GratingKeys, f.Name) < 0)
                .ToDictionary(f => f.Name);
            var seen = new HashSet<string>();

            foreach (var (section, type) in sections)
            {
                foreach (var p in Require(root, section, JsonValueKind.Object, path).EnumerateObject())
                {
                    if (!fields.TryGetValue(p.Name, out var f))
                        throw new InvalidDataException($"{path}: {section}.{p.Name} は未知の名前です");
                    if (f.FieldType != type)
                        throw new InvalidDataException($"{path}: {p.Name} は {sections.First(s => s.type == f.FieldType).name} に書いてください");
                    object value = type == typeof(bool) ? GetBool(p, path, section)
                                 : type == typeof(string) ? GetString(p, path, section)
                                 : GetNumber(p, path, section);
                    f.SetValue(this, value);
                    seen.Add(p.Name);
                }
            }
            var missing = fields.Keys.Where(k => !seen.Contains(k)).ToList();
            if (missing.Count > 0)
                throw new InvalidDataException($"{path}: 次の項目がありません: {string.Join(", ", missing)}");

            var channels = Require(root, "channels", JsonValueKind.Object, path);
            foreach (var p in channels.EnumerateObject())
                if (p.Name is not ("G" or "M2"))
                    throw new InvalidDataException($"{path}: channels.{p.Name} は未知の名前です (G / M2 のみ)");
            ChannelG = LoadChannel(channels, "G", path);
            ChannelM = LoadChannel(channels, "M2", path);

            // グレーティング
            _gratings.Clear();
            var names = new List<string>();
            foreach (var g in Require(root, "gratings", JsonValueKind.Object, path).EnumerateObject())
            {
                if (g.Value.ValueKind != JsonValueKind.Object)
                    throw new InvalidDataException($"{path}: gratings.{g.Name} はオブジェクトにしてください");
                var vals = new Dictionary<string, double>();
                foreach (var p in g.Value.EnumerateObject())
                {
                    if (Array.IndexOf(GratingKeys, p.Name) < 0)
                        throw new InvalidDataException($"{path}: gratings.{g.Name}.{p.Name} は未知の名前です ({string.Join("/", GratingKeys)})");
                    vals[p.Name] = GetNumber(p, path, "gratings." + g.Name);
                }
                var lack = GratingKeys.Where(k => !vals.ContainsKey(k)).ToList();
                if (lack.Count > 0)
                    throw new InvalidDataException($"{path}: gratings.{g.Name} に次の項目がありません: {string.Join(", ", lack)}");
                _gratings[g.Name] = new Grating(vals["N0"], vals["AOffsetG"], vals["AOffsetM"], vals["rA"], vals["rB"], vals["n20"], vals["GxPosition"],
                                           vals["GEncoderOffset"], vals["M2EncoderOffset"]);
                names.Add(g.Name);
            }
            if (names.Count == 0) throw new InvalidDataException($"{path}: gratings が空です");
            LinesValue = names.ToArray();

            // GrX の位置 = 各グレーティングの GxPosition
            GxPositionValue.Clear();
            foreach (var n in names) GxPositionValue[n] = _gratings[n].GxPosition;
        }
    }

    private static readonly string[] ChannelKeys = { "Calc", "Factor", "Format" };

    /// <summary>channels.&lt;name&gt; を読む。Factor は数値か、式の文字列。</summary>
    private static EncoderChannel LoadChannel(JsonElement channels, string name, string path)
    {
        string where = "channels." + name;
        var section = Require(channels, name, JsonValueKind.Object, path);
        var vals = new Dictionary<string, string>();
        foreach (var p in section.EnumerateObject())
        {
            if (Array.IndexOf(ChannelKeys, p.Name) < 0)
                throw new InvalidDataException($"{path}: {where}.{p.Name} は未知の名前です ({string.Join("/", ChannelKeys)})");
            bool numeric = p.Name == "Factor" && p.Value.ValueKind == JsonValueKind.Number;
            vals[p.Name] = numeric ? p.Value.GetRawText() : GetString(p, path, where);
        }
        var lack = ChannelKeys.Where(k => !vals.ContainsKey(k)).ToList();
        if (lack.Count > 0)
            throw new InvalidDataException($"{path}: {where} に次の項目がありません: {string.Join(", ", lack)}");
        try { return new EncoderChannel(vals["Calc"], vals["Factor"], vals["Format"]); }
        catch (InvalidDataException ex) { throw new InvalidDataException($"{path}: {where}: {ex.Message}"); }
    }

    private static readonly string[] ConnectionKeys = { "server", "port", "nodeName", "keyFile" };

    private void LoadConnection(JsonElement section, string path)
    {
        foreach (var p in section.EnumerateObject())
            if (Array.IndexOf(ConnectionKeys, p.Name) < 0)
                throw new InvalidDataException($"{path}: connection.{p.Name} は未知の名前です ({string.Join("/", ConnectionKeys)})");
        var lack = ConnectionKeys.Where(k => !section.TryGetProperty(k, out _)).ToList();
        if (lack.Count > 0)
            throw new InvalidDataException($"{path}: connection に次の項目がありません: {string.Join(", ", lack)}");

        foreach (var p in section.EnumerateObject())
        {
            if (p.Name == "port")
            {
                double port = GetNumber(p, path, "connection");
                if (port != Math.Floor(port) || port < 1 || port > 65535)
                    throw new InvalidDataException($"{path}: connection.port は 1～65535 の整数にしてください");
                _c.Port = (int)port;
                continue;
            }
            string v = GetString(p, path, "connection");
            if (v == "") throw new InvalidDataException($"{path}: connection.{p.Name} が空です");
            if (p.Name == "server") _c.Server = v;
            else if (p.Name == "nodeName") _c.NodeName = v;
            else _c.KeyFile = v;
        }
    }

    private static JsonElement Require(JsonElement obj, string name, JsonValueKind kind, string path)
    {
        if (!obj.TryGetProperty(name, out var el)) throw new InvalidDataException($"{path}: '{name}' がありません");
        if (el.ValueKind != kind) throw new InvalidDataException($"{path}: '{name}' の型が違います");
        return el;
    }

    private static double GetNumber(JsonProperty p, string path, string where)
    {
        if (p.Value.ValueKind != JsonValueKind.Number || !p.Value.TryGetDouble(out double d))
            throw new InvalidDataException($"{path}: {where}.{p.Name} は数値にしてください");
        return d;
    }

    private static bool GetBool(JsonProperty p, string path, string where)
    {
        if (p.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw new InvalidDataException($"{path}: {where}.{p.Name} は true か false にしてください");
        return p.Value.GetBoolean();
    }

    private static string GetString(JsonProperty p, string path, string where)
    {
        if (p.Value.ValueKind != JsonValueKind.String)
            throw new InvalidDataException($"{path}: {where}.{p.Name} は文字列にしてください");
        return p.Value.GetString() ?? "";
    }
}
