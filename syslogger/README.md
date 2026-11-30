# syslogger マニュアル

syslogger は、STARS サーバーから受信したメッセージを、受信時刻を付けて日付ごとのテキストファイルに記録するクライアントです。
通常は Debugger ノードとして接続し、サーバーが配るメッセージのコピーを記録します。

## 1. 必要なもの

* .NET 10(ビルドには SDK、実行だけならランタイム)
* 接続先の STARS サーバー(kernel)
* 接続に使うノードのキーワードまたはキーファイル

## 2. クイックスタート

1. ビルドします。

   ```
   dotnet build syslogger -c Release
   ```

2. 出力フォルダ(`syslogger/bin/Release/net10.0/`)の `syslogger.json` を編集します。
   少なくとも接続先(`STARS_IP`, `STARS_Port`)、認証(`STARS_Keyword` または `STARS_Keyfile`)、
   ログの出力先(`Logfile_Path`)を確認してください。
3. 出力先のフォルダを作ります(自動では作りません)。
4. 実行します。

   ```
   cd syslogger/bin/Release/net10.0
   dotnet syslogger.dll
   ```

   Windows では `syslogger.exe` でも起動できます。終了するには Ctrl+C を押します。

起動オプションは次章を参照してください。

別のマシンに配置する場合は、発行してできたフォルダをコピーします(例: Linux x64 向け)。

```
dotnet publish syslogger -c Release -r linux-x64 -o publish/syslogger
```

## 3. 起動オプション

```
syslogger [--config <設定ファイル>]
```

| 引数 | 内容 |
|---|---|
| `--config <ファイル>` | 設定ファイル。既定は `syslogger.json` |
| `--help` | ヘルプを表示する |
| `--version` | バージョンを表示する |

設定ファイルはカレントディレクトリを探し、無ければ実行ファイルのフォルダを探します。
`--config` で指定したファイルがどちらにも無いときは、エラーで終了します。

`--version` が表示するのはビルドのバージョンです。STARS の `getversion` コマンドの応答とは異なります。

## 4. サーバー側の準備

* **接続元の許可**: syslogger を動かすホストが、kernel の `kernel.json` の `AllowHosts` に含まれている必要があります。
* **Debugger ノードの指定**: ほかのノードあてのメッセージも記録するには、`STARS_Node` の名前が
  `kernel.json` の `DebuggerNodes` に含まれている必要があります。含まれていない場合は、自分あてのメッセージしか届きません。
* **キー**: kernel の鍵フォルダに `<ノード名>.key` が必要です。

同じノード名で接続できるのは 1 つだけです(サーバーが再接続を許可している場合を除く)。
別の Debugger ツールと同時に使うときは、`DebuggerNodes` に別の名前を追加して、そちらを使ってください。

## 5. 設定ファイル `syslogger.json`

以下は、起動時に読む設定ファイル(`--config` を指定しなければ `syslogger.json`)の内容です。

```json
{
  "STARS_IP": "127.0.0.1",
  "STARS_Node": "Debugger",
  "STARS_Port": 6057,
  "STARS_Keyword": "stars",
  "STARS_Keyfile": "",
  "Logfile_Path": "D:\\Temp",
  "MaxLogLengthLimit": 0,
  "IgnoreWords": []
}
```

| 項目 | 既定値 | 内容 |
|---|---|---|
| `STARS_IP` | `127.0.0.1` | STARS サーバーのホスト名または IP アドレス |
| `STARS_Port` | `6057` | STARS サーバーの TCP ポート |
| `STARS_Node` | `Debugger` | 接続に使うノード名 |
| `STARS_Keyword` | `stars` | 認証キーワード。指定するとキーファイルは使いません |
| `STARS_Keyfile` | `""` | キーファイル。`STARS_Keyword` が空のときに使います。空なら `<ノード名>.key` |
| `Logfile_Path` | `D:\Temp` | ログの出力先フォルダ。空なら実行ファイルのフォルダ |
| `MaxLogLengthLimit` | `0` | 記録する受信行の最大文字数(時刻は含まない)。`0` は無制限 |
| `IgnoreWords` | `[]` | 無視ワードの配列(次章) |

書き方の注意:

* コメントや末尾のカンマは書けません。
* 項目名は大文字小文字も一致させてください。一致しない項目は、エラーにならず無視されて既定値になります。
* Windows のパスの `\` は `\\` と書きます(`/` も使えます)。Linux では `Logfile_Path` を必ず変更してください。
* `--config` を指定せずに起動して `syslogger.json` が無いときは、実行ファイルのフォルダに既定値で作成して終了します。
* ビルドすると、プロジェクトの `syslogger/syslogger.json` が出力フォルダへコピーされます。プロジェクト側を更新した後の
  ビルドでは、出力フォルダで編集した内容が上書きされます。

### 実行中の変更

syslogger は起動時に読んだ設定ファイルを監視していて、保存すると再起動なしで反映します
(反映まで 1 秒以内が目安です)。プロジェクト側のファイルを編集しただけでは反映されません。

* すぐに反映する項目: `Logfile_Path`, `MaxLogLengthLimit`, `IgnoreWords`
* 再起動が必要な項目: `STARS_` で始まる接続の設定(変更されていると、その旨を表示します)
* 反映すると `reloaded.` と表示します。
* 内容に誤りがあるときや、ファイルを削除したときは、エラーを表示して直前の設定を使い続けます。
* 省略した項目は、直前の値ではなく既定値になります。

### 認証の指定

* **キーワード**: `STARS_Keyword` の文字列をそのまま送ります。サーバーはキーファイルの中から接続のたびに異なる行を
  照合するため、キーファイルに異なるキーワードが複数行ある場合は、この方法を使わないでください。
* **キーファイル**: `STARS_Keyword` を `""` にします。キーファイルはカレントディレクトリ、無ければ実行ファイルのフォルダから
  探します。ビルドや発行ではコピーされないので、各自で配置してください。

## 6. 無視ワード

`IgnoreWords` のいずれかの語を含むメッセージは記録しません。

```json
"IgnoreWords": [ "@GetValue", "term1>System" ]
```

* 受信した行全体(送信元、宛先、コマンド、引数)に対する部分一致です。
* 大文字小文字を区別します。ワイルドカードや正規表現は使えません。
* 空文字は無視します。

`syslogger.json` を保存すると、実行中でもすぐに反映されます(5 章「実行中の変更」)。

## 7. ログファイル

* 場所: `Logfile_Path` のフォルダ
* 名前: `slogYYYY-MM-DD.txt`(受信した日付ごと)
* 形式: 1 件 1 行で `yyyy-MM-dd HH:mm:ss.fff <受信した行>`

```
2026-11-25 11:33:12.929 System>term1 @hello Nice to meet you.
```

* 時刻は syslogger を動かしているマシンの時刻です。
* 受信した行は加工せずに記録します(改行は除きます)。非 ASCII 文字は `?` になります。
* 新規接続に割り当てる番号のように、`>` を含まない行が記録されることもあります。
* 同じ名前のファイルがあれば追記します。古いファイルは自動では削除しないので、必要に応じて整理してください。

記録されるのは、サーバーがいずれかのノードへ送ったメッセージと、`System` あての要求(`送信元>System コマンド`)です。
イベント(`System _イベント名`)は、受け取るノードが無くても要求の行が記録されます。
`STARS_Node` 自身が `System` へ出した要求と、`CommandDeny` などで拒否された要求は記録されません(拒否の応答は記録されます)。
`System` あての要求を配るのは、この .NET 版の kernel です(Perl 版の kernel では応答だけが記録されます)。

## 8. STARS コマンド

`STARS_Node` の名前あてに送ります(例: `Debugger getversion`)。

| コマンド | 応答 | 内容 |
|---|---|---|
| `help` | `@help getversion` | 使えるコマンドの一覧 |
| `getversion` | `@getversion syslogger .NET Version ...` | バージョン |

* コマンド名は大文字小文字を区別しません。応答には受け取った綴りをそのまま使います。
* これらのコマンドの要求は記録しません。

## 9. 終了とエラー

サーバーとの接続が切れると終了します。自動では再接続しないので、常駐させる場合はサービス管理の仕組みや
manager で再起動してください。

| 終了コード | 状況 |
|---|---|
| `0` | `syslogger.json` が無く、新しく作成した。`--help` / `--version` を表示した |
| `1` | 起動オプションの誤り、`--config` のファイルが無い、設定ファイルの内容に誤りがある、サーバーに接続できない、接続が切れた |

エラーは標準エラー出力に表示します。

| 症状 | 確認すること |
|---|---|
| `Could not open configuration file` | `--config` の指定を確認します |
| `Could not establish TCP/IP connection.` | サーバーが起動しているか、`STARS_IP` / `STARS_Port` が正しいか |
| `Could not connect to server.` | キーワードやキーファイル、`AllowHosts`、同じノード名の接続の有無 |
| `Key file does not exist.` | キーファイルの名前と置き場所 |
| `Exception in DataReceived handler: ...` | `Logfile_Path` のフォルダがあるか、書き込み権限があるか。このときのメッセージは記録されません |
| ほかのノードのメッセージが記録されない | `DebuggerNodes` に `STARS_Node` があるか、`IgnoreWords` に一致していないか |

大量のメッセージで syslogger の受信が追いつかないと、サーバーは Debugger ノードへのコピーを一時的に捨てます。
その場合は kernel のログに `debugger_slow` が出ます。

## ライセンス

Apache License 2.0([LICENSE](LICENSE))
