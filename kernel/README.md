# STARS Kernel マニュアル

kernel は STARS のサーバーです。TCP で接続してきたクライアント(ノード)にノード名を割り当て、
ノード間のメッセージを中継します。Perl 版 STARS サーバー(takaserv)を .NET に移植したものです。

プロセス管理(manager)とメッセージの記録(syslogger)の機能を内蔵していて、必要に応じて有効にできます。

## 1. 必要なもの

* .NET 10(ビルドには SDK、実行だけならランタイム)
* 接続を受け付ける TCP ポート(既定は 6057)

## 2. クイックスタート

1. ビルドします。

   ```
   dotnet build kernel -c Release
   ```

2. 出力フォルダ(`kernel/bin/Release/net10.0/`)へ移動して実行します。

   ```
   cd kernel/bin/Release/net10.0
   dotnet kernel.dll
   ```

   Windows では `kernel.exe` でも起動できます。終了するには Ctrl+C を押します。

3. 同じマシンから接続して確かめます。TCP クライアント(telnet など)で `127.0.0.1:6057` に接続すると、
   サーバーが番号を 1 行送ってきます。`ノード名 鍵` を送ると登録されます。

   次の例の `<` は受信、`>` は送信です。鍵は、付属の `keys/term1.key` の内容です。

   ```
   < 4521
   > term1 stars
   < System>term1 Ok:
   > System gettime
   < System>term1 @gettime 2026-11-25 14:00:00
   > quit
   ```

別のマシンから接続するには、`kernel.json` の `AllowHosts` に接続元を追加します。
付属の鍵ファイルは動作確認用です。運用する前に、必ず内容を変えてください。

別のマシンに配置する場合は、発行してできたフォルダをコピーします(例: Linux x64 向け)。

```
dotnet publish kernel -c Release -r linux-x64 -o publish/kernel
```

## 3. ファイル構成

実行ファイルのあるフォルダに、次のファイルを置きます。

| ファイル | 内容 |
|---|---|
| `kernel.json` | サーバーの設定。無ければ起動時に作ります |
| `keys/<ノード名>.key` | ノードの鍵 |
| `manager.json` | 内蔵 manager の設定(有効にした場合に必要) |
| `syslogger.json` | 内蔵 syslogger の設定。有効にして起動したときに無ければ作ります |

`--lib` を指定すると、3 つの `.json` はそのフォルダから読みます。

ビルドすると、プロジェクトの `kernel.json`、`manager.json`、`syslogger.json`、`keys/` が出力フォルダへコピーされます。
プロジェクト側を更新した後のビルドでは、出力フォルダで編集した内容が上書きされます。

## 4. コマンドライン引数

引数を指定すると、`kernel.json` の値より優先されます。

| 引数 | `kernel.json` | 内容 |
|---|---|---|
| `--port <番号>` | `Port` | TCP ポート(1~65535) |
| `--lib <フォルダ>` | (なし) | 設定ファイルのフォルダ。既定は実行ファイルのフォルダ |
| `--key <フォルダ>` | `KeyDir` | 鍵ファイルのフォルダ |
| `--manager <0\|1>` | `Manager` | `1` で内蔵 manager を有効にする |
| `--log <フォルダ>` | `LogDir` | ログファイルの出力先 |
| `--logkeep <日数>` | `LogKeep` | ログファイルを残す日数(1 以上) |
| `--loglevel <0-3>` | `LogLevel` | `0`=debug, `1`=info, `2`=warn, `3`=error |
| `--logformat <text\|json>` | `LogFormat` | ログの書式 |
| `--help` | | 使い方を表示する |
| `--version` | | プログラムのビルド版数を表示する(サーバーの版数は `System getversion`) |

* `--port` のように `--` で始まる引数は、`-port` のように `-` 1 つでも指定できます(`--help` と `--version` を除く)。
* 引数の相対パスはカレントディレクトリが基準です。`kernel.json` 内の相対パスは実行ファイルのフォルダが基準です。
* 内蔵 syslogger を有効にする引数はありません。`kernel.json` で指定します。

## 5. 設定ファイル `kernel.json`

JSON です。`//` と `/* */` のコメント、末尾のカンマが使えます。知らないキーがあるとエラーになります。

```json
{
  "Port": 6057,
  "KeyDir": "keys",
  "Manager": 0,
  "Syslogger": 0,
  "LogDir": "",
  "LogKeep": null,
  "LogLevel": 1,
  "LogFormat": "text",

  "AllowHosts": [ "127.0.0.1", "localhost" ],
  "NodeAllowHosts": {},
  "CommandDeny": [],
  "CommandAllow": [],
  "ReconnectableDeny": [],
  "ReconnectableAllow": [],
  "Aliases": {},
  "ShareNodes": [],
  "DebuggerNodes": [ "Debugger" ],
  "AdminNodes": [ "Debugger" ]
}
```

上の内容は、`kernel.json` が無いときに作られる既定値です。付属の `kernel.json` には、
別名や共有ノードなどの設定例が入っています。

### 起動時の設定(変更は再起動後に反映)

| キー | 既定値 | 内容 |
|---|---|---|
| `Port` | `6057` | TCP ポート |
| `KeyDir` | `keys` | 鍵ファイルのフォルダ |
| `Manager` | `0` | `1` で内蔵 manager を有効にする(10 章) |
| `Syslogger` | `0` | `1` で内蔵 syslogger を有効にする(11 章) |
| `LogDir` | `""` | ログファイルの出力先。空ならコンソールのみ |
| `LogKeep` | `null` | ログファイルを残す日数。`null` は無制限 |
| `LogLevel` | `1` | `0`=debug, `1`=info, `2`=warn, `3`=error |
| `LogFormat` | `text` | `text` または `json` |

### アクセス制御など(保存すると自動で反映)

| キー | 内容 |
|---|---|
| `AllowHosts` | 接続を許可するホスト。**空ならすべて拒否** |
| `NodeAllowHosts` | ノードごとの接続元の制限 |
| `CommandDeny` / `CommandAllow` | 中継を拒否 / 許可するコマンド |
| `ReconnectableDeny` / `ReconnectableAllow` | 同名ノードの置き換えを拒否 / 許可する |
| `Aliases` | ノードの別名 |
| `ShareNodes` | 同じ名前で複数接続できるノード |
| `DebuggerNodes` | すべてのメッセージのコピーを受け取るノード |
| `AdminNodes` | `System disconnect` を実行できるノード |

保存してから反映されるまでは、最大 2 秒ほどです。内容に誤りがあるときは、`config_reload_failed` を記録して
直前の設定を使い続けます。起動時に誤りがあると、起動しません。

#### AllowHosts と NodeAllowHosts

```json
"AllowHosts": [ "127.0.0.1", "localhost", "192.168.11.*" ],
"NodeAllowHosts": { "term1": [ "192.168.11.104", "beamline-pc" ] }
```

* 各項目は正規表現で、`*` は 1 文字以上の任意の文字列です。全体が一致する必要があります。
* 接続元のホスト名(逆引きの結果)と IP アドレスの、どちらかが一致すれば許可します。
* ホスト名は大文字小文字を区別しません。
* `NodeAllowHosts` は `AllowHosts` に加えて確認します。指定の無いノードは制限しません。
* 変更は新しい接続に適用されます。接続済みのノードは切断されません。

#### CommandDeny と CommandAllow

```json
"CommandDeny": [ "^term2>motor ", ">System disconnect$" ]
```

* `送信元>宛先 コマンド名` という文字列(引数は含まない)に、正規表現で照合します。
  部分一致で、大文字小文字を区別しません。
* 送信元は接続しているノードの登録名、宛先は別名を実ノード名に置き換えたものです。
* `CommandDeny` に一致するもの、または `CommandAllow` が空でなくどれにも一致しないものは、拒否します。
* `@` で始まる応答は対象外です。

#### ReconnectableDeny と ReconnectableAllow

接続中のノードと同じ名前で、別の接続が来たときの扱いです。許可すると、古い接続を切断して置き換えます。

```json
"ReconnectableAllow": [ "motor", "term1 beamline-pc" ]
```

* 項目は `ノード名` または `ノード名 ホスト名` です(正規表現ではありません)。
* 両方とも空なら、置き換えません。
* `ReconnectableDeny` に一致せず、`ReconnectableAllow` が空か一致する場合に置き換えます。

#### Aliases

```json
"Aliases": { "Dev3": "Dev1.pm1" }
```

`Dev3` あてのメッセージは `Dev1.pm1` に届き、`Dev1.pm1` からのメッセージは `Dev3` からとして届きます。

#### ShareNodes

```json
"ShareNodes": [ "share1" ]
```

* 同じ名前で何台でも接続できます。接続ごとに `share1.20261125140000` のような名前で登録されます。
* 鍵ファイルは `share1.key` です。
* 自分の登録名は `System getmynode` で分かります。`System` からの応答には `share1` と表示します。
* `share1` あてには送れません。個々の登録名を指定してください。
* `System flgon share1` で、すべての子ノードのイベントを受け取れます。

#### DebuggerNodes

指定したノードには、サーバーがいずれかのノードへ送ったメッセージと、`System` あての要求のコピーを送ります。
`System` あての要求は `送信元>System コマンド` の形です。そのノード自身が出した要求は送り返しません。
`System` あての要求のコピーは、Perl 版にはありません。
変更は、そのノードが接続し直したときに反映されます。

## 6. 認証と鍵ファイル

鍵フォルダの `<ノード名>.key` に、1 行に 1 つずつ鍵を書きます。

```
stars
another-key
```

1. 接続すると、サーバーが番号(0~9999)を送ります。
2. クライアントは、番号を鍵の数で割った余りの行(先頭が 0)の鍵を、`ノード名 鍵` の形で送ります。
3. 一致すると `System>ノード名 Ok:` が返ります。失敗すると、エラーを送って切断します。

* 空行は数えません。改行は CRLF と LF のどちらでもかまいません。
* ノード名に使える文字は、英数字と `_` `.` `-` です。
* ノード名と鍵ファイル名は、大文字小文字を区別しません。鍵は区別します。
* 鍵ファイルの無いノードは接続できません。
* 通信は暗号化されません。信頼できるネットワークで使ってください。

## 7. メッセージ

1 行(改行まで)が 1 つのメッセージです。

| 送る形 | 相手が受け取る形 |
|---|---|
| `宛先 コマンド 引数` | `送信元>宛先 コマンド 引数` |

* ノード名と `System` のコマンド名は、大文字小文字を区別しません。
* 応答は `@コマンド 結果`、イベントは `_イベント名` の形が慣例です。
* 宛先が `motor.x` で、その名前のノードが無ければ、`motor` に届けます。
* 行の先頭に `名前>` を付けると、送信元の名前を指定できます(`motor.x>term1 @GetValue 10` など)。
  サーバーはこの名前を確認しません。コマンドの拒否や `AdminNodes` の判定には、接続しているノードの登録名を使います。
* `exit` または `quit` を送ると切断します。
* バイト列はそのまま中継します。

## 8. System コマンド

`System` あてに送ります。

| コマンド | 内容 |
|---|---|
| `hello` | `Nice to meet you.` を返す |
| `help` | コマンドの一覧 |
| `getversion` | サーバーの版数 |
| `gettime` | サーバーの時刻(`yyyy-MM-dd HH:mm:ss`) |
| `getmynode` | 自分の登録名 |
| `listnodes` | 接続中のノードの一覧(名前順) |
| `listaliases` | 別名の一覧(`別名,実ノード名`) |
| `flgon <ノード>` | そのノードのイベントを受け取る |
| `flgoff <ノード>` | イベントの受け取りをやめる |
| `disconnect <ノード>` | ノードを切断する(`AdminNodes` のみ) |

### イベント

`System _イベント名` を送ると、そのノードに `flgon` しているノードへ `送信元>受信先 _イベント名` が届きます。
サーバーは、ノードの接続と切断のときに `_Connected` と `_Disconnected` を同じ形で通知します。
`flgon` の登録は、登録した側のノードが切断すると消えます。

## 9. エラー応答

エラーは `Er: コード 説明` の形です。

```
System>term1 @motor GetValue Er: E201 motor is down.
```

| コード | 内容 |
|---|---|
| `E101` | 引数が足りない |
| `E102` | コマンドが無い、または引数が足りない |
| `E201` | 宛先ノードが接続していない |
| `E202` | `flgon`: 登録済み |
| `E203` | `flgoff`: 登録されていない |
| `E204` | `flgoff`: 登録が 1 つも無い |
| `E301` | `CommandDeny` / `CommandAllow` で拒否された |
| `E302` | 権限が無い(`AdminNodes` ではない) |
| `E401` | ノード名または鍵が正しくない |
| `E402` | 接続元のホストが許可されていない |
| `E403` | 同じ名前のノードが接続済み |
| `E404` | 時間内に登録しなかった |

宛先が接続していなくても、`_` や `@` で始まるメッセージにはエラーを返しません。

## 10. 内蔵 manager

STARS 経由でプログラムを起動・停止し、起動時の自動実行と、異常終了時の再起動を行います。
`kernel.json` の `"Manager": 1` か、引数 `--manager 1` で有効になります。

設定は `manager.json` です。書式と項目は単体の manager と同じです([manager のマニュアル](../manager/README.md))。
`manager.json` は自動では作りません。無いとき、または誤りがあるときは起動しません。
**付属の `manager.json` は設定例です。** `MasterNode`、`AutoRun`、`Devices` を環境に合わせて書き換えてください。

単体の manager との違い:

* kernel 自身に鍵なしで接続します。`StarsServer`、`StarsPort`、`StarsKey`、`Retry` は無視します。
* 切断されると、子プロセスを停止してから接続し直します。
* kernel を終了すると、起動したプログラムも停止します。
* `Dir` や `Logdir` の相対パスは、kernel のカレントディレクトリが基準です。

`MasterNode` に含まれるノードから、`NodeName`(既定 `manager`)あてに次のコマンドを送れます。

| コマンド | 内容 |
|---|---|
| `help` / `hello` / `getversion` | コマンド一覧 / 挨拶 / 版数 |
| `listnodes` | `Devices` の名前の一覧 |
| `execute <名前>` / `terminate <名前>` / `restart <名前>` | 起動 / 停止 / 再起動 |
| `getpid <名前>` / `isalive <名前>` / `getrundate <名前>` | PID / 生存確認 / 起動・終了の時刻 |
| `reloadsetting` | `manager.json` の読み直し |
| `startlogging` / `stoplogging` | manager のログの開始 / 停止 |

## 11. 内蔵 syslogger

サーバーが送るすべてのメッセージと `System` あての要求を、時刻を付けて日付ごとのファイルに記録します。
`kernel.json` の `"Syslogger": 1` で有効になります。`DebuggerNodes` への登録は不要です。

設定は `syslogger.json` です。コメントと末尾のカンマが使えます。知らないキーがあるとエラーになります。

```json
{
  "STARS_Node": "syslogger",
  "Logfile_Path": "syslog",
  "MaxLogLengthLimit": 0,
  "IgnoreWords": []
}
```

| キー | 既定値 | 内容 |
|---|---|---|
| `STARS_Node` | `syslogger` | 接続に使うノード名(変更は再起動後に反映) |
| `Logfile_Path` | `syslog` | 出力先。相対パスは実行ファイルのフォルダが基準。空なら実行ファイルのフォルダ。無ければ作ります |
| `MaxLogLengthLimit` | `0` | 記録する受信行の最大の長さ(バイト)。`0` は無制限 |
| `IgnoreWords` | `[]` | いずれかを含むメッセージは記録しません(部分一致、大文字小文字を区別) |

* ファイル名は `slogYYYY-MM-DD.txt`、形式は `yyyy-MM-dd HH:mm:ss.fff <受信した行>` です。古いファイルは削除しません。
* `STARS_Node` 以外の変更は、保存すると反映されます。誤りがあるときは直前の設定を使い続けます。
* `STARS_Node` あての `help` と `getversion` に応答します。この要求は記録しません。
* 単体の syslogger の `STARS_IP`、`STARS_Port`、`STARS_Keyword`、`STARS_Keyfile` は、書いても無視します。
* 書き込みが追いつかないときは、メッセージのコピーを一時的に捨てます(`debugger_slow`)。

## 12. ログ

kernel の動作は、コンソールに出力します(`warn` と `error` は標準エラー)。
`LogDir` を指定すると、`kernel_yyyyMMdd.log` にも追記します。

```
2026-11-25 14:00:00 [INFO] event=server_started port=6057 lib=... keys=...
```

* `LogFormat` が `json` のときは、1 行に 1 つの JSON を出力します。
* `LogKeep` を指定すると、それより古い `kernel_yyyyMMdd.log` を削除します。サイズの上限はありません。
* ノードの接続と切断は `info` レベルで記録します。kernel の終了で切れる接続の切断は記録しません。

主なイベント:

| イベント | 内容 |
|---|---|
| `server_started` / `server_stopping` | 起動 / 停止 |
| `config_loaded` / `config_reload_failed` | 設定の読み込み / 読み直しの失敗 |
| `node_connected` / `node_disconnected` | ノードの接続 / 切断 |
| `connection_refused` / `registration_refused` | 接続 / 登録の拒否(理由付き) |
| `client_dropped` / `registration_timeout` | サーバー側からの切断 |
| `admin_command` / `admin_command_refused` | 管理コマンドの実行 / 拒否 |
| `debugger_slow` / `debugger_recovered` | コピーの一時停止 / 再開 |
| `legacy_config_ignored` | 以前の形式の設定ファイルが残っている(読みません) |
| `listen_failed` | ポートを開けない |

## 13. 制限値

| 項目 | 値 | 超えたとき |
|---|---|---|
| 登録の行の長さ | 1024 バイト | 切断 |
| 登録までの時間 | 60 秒 | 切断 |
| 改行の無い受信データ | 64 KB | 切断 |
| 送れずに溜まったデータ | 1 MB | 切断 |
| まったく送れない状態 | 30 秒 | 切断 |
| Debugger ノードの未送信データ | 256 KB | コピーを一時的に捨てる |

通信の無い接続は TCP keepalive で確認します(60 秒後から 10 秒間隔で 3 回)。

## 14. 終了とエラー

Ctrl+C か SIGTERM で終了します。Windows サービスへの登録機能はありません。
Linux で systemd のサービスにする手順は、15 章を参照してください。

| 終了コード | 状況 |
|---|---|
| `0` | 正常終了 |
| `1` | 設定ファイルや引数の誤り |
| `255` | ポートを開けない |

| 症状 | 確認すること |
|---|---|
| `listen_failed` | 同じポートを使うプログラム(起動済みの kernel など)が無いか |
| `E402 Bad host` | `AllowHosts`、`NodeAllowHosts` |
| `E401 Bad node name or key` | 鍵ファイルの名前、場所、内容 |
| `E403 ... already exists` | 同じ名前の接続の有無、`ReconnectableAllow` |
| ほかのノードのメッセージが届かない(Debugger) | `DebuggerNodes`、接続し直したか |

## 15. systemd のサービスとして登録する(Linux)

OS の起動時に kernel を自動で起動する手順です。次の例では、`/opt/stars/kernel` に配置し、
専用のユーザー `stars` で実行します。パス、ユーザー名、サービス名は環境に合わせて変えてください。

実行するマシンには .NET 10 ランタイムが必要です。`dotnet` の場所は `command -v dotnet` で確認します。

### 1. 配置する

ビルドするマシンで発行します。

```bash
dotnet publish kernel -c Release -r linux-x64 -o publish/kernel
```

できた `publish/kernel` フォルダを実行するマシンへコピーし、そのフォルダがある場所で次を実行します。

```bash
sudo useradd --system --user-group --no-create-home --shell /usr/sbin/nologin stars
sudo mkdir -p /opt/stars/kernel
sudo cp -r publish/kernel/. /opt/stars/kernel/
sudo chown -R root:root /opt/stars/kernel
sudo chmod -R u=rwX,go=rX /opt/stars/kernel

# 鍵ファイルは、サービスのユーザーだけが読めるようにする
sudo chgrp -R stars /opt/stars/kernel/keys
sudo chmod -R o-rwx /opt/stars/kernel/keys
```

内蔵 syslogger やログファイルを使う場合は、書き込み先のフォルダを作ります。
サービスのユーザーは、ほかの場所には書き込めません。

```bash
sudo install -d -o stars -g stars /opt/stars/kernel/syslog   # syslogger.json の Logfile_Path
sudo install -d -o stars -g stars /opt/stars/kernel/log      # kernel.json の LogDir を "log" にする場合
```

続けて、`/opt/stars/kernel` の `kernel.json` と `keys/` を環境に合わせて編集します
(必要なら `syslogger.json` と `manager.json` も)。付属の鍵は必ず変えてください。

### 2. ユニットファイルを作る

`/etc/systemd/system/stars-kernel.service` を、次の内容で作ります。

```ini
[Unit]
Description=STARS kernel
After=network.target

[Service]
User=stars
Group=stars
WorkingDirectory=/opt/stars/kernel
ExecStart=/usr/bin/dotnet /opt/stars/kernel/kernel.dll
Restart=on-failure
RestartSec=5
# 設定の誤り(終了コード 1)では再起動しない
RestartPreventExitStatus=1
# 停止の SIGTERM は kernel だけに送る(内蔵 manager の子プロセスは kernel が停止する)
KillMode=mixed

[Install]
WantedBy=multi-user.target
```

* `ExecStart` の `dotnet` は、確認した場所を絶対パスで書きます。
* 引数は `ExecStart` の末尾に追加できます(`... kernel.dll --port 6057` など)。
* ポートを開けないとき(終了コード 255)や異常終了のときは、5 秒後に再起動します。

### 3. 登録して起動する

```bash
sudo systemctl daemon-reload
sudo systemctl enable --now stars-kernel
systemctl status stars-kernel
```

`enable` で OS の起動時に自動で起動し、`--now` ですぐに起動します。

### 4. 操作とログ

| 操作 | コマンド |
|---|---|
| 停止 / 起動 / 再起動 | `sudo systemctl stop stars-kernel` / `start` / `restart` |
| 自動起動をやめる | `sudo systemctl disable stars-kernel` |
| ログを表示する | `sudo journalctl -u stars-kernel` |
| ログを追いかけて表示する | `sudo journalctl -u stars-kernel -f` |

* コンソールへの出力は journal に記録されるので、`LogDir` は空のままでも確認できます。
* `kernel.json` の自動で反映される項目は、保存するだけで反映されます。起動時の設定を変えたときは再起動してください。
* ユニットファイルを変えたときは、`sudo systemctl daemon-reload` の後に再起動してください。
* 起動しないときは、`journalctl` に出る理由を確認してください。

### 内蔵 manager を使う場合

* 起動するプログラムは、サービスのユーザー(`stars`)で実行されます。必要なファイルや装置の権限を与えてください。
  ほかのユーザーで動かす必要がある場合は、`User` と `Group` を変えます(鍵と書き込み先の権限も合わせます)。
* ログインシェルの設定(`.bashrc` など)は読み込まれません。必要な環境変数は、`[Service]` に
  `Environment=名前=値` で指定するか、`manager.json` の `Command` を絶対パスで書きます。
* サービスを停止すると、起動したプログラムもすべて終了します。

### 更新する

停止してから新しいファイルをコピーします。そのままコピーすると設定と鍵が上書きされるので、
先に `kernel.json`、`manager.json`、`syslogger.json`、`keys/` を控えて、コピー後に戻してください。

## 16. Perl 版(takaserv)からの主な違い

* 設定は `*.cfg` と `<ノード名>.allow` ではなく、`kernel.json` にまとめました。以前のファイルは読みません。
* `loadpermission`、`loadreconnectablepermission`、`loadaliases` はありません(自動で読み直します)。
* `System disconnect` は `AdminNodes` のノードだけが実行できます。
* エラー応答にエラーコードが付きます。
* ノード名とコマンド名は、大文字小文字を区別しません。
* 共有ノード、内蔵の manager と syslogger を追加しました。

## ライセンス

Apache License 2.0([LICENSE](LICENSE))。移植元の Perl 版の著作権表示は [NOTICE](NOTICE) にあります。
