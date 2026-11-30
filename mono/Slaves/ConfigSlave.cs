using System.Globalization;
using System.Text.RegularExpressions;

namespace MonoClient;

/// <summary>
/// mono.Config ノード: mono.json の gratings の読み出し・書き換え・追加・削除。
/// 変更は mono.json に書き込んでから動作中の定数にも反映する。モータの動作中は変更しない。
/// </summary>
internal sealed class ConfigSlave
{
    private const string NodeName = "Config";
    private static readonly Regex NameRe = new(@"^[A-Za-z0-9_\-]+$");
    private static readonly Regex JsonNumberRe = new(@"^-?(0|[1-9]\d*)(\.\d+)?([eE][+-]?\d+)?$");

    private readonly Ctx _c;
    private Common Cm => _c.Cm;

    public ConfigSlave(Ctx c) => _c = c;

    public void Register() => _c.Command[NodeName] = Handle;

    private string? Handle(string from, string to, string mess)
    {
        if (mess.StartsWith('_') || mess.StartsWith('@')) return null;
        string[] a = mess.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        switch (a.Length == 0 ? "" : a[0])
        {
            case "help" when a.Length == 1: return "help GetValue SetValue AddSection RemoveSection";
            case "GetValue" when a.Length == 3: return GetValue(a[1], a[2]);
            case "SetValue" when a.Length == 4: return SetValue(a[1], a[2], a[3]);
            case "AddSection" when a.Length == 2: return AddSection(a[1]);
            case "RemoveSection" when a.Length == 2: return RemoveSection(a[1]);
            default: return Fail("Bad command or parameter.");
        }
    }

    private string Fail(string error)
    {
        _c.Error = error;
        return "";
    }

    private string GetValue(string grating, string key)
    {
        if (!Cm.HasGrating(grating)) return Fail($"No such section. ({grating})");
        if (!Common.IsGratingKey(key)) return Fail($"No such item. ({key})");
        return Cm.GetGratingValue(grating, key).ToString(CultureInfo.InvariantCulture);
    }

    private string SetValue(string grating, string key, string value)
    {
        if (!Cm.HasGrating(grating)) return Fail($"No such section. ({grating})");
        if (!Common.IsGratingKey(key)) return Fail($"No such item. ({key})");
        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || !double.IsFinite(v))
            return Fail("Bad value.");
        // 換算式の割る数になる値
        if ((key == "N0" && v <= 0) || ((key == "rA" || key == "rB") && v == 0)) return Fail("Bad value.");
        if (IsMoving()) return Fail("Busy.");

        // 指定された表記がそのまま JSON の数値ならそのまま書く
        string number = JsonNumberRe.IsMatch(value) ? value : v.ToString("R", CultureInfo.InvariantCulture);
        if (!Write(() => GratingFile.SetValue(_c.ConfigFile, grating, key, number, Validate))) return "";
        Cm.SetGratingValue(grating, key, v);
        if (grating == Selected) Reapply();
        else if (key == "GxPosition") _c.FlushData(true);
        return "Ok:";
    }

    private string AddSection(string grating)
    {
        if (!NameRe.IsMatch(grating)) return Fail("Bad name. (A-Z a-z 0-9 _ - only)");
        if (Cm.HasGrating(grating)) return Fail($"Section already exists. ({grating})");
        if (IsMoving()) return Fail("Busy.");

        string source = Selected;
        var values = Common.AllGratingKeys
            .Select(k => (k, Cm.GetGratingValue(source, k).ToString("R", CultureInfo.InvariantCulture)));
        if (!Write(() => GratingFile.AddSection(_c.ConfigFile, grating, values, Validate))) return "";
        Cm.AddGrating(grating, source);
        // 同じ名前を以前に削除していた場合の EnergyOffset は引き継がない
        if (_c.Prm.Remove(Ctx.EnergyOffsetKey(grating))) _c.SaveParam();
        return "Ok:";
    }

    private string RemoveSection(string grating)
    {
        if (!Cm.HasGrating(grating)) return Fail($"No such section. ({grating})");
        if (grating == Selected) return Fail("The selected section cannot be removed.");
        if (IsMoving()) return Fail("Busy.");

        if (!Write(() => GratingFile.RemoveSection(_c.ConfigFile, grating, Validate))) return "";
        Cm.RemoveGrating(grating);
        if (_c.Prm.Remove(Ctx.EnergyOffsetKey(grating))) _c.SaveParam();
        return "Ok:";
    }

    private string Selected => _c.Prm.GetValueOrDefault(Ctx.GratingKey) ?? "";

    private bool IsMoving() => (_c.FlgMainBusy | _c.FlgBusyGrX | _c.FlgMoveGrX) != 0;

    private bool Write(Action write)
    {
        try
        {
            write();
            return true;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"[config] {ex.Message}");
            _c.Error = $"Could not write configuration file. ({ex.Message.ReplaceLineEndings(" ")})";
            return false;
        }
    }

    /// <summary>書き込む前の検査: 起動時と同じ読み込みができること。</summary>
    private static void Validate(string path) => new Common(new Ctx()).LoadConfig(path);

    /// <summary>選択中の回折格子の値が変わったので、定数を入れ直してエンコーダを読み直す。</summary>
    private void Reapply()
    {
        Cm.SelectG(Selected);
        _c.PrevEncValueG = "0";
        _c.PrevEncValueM = "0";
        _c.FlushData(true);
        _c.RefreshEncValues();
    }
}
