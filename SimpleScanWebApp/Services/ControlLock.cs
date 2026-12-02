using Microsoft.AspNetCore.Components.Server.Circuits;

namespace SimpleScanWebApp.Services
{
    public sealed record ControlHolder(string SessionId, string Name);

    /// <summary>
    /// 操作権。持てるのは同時に 1 セッションだけで、他はモニタリングのみ。
    /// 取得はいつでもでき、持っていた人からはそのまま引き継ぐ。
    /// </summary>
    public sealed class ControlLock
    {
        readonly object sync = new object();
        ControlHolder? holder;

        public event Action? Changed;

        public ControlHolder? Holder
        {
            get { lock (sync) { return holder; } }
        }

        public bool IsHolder(string sessionId)
        {
            lock (sync) { return holder?.SessionId == sessionId; }
        }

        public void Take(string sessionId, string name)
        {
            lock (sync) { holder = new ControlHolder(sessionId, name); }
            RaiseChanged();
        }

        /// <summary>持っている本人だけが解放できる。</summary>
        public void Release(string sessionId)
        {
            lock (sync)
            {
                if (holder?.SessionId != sessionId) return;
                holder = null;
            }
            RaiseChanged();
        }

        void RaiseChanged()
        {
            foreach (var handler in Changed?.GetInvocationList() ?? Array.Empty<Delegate>())
            {
                try
                {
                    ((Action)handler)();
                }
                catch (ObjectDisposedException)
                {
                    // 閉じる途中の画面
                }
            }
        }
    }

    /// <summary>ブラウザのタブ(回線)ごとの利用者。</summary>
    public sealed class UserSession
    {
        public string Id { get; } = Guid.NewGuid().ToString("N");
        public string Name { get; set; } = "";
    }

    /// <summary>タブが閉じられたら、持っていた操作権を解放する。</summary>
    public sealed class ReleaseControlCircuitHandler : CircuitHandler
    {
        readonly ControlLock control;
        readonly UserSession session;

        public ReleaseControlCircuitHandler(ControlLock control, UserSession session)
        {
            this.control = control;
            this.session = session;
        }

        public override Task OnCircuitClosedAsync(Circuit circuit, CancellationToken cancellationToken)
        {
            control.Release(session.Id);
            return Task.CompletedTask;
        }
    }
}
