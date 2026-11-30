using System.Globalization;

namespace ErxcClient;

/// <summary>
/// 計算式 (旧 config.pl の @::Calc / @::Factor が Perl の eval で評価していたもの) の小さな評価器。
/// 数値、変数 (INPUT / FACTOR / OFFSET)、+ - * / ( )、単項の + - が使える。
/// 構文は起動時 (Parse) に検査し、実行時は評価だけ行う。
/// </summary>
internal sealed class Expr
{
    private abstract record Node;
    private sealed record Num(double V) : Node;
    private sealed record Var(string Name) : Node;
    private sealed record Neg(Node A) : Node;
    private sealed record Bin(char Op, Node A, Node B) : Node;

    private readonly Node _root;
    private Expr(Node root) { _root = root; }

    /// <summary>構文が不正なら ErxcException。</summary>
    public static Expr Parse(string text, params string[] allowedVars)
    {
        var p = new Parser(text, allowedVars);
        var n = p.ParseAll();
        return new Expr(n);
    }

    public double Eval(double input = 0, double factor = 0, double offset = 0)
        => Eval(_root, input, factor, offset);

    private static double Eval(Node n, double i, double f, double o) => n switch
    {
        Num x => x.V,
        Var v => v.Name switch { "INPUT" => i, "FACTOR" => f, _ => o },
        Neg g => -Eval(g.A, i, f, o),
        Bin b => b.Op switch
        {
            '+' => Eval(b.A, i, f, o) + Eval(b.B, i, f, o),
            '-' => Eval(b.A, i, f, o) - Eval(b.B, i, f, o),
            '*' => Eval(b.A, i, f, o) * Eval(b.B, i, f, o),
            _ => Eval(b.A, i, f, o) / Eval(b.B, i, f, o),
        },
        _ => throw new InvalidOperationException(),
    };

    private sealed class Parser
    {
        private readonly string _s;
        private readonly HashSet<string> _vars;
        private int _p;

        public Parser(string s, string[] vars) { _s = s; _vars = new HashSet<string>(vars); }

        private ErxcException Err(string why) => new($"Bad expression '{_s}': {why}");

        private void Ws() { while (_p < _s.Length && char.IsWhiteSpace(_s[_p])) _p++; }
        private char Peek() { Ws(); return _p < _s.Length ? _s[_p] : '\0'; }

        public Node ParseAll()
        {
            var n = Sum();
            if (Peek() != '\0') throw Err($"unexpected '{_s[_p]}'");
            return n;
        }

        private Node Sum()
        {
            var a = Product();
            while (Peek() is '+' or '-')
            {
                char op = _s[_p++];
                a = new Bin(op, a, Product());
            }
            return a;
        }

        private Node Product()
        {
            var a = Unary();
            while (Peek() is '*' or '/')
            {
                char op = _s[_p++];
                a = new Bin(op, a, Unary());
            }
            return a;
        }

        private Node Unary()
        {
            char c = Peek();
            if (c == '-') { _p++; return new Neg(Unary()); }
            if (c == '+') { _p++; return Unary(); }
            return Atom();
        }

        private Node Atom()
        {
            char c = Peek();
            if (c == '(')
            {
                _p++;
                var n = Sum();
                if (Peek() != ')') throw Err("')' expected");
                _p++;
                return n;
            }
            int st = _p;
            if (char.IsDigit(c) || c == '.')
            {
                while (_p < _s.Length && (char.IsDigit(_s[_p]) || _s[_p] == '.')) _p++;
                // 指数部 (1e-3)
                if (_p < _s.Length && (_s[_p] is 'e' or 'E'))
                {
                    int q = _p + 1;
                    if (q < _s.Length && _s[q] is '+' or '-') q++;
                    if (q < _s.Length && char.IsDigit(_s[q]))
                    {
                        while (q < _s.Length && char.IsDigit(_s[q])) q++;
                        _p = q;
                    }
                }
                if (!double.TryParse(_s.AsSpan(st, _p - st), NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
                    throw Err($"bad number '{_s[st.._p]}'");
                return new Num(d);
            }
            if (char.IsLetter(c))
            {
                while (_p < _s.Length && (char.IsLetterOrDigit(_s[_p]) || _s[_p] == '_')) _p++;
                string name = _s[st.._p];
                if (!_vars.Contains(name)) throw Err($"unknown name '{name}'");
                return new Var(name);
            }
            throw Err(c == '\0' ? "unexpected end" : $"unexpected '{c}'");
        }
    }
}
