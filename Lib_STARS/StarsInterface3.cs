using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Lib_STARS
{
    public class StarsInterface3 : IDisposable
    {
        public StarsConnectionInfo ConnectionInfo { set; get; }
        public int TimeoutMs { set; get; } = 10000;
        private volatile bool isConnected = false;
        public bool IsConnected { private set { isConnected = value; } get { return isConnected; } }

        private Socket? sock;
        private bool disposedValue;

        // sock の差し替え(Connect/Disconnect)と、送信の直列化に使う
        private readonly object sockLock = new object();
        private readonly object sendLock = new object();

        // 0: 受信コールバック未開始, 1: 開始済み(二重開始の防止)
        private int callbackStarted = 0;

        private const int BufferSize = 8192;

        // STARS サーバーとの通信は ASCII、区切りは LF(マルチバイト文字は扱わない)。
        private static readonly Encoding StarsEncoding = Encoding.ASCII;

        private readonly Queue<string> receivedBuffer = new Queue<string>();
        private readonly StringBuilder receiveBuilder = new StringBuilder();
        private readonly object receiveLock = new object();

        public StarsInterface3(StarsConnectionInfo connectionInfo, int timeOut = 10000)
        {
            ConnectionInfo = connectionInfo ?? throw new ArgumentNullException(nameof(connectionInfo));
            TimeoutMs = timeOut;
        }

        public void Connect(bool callbackmode = true)
        {
            ObjectDisposedException.ThrowIf(disposedValue, this);

            if(IsConnected)
            {
                Disconnect();
            }
            
            try
            {
                ConnectSocket();
            }
            catch (Exception e)
            {
                Disconnect();
                OnErrorReceived(new StarsErrorArgs("Could not establish TCP/IP connection.: " + e.Message));
                return;
            }

            ResetReceiveState();

            try
            {
                if (!Handshake())
                {
                    return;
                }
            }
            catch (Exception e)
            {
                Disconnect();
                OnErrorReceived(new StarsErrorArgs("Could not connect to server.: " + e.Message));
                return;
            }

            IsConnected = true;

            if (callbackmode)
            {
                CallbackOn();
            }

        }

        // 解決した全アドレスを順に試し、TimeoutMs 以内に接続できたものを採用する。
        private void ConnectSocket()
        {
            IPAddress[] addresses = Dns.GetHostAddresses(ConnectionInfo.HostName);
            if (addresses.Length == 0)
            {
                throw new SocketException((int)SocketError.HostNotFound);
            }

            Exception? lastError = null;
            foreach (var address in addresses)
            {
                var candidate = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
                try
                {
                    candidate.NoDelay = true;
                    candidate.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);

                    using (var cts = new CancellationTokenSource(TimeoutMs))
                    {
                        candidate.ConnectAsync(new IPEndPoint(address, ConnectionInfo.Port), cts.Token).AsTask().GetAwaiter().GetResult();
                    }

                    lock (sockLock)
                    {
                        sock = candidate;
                    }
                    return;
                }
                catch (Exception e)
                {
                    candidate.Close();
                    lastError = e is OperationCanceledException
                        ? new TimeoutException($"Connection to {address}:{ConnectionInfo.Port} timed out.")
                        : e;
                }
            }

            throw lastError ?? new SocketException((int)SocketError.HostNotFound);
        }

        // 接続番号の受信 → キー送信 → "Ok:" 確認。失敗時は切断してエラーイベントを出し false を返す。
        private bool Handshake()
        {
            var mes = Receive().From;
            if (!int.TryParse(mes, out int rNum))
            {
                Disconnect();
                OnErrorReceived(new StarsErrorArgs("Could not establish TCP/IP connection.: " + mes));
                return false;
            }

            //Get keyword and send to STARS server.
            if (ConnectionInfo.UseKeyWord == false)
            {
                List<string> keywordList = GetKeyWords();
                if (keywordList.Count == 0)
                {
                    Disconnect();
                    OnErrorReceived(new StarsErrorArgs("Key list is empty.: " + ConnectionInfo.KeyFileOrWord));
                    return false;
                }
                tcpSendString($"{ConnectionInfo.NodeName} {keywordList[(int)((uint)rNum % (uint)keywordList.Count)]}");
            }
            else
            {
                tcpSendString($"{ConnectionInfo.NodeName} {ConnectionInfo.KeyFileOrWord}");
            }

            var rcvMessage = Receive();
            if (rcvMessage.Message.Contains("Ok:") == false)
            {
                Disconnect();
                OnErrorReceived(new StarsErrorArgs("Could not connect to server.: " + rcvMessage.Message));
                return false;
            }

            return true;
        }

        // 受信コールバックを開始する。二重に呼ばれても受信ループは一つだけ。
        // ハンドシェイク中に先読みされて溜まっていた行は、ここでイベントとして配送する。
        public void CallbackOn()
        {
            Socket? s = sock;
            if (s == null)
            {
                OnErrorReceived(new StarsErrorArgs("Could not start callback.: Not connected."));
                return;
            }

            if (Interlocked.Exchange(ref callbackStarted, 1) == 1)
            {
                return;
            }

            try
            {
                List<string> pending;
                lock (receiveLock)
                {
                    pending = receivedBuffer.ToList();
                    receivedBuffer.Clear();
                }
                foreach (var line in pending)
                {
                    RaiseDataReceived(MessageConverter(line));
                }

                _ = Task.Run(() => ReceiveLoopAsync(s));
            }
            catch (Exception e)
            {
                Interlocked.Exchange(ref callbackStarted, 0);
                OnErrorReceived(new StarsErrorArgs($"Could not start callback.: {e.ToString()}"));
            }
        }

        private List<string> GetKeyWords()
        {
            if(File.Exists(ConnectionInfo.KeyFileOrWord) == false)
            {
                OnErrorReceived(new StarsErrorArgs("Key file does not exist.: " + ConnectionInfo.KeyFileOrWord));
                return new List<string>();
            }

            var keyList = new List<string>();

            using (var reader = new StreamReader(ConnectionInfo.KeyFileOrWord))
            {
                string? line;
                while ((line = reader.ReadLine()) != null)
                {
                    // 空行(空白だけの行を含む)は鍵に数えない(サーバー側と同じ並びで番号を割り当てるため)
                    if (line.Trim().Length > 0) keyList.Add(line);
                }
            }

            return keyList;
        }

        public void Disconnect()
        {
            Socket? s;
            lock (sockLock)
            {
                s = sock;
                sock = null;
            }

            IsConnected = false;
            Interlocked.Exchange(ref callbackStarted, 0);

            CloseSocket(s);
        }

        private static void CloseSocket(Socket? s)
        {
            if (s == null) return;

            try
            {
                if (s.Connected)
                {
                    s.Shutdown(SocketShutdown.Both);
                }
            }
            catch (SocketException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
            s.Close();
        }

        // サーバー側の切断・通信エラーを検知したとき。client が現在の接続でなければ(古いコールバック)何もしない。
        private void HandleRemoteClose(Socket client, string message)
        {
            lock (sockLock)
            {
                if (!ReferenceEquals(sock, client)) return;
                sock = null;
            }

            IsConnected = false;
            Interlocked.Exchange(ref callbackStarted, 0);
            CloseSocket(client);

            OnErrorReceived(new StarsErrorArgs(message));
            OnDisconnected();
        }

        //STARS Send
        public void Send(string sndFrom, string sndTo, string sndCommand)
        {
            tcpSendString($"{sndFrom}>{sndTo} {sndCommand}");
        }

        public void Send(string sndTo, string sndCommand)
        {
            tcpSendString($"{sndTo} {sndCommand}");
        }

        public void Send(string sndCommand)
        {
            tcpSendString(sndCommand);
        }

        //Send strings TCP/IP socket.
        private void tcpSendString(string sndBuf)
        {
            Socket? s = sock;
            if (s == null)
            {
                throw new InvalidOperationException("Not connected.");
            }

            // 改行を含めると 1 回の Send で複数コマンドを送れてしまうため、空白に置き換える。
            sndBuf = sndBuf.Replace('\r', ' ').Replace('\n', ' ');

            byte[] data = StarsEncoding.GetBytes(sndBuf + "\n");
            lock (sendLock)
            {
                int sent = 0;
                while (sent < data.Length)
                {
                    sent += s.Send(data, sent, data.Length - sent, SocketFlags.None);
                }
            }
        }

        //Receive
        public StarsMessage Receive()
        {
            return Receive(TimeoutMs);
        }

        public StarsMessage Receive(int timeout)
        {
            lock (receiveLock)
            {
                if (receivedBuffer.Count > 0)
                {
                    return MessageConverter(receivedBuffer.Dequeue());
                }
            }

            Socket? s = sock;
            if (s == null)
            {
                OnErrorReceived(new StarsErrorArgs("Not connected."));
                return new StarsMessage();
            }

            s.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReceiveTimeout, timeout);
            var buffer = new byte[BufferSize];

            while (true)
            {
                int bytesRead;
                try
                {
                    bytesRead = s.Receive(buffer, SocketFlags.None);
                }
                catch (Exception e)
                {
                    OnErrorReceived(new StarsErrorArgs($"Could not read.: {e}"));
                    return new StarsMessage();
                }

                if (bytesRead == 0)
                {
                    OnErrorReceived(new StarsErrorArgs("Connection was closed by the server."));
                    return new StarsMessage();
                }

                var lines = DecodeLines(buffer, bytesRead);
                if (lines.Count == 0) continue;

                lock (receiveLock)
                {
                    foreach (var line in lines)
                    {
                        receivedBuffer.Enqueue(line);
                    }
                    return MessageConverter(receivedBuffer.Dequeue());
                }
            }
        }

        private void ResetReceiveState()
        {
            lock (receiveLock)
            {
                receivedBuffer.Clear();
                receiveBuilder.Clear();
            }
        }

        // 受信バイト列を LF 区切りの行に分解する。端数は次回に持ち越す。
        private List<string> DecodeLines(byte[] buffer, int count)
        {
            lock (receiveLock)
            {
                receiveBuilder.Append(StarsEncoding.GetString(buffer, 0, count));

                var lines = new List<string>();
                string text = receiveBuilder.ToString();
                int start = 0;
                int index;
                while ((index = text.IndexOf('\n', start)) >= 0)
                {
                    lines.Add(text.Substring(start, index - start).Replace("\r", string.Empty));
                    start = index + 1;
                }
                receiveBuilder.Remove(0, start);

                return lines;
            }
        }

        // 受信ループ。Disconnect() でソケットが閉じられると例外で抜ける。
        private async Task ReceiveLoopAsync(Socket client)
        {
            var buffer = new byte[BufferSize];

            try
            {
                while (true)
                {
                    int bytesRead = await client.ReceiveAsync(buffer.AsMemory(), SocketFlags.None).ConfigureAwait(false);

                    if (bytesRead <= 0)
                    {
                        HandleRemoteClose(client, "Connection was closed by the server.");
                        return;
                    }

                    // ハンドラ側の例外で受信ループが止まらないよう、1 行ずつ保護して配送する。
                    foreach (var mes in DecodeLines(buffer, bytesRead))
                    {
                        RaiseDataReceived(MessageConverter(mes));
                    }
                }
            }
            catch (ObjectDisposedException)
            {
            }
            catch (SocketException e) when (e.SocketErrorCode == SocketError.OperationAborted)
            {
            }
            catch (Exception e)
            {
                // 受信を継続できないので、接続中のままにせず切断扱いにする。
                HandleRemoteClose(client, $"Error at ReceiveLoop: {e}");
            }
        }

        private void RaiseDataReceived(StarsMessage message)
        {
            try
            {
                OnDataReceived(new StarsCbArgs(message));
            }
            catch (Exception e)
            {
                try
                {
                    OnErrorReceived(new StarsErrorArgs($"Exception in DataReceived handler: {e}"));
                }
                catch
                {
                }
            }
        }

        // 受信した 1 行を分解する。分解前の行は RawMessage に残す。
        private StarsMessage MessageConverter(string str)
        {
            var message = ParseLine(str);
            message.RawMessage = str;
            return message;
        }

        private static StarsMessage ParseLine(string str)
        {
            if (str.IndexOf(">") < 0)
            {
                return new StarsMessage(str, "", "", "");
            }

            var from = str.Substring(0, str.IndexOf(">")).TrimEnd();
            str = str.Substring(str.IndexOf(">") + 1).TrimStart();

            if (str.IndexOf(" ") < 0)
            {
                return new StarsMessage(from, str, "", "");
            }

            var to = str.Substring(0, str.IndexOf(" "));
            str = str.Substring(str.IndexOf(" ") + 1).TrimStart();

            if (str.IndexOf(" ") < 0)
            {
                return new StarsMessage(from, to, str, "");
            }

            var command = str.Substring(0, str.IndexOf(" "));
            var parameters = str.Substring(str.IndexOf(" ") + 1).TrimStart();

            return new StarsMessage(from, to, command, parameters);
        }

        public event EventHandler<StarsCbArgs>? DataReceived;
        protected virtual void OnDataReceived(StarsCbArgs e)
        {
            DataReceived?.Invoke(this, e);
        }

        // サーバー側の切断や通信エラーで接続が失われたときに通知する(Disconnect() の明示呼び出しでは発生しない)。
        public event EventHandler? Disconnected;
        protected virtual void OnDisconnected()
        {
            try
            {
                Disconnected?.Invoke(this, EventArgs.Empty);
            }
            catch
            {
            }
        }

        public event EventHandler<StarsErrorArgs>? ErrorReceived;
        protected virtual void OnErrorReceived(StarsErrorArgs e)
        {
            ErrorReceived?.Invoke(this, e);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (!disposedValue)
            {
                if (disposing)
                {
                    Disconnect();
                }

                disposedValue = true;
            }
        }

        public void Dispose()
        {
            Dispose(disposing: true);
            GC.SuppressFinalize(this);
        }
    }



    public class StarsCbArgs : EventArgs
    {
        StarsMessage STARS;

        public string From
        {
            get
            {
                return STARS.From;
            }
        }

        public string To
        {
            get
            {
                return STARS.To;
            }
        }

        public string Command
        {
            get
            {
                return STARS.Command;
            }
        }

        public string Parameters
        {
            get
            {
                return STARS.Parameters;
            }
        }

        public string AllMessage
        {
            get
            {
                return STARS.AllMessage;
            }
        }

        public string Message
        {
            get
            {
                return STARS.Message;
            }
        }

        /// <summary>受信した行そのまま(改行を除く)。</summary>
        public string RawMessage
        {
            get
            {
                return STARS.RawMessage;
            }
        }

        public StarsCbArgs(string from, string to, string command, string parameters)
        {
            STARS = new StarsMessage(from, to, command, parameters);
        }

        public StarsCbArgs(StarsMessage starsmessage)
        {
            STARS = starsmessage;
        }
    }

    public class StarsErrorArgs : EventArgs
    {
        public string ErrorMessage { private set; get; } = "";
        public StarsErrorArgs(string errorMessage)
        {
            ErrorMessage = errorMessage;
        }
    }

    public class StarsConnectionInfo
    {
        public string HostName { set; get; }
        public int Port { set; get; }

        public string NodeName { set; get; }
        public string KeyFileOrWord { set; get; }
        public bool UseKeyWord { set; get; }

        public StarsConnectionInfo(string svrHost, int svrPort,  string nodeName, string keyFileOrWord, bool useKeyWord = false)
        {
            HostName = svrHost;
            Port = svrPort;
            NodeName = nodeName;
            KeyFileOrWord = keyFileOrWord;
            UseKeyWord = useKeyWord;
        }
        public StarsConnectionInfo(string nodeName, string svrHost, string keyFileOrWord, bool useKeyWord = false) : this(svrHost, 6057, nodeName, keyFileOrWord, useKeyWord) { }
        public StarsConnectionInfo(string nodeName, string svrHost) : this(svrHost, 6057, nodeName, nodeName + ".key", false) { }
    }

    public class StarsMessage
    {
        public string From { private set; get; } = "";
        public string To { private set; get; } = "";
        public string Command { private set; get; } = "";
        public string Parameters { private set; get; } = "";

        public StarsMessage(string from, string to, string command, string parameters)
        {
            From = from;
            To = to;
            Command = command;
            Parameters = parameters;
        }

        public StarsMessage() : this("", "", "", "") { }

        private string? rawMessage;

        /// <summary>受信した行そのまま(改行を除く)。受信以外で作ったメッセージでは AllMessage と同じ。</summary>
        public string RawMessage
        {
            internal set { rawMessage = value; }
            get { return rawMessage ?? AllMessage; }
        }

        public string AllMessage
        {
            get
            {
                if (Parameters.Length == 0)
                {
                    return $"{From}>{To} {Command}";
                }
                else
                {
                    return $"{From}>{To} {Command} {Parameters}";
                }
            }
        }

        public string Message
        {
            get
            {
                if (Parameters.Length == 0)
                {
                    return Command;
                }
                else
                {
                    return $"{Command} {Parameters}";
                }
            }
        }
    }

}
