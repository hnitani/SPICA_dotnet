using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Pm16c04Sim;

// 2 軸補間 (C0... はコントローラ A,B、C1... は C,D)。
// 経路は再現せず、道のりに見合う時間をかけて 2 軸を現在位置から目標へ直線的に動かす。
internal sealed partial class VirtualPm16c04
{
    private bool Interpolation(string cmd)
    {
        var m = M(cmd, @"C(?<p>[01])(?<mode>ALN|RLN|ACP|ACN|RCP|RCN|AAC|RAC|ACC|RCC)(?<a>[0-9A-F])(?<b>[0-9A-F])"
                       + @"(?<v>[+-]?\d{1,9}(/[+-]?\d{1,9})+)");
        if (!m.Success) return false;

        string mode = m.Groups["mode"].Value;
        var v = m.Groups["v"].Value.Split('/').Select(s => (double)long.Parse(s)).ToArray();
        if (v.Length != (mode is "ALN" or "RLN" ? 2 : 4)) return false;
        if (!_remote) return true;

        int first = m.Groups["p"].Value == "0" ? 0 : 2;
        int a = Hex(m, "a"), b = Hex(m, "b");
        if (a == b || At(first).Busy || At(first + 1).Busy || _m[a].Busy || _m[b].Busy) return true;
        if (_m[a].Setup[0] == '0' || _m[b].Setup[0] == '0') return true;
        if (!Select(first, a) || !Select(first + 1, b)) return true;

        var x = _m[a];
        var y = _m[b];
        double sx = x.Position, sy = y.Position;
        // 相対指定は、現在位置を原点にする
        if (mode[0] == 'R')
            for (int i = 0; i < v.Length; i++) v[i] += i % 2 == 0 ? sx : sy;

        double ex = v[0], ey = v[1];
        double length;
        switch (mode[1..])
        {
            case "LN":
                length = Distance(sx, sy, ex, ey);
                break;
            case "CP":                                   // 中心指定の円弧 (CW)
            case "CN":
                length = Arc(sx, sy, ex, ey, v[2], v[3], clockwise: mode[2] == 'P');
                break;
            case "AC":                                   // 通過点指定の円弧
                length = Distance(sx, sy, v[2], v[3]) + Distance(v[2], v[3], ex, ey);
                break;
            default:                                     // 通過点 2 つの真円
                length = Distance(sx, sy, v[0], v[1]) + Distance(v[0], v[1], v[2], v[3]) + Distance(v[2], v[3], sx, sy);
                ex = sx;
                ey = sy;
                break;
        }

        double duration = length / SelectedSpeed(x);     // 合成速度は A (C) 側のモータの速度
        long tx = (long)ex, ty = (long)ey;
        Start(x, () => BeginPath(x, tx, duration));
        Start(y, () => BeginPath(y, ty, duration));
        return true;
    }

    private static double Distance(double x1, double y1, double x2, double y2) =>
        Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1));

    private static double Arc(double sx, double sy, double ex, double ey, double cx, double cy, bool clockwise)
    {
        double angle = Math.Atan2(ey - cy, ex - cx) - Math.Atan2(sy - cy, sx - cx);
        if (clockwise) angle = -angle;
        while (angle <= 0) angle += 2 * Math.PI;         // 目標が現在位置なら 1 周
        return Distance(sx, sy, cx, cy) * angle;
    }

    /// <summary>指定の時間で目標へ動かす (補間はリミットで切らない)。</summary>
    private void BeginPath(Motor m, long target, double duration)
    {
        m.From = m.Position;
        m.Target = Math.Clamp(target, -_posLimit, _posLimit);
        m.Duration = duration;
        m.Speed = SelectedSpeed(m);
        m.StartTick = Stopwatch.GetTimestamp();
        m.StopsOnLimit = false;
        m.HomeSearch = false;
        m.Cause = StopCause.None;
        m.Moving = true;
    }
}
