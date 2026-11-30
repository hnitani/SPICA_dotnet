namespace Pm16c16Client;

// コマンド名の大文字小文字を区別しないための正規化。ノード名・サブノード名・パラメータは区別する。
internal sealed partial class Pm16cApp
{
    // コマンド表 (Pm16cDevice.Commands.cs) に無い、またはファームウェアによって表に載らないコマンド名
    private static readonly string[] ExtraCommands =
    [
        "getversion", "getversionno", "GetCtlIsBusy", "GetAllReplyEnable", "SetAllReplyEnable",
    ];

    private Dictionary<string, string>? _commandNames;

    /// <summary>コマンド名を正規の綴り (GetValue など) にそろえる。未知の語はそのまま。</summary>
    private string CanonCommand(string command)
    {
        if (_commandNames == null)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in _dc.CmdCtl.Keys.Concat(_dc.CmdCha.Keys).Concat(ExtraCommands)) d.TryAdd(c, c);
            _commandNames = d;
        }
        return _commandNames.TryGetValue(command, out var canon) ? canon : command;
    }
}
