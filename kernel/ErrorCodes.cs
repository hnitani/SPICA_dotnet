namespace StarsKernel;

/// <summary>
/// エラー応答の書式。先頭の "Er:" は固定で、その後ろにエラーコードとメッセージを付ける
/// (例: "Er: E301 Command denied.")。
/// </summary>
internal static class ErrorCodes
{
    public const string ParameterNotEnough = "E101";  // 引数が足りない
    public const string CommandNotFound = "E102";     // コマンドが無い、または引数不足
    public const string NodeDown = "E201";            // 宛先ノードが接続していない
    public const string AlreadyInList = "E202";       // flgon: 登録済み
    public const string NotInList = "E203";           // flgoff: 未登録
    public const string ListVoid = "E204";            // flgoff: 登録が1つも無い
    public const string CommandDenied = "E301";       // CommandDeny / CommandAllow で拒否
    public const string PermissionDenied = "E302";    // 管理者ノードではない
    public const string BadNodeOrKey = "E401";        // ノード名または鍵が不正
    public const string BadHost = "E402";             // 接続元ホストが許可されていない
    public const string AlreadyExists = "E403";       // 同名ノードが接続済み
    public const string RegistrationTimeout = "E404"; // 登録までの猶予時間を超えた

    public static string Er(string code, string message) => $"Er: {code} {message}";
}
