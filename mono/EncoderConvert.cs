using System.Globalization;
using System.Text.RegularExpressions;

namespace MonoClient;

/// <summary>1 軸分のエンコーダ換算の設定 (mono.json の channels)。OFFSET は回折格子ごとの値 (gratings) を使う。</summary>
internal sealed class EncoderChannel
{
    private static readonly Regex FormatRe = new(@"^(?<pre>[^%]*)%(?<prec>\.\d+)?(?<conv>[fdeg])(?<post>[^%]*)$");

    private readonly Expr _calc;
    private readonly double _factor;
    private readonly Match _format;

    /// <summary>式か書式が不正なら <see cref="InvalidDataException"/>。</summary>
    public EncoderChannel(string calc, string factor, string format)
    {
        _calc = Expr.Parse(calc, "INPUT", "FACTOR", "OFFSET");
        _factor = Expr.Parse(factor).Eval();
        _format = FormatRe.Match(format);
        if (!_format.Success) throw new InvalidDataException($"unsupported format '{format}'");
    }

    /// <summary>カウント値を換算して書式を適用した文字列にする。計算できなければ null。offset は式の OFFSET。</summary>
    public string? Convert(double raw, double offset)
    {
        double x = _calc.Eval(raw, _factor, offset);
        if (!double.IsFinite(x)) return null;
        int prec = _format.Groups["prec"].Success
            ? int.Parse(_format.Groups["prec"].Value[1..], CultureInfo.InvariantCulture) : 6;
        string body = _format.Groups["conv"].Value switch
        {
            "f" => x.ToString("F" + prec, CultureInfo.InvariantCulture),
            "e" => x.ToString((prec == 0 ? "0" : "0." + new string('0', prec)) + "e+00", CultureInfo.InvariantCulture),
            "g" => x.ToString("G" + Math.Max(prec, 1), CultureInfo.InvariantCulture),
            _ => Math.Truncate(x).ToString("F0", CultureInfo.InvariantCulture),
        };
        return _format.Groups["pre"].Value + body + _format.Groups["post"].Value;
    }
}

/// <summary>
/// エンコーダのノードとのやり取りの変換。mono の中では「エンコーダに GetValue を送ると角度が返る」ものとして扱い、
/// 送受信の出入口でだけ、カウント値の読み出し (GetRawValue) と角度への換算を行う。
/// </summary>
internal sealed partial class Ctx
{
    private const string RawReply = "@GetRawValue";

    private bool IsEncoder(string node) => node == Cm.EncoderG || node == Cm.EncoderM;

    /// <summary>送信するメッセージ: エンコーダへの "GetValue" は "GetRawValue" にする。</summary>
    private string ToEncoder(string msg)
    {
        const string command = " GetValue";
        if (!msg.EndsWith(command, StringComparison.Ordinal)) return msg;
        string address = msg[..^command.Length];                    // "[返信先>]ノード"
        return IsEncoder(address[(address.IndexOf('>') + 1)..]) ? address + " GetRawValue" : msg;
    }

    /// <summary>
    /// 受信した応答: "@GetRawValue カウント値" は "@GetValue 角度" にする。
    /// エラーの応答 (System からの "is down" を含む) はコマンド名だけを直す。
    /// </summary>
    private string FromEncoder(string from, string mess)
    {
        if (mess != RawReply && !mess.StartsWith(RawReply + " ", StringComparison.Ordinal)) return mess;
        string body = mess[RawReply.Length..].Trim();
        if (IsEncoder(from) && body != "" && !body.Contains("Er:"))
        {
            if (!double.TryParse(body, NumberStyles.Float, CultureInfo.InvariantCulture, out double raw))
                body = $"Er: Bad encoder value. ({body})";
            else
                body = (from == Cm.EncoderG ? Cm.ChannelG.Convert(raw, Cm.GEncoderOffset)
                                            : Cm.ChannelM.Convert(raw, Cm.M2EncoderOffset)) ?? "Er: Calculation error.";
        }
        return "@GetValue " + body;
    }
}
