namespace MonoClient;

/// <summary>
/// コマンド名の大文字小文字を区別しないための変換。受信した指令のコマンド名を正式な表記に直してから
/// 各ハンドラへ渡す (応答の "@コマンド" も正式な表記になる)。引数はそのまま。
/// </summary>
internal static class CommandNames
{
    private static readonly Dictionary<string, string> Names = new[]
    {
        "hello", "help", "getversion", "listnodes", "flushdata", "listvalues",
        "GetValue", "SetValue", "SetValueF", "SetValueM2fix", "Stop", "IsBusy",
        "GetLinesValue", "SetLinesValue", "ListLinesValue",
        "CalcAngle", "CalcAngleM2fix", "CalcMotor", "GetMotorValue", "GetParameter",
        "AddSection", "RemoveSection",
    }.ToDictionary(n => n, StringComparer.OrdinalIgnoreCase);

    public static string Normalize(string mess)
    {
        int end = 0;
        while (end < mess.Length && !char.IsWhiteSpace(mess[end])) end++;
        return Names.TryGetValue(mess[..end], out string? name) ? name + mess[end..] : mess;
    }
}
