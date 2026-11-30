# STARS Manager マニュアル

manager は STARS のクライアントプログラムを管理するクライアントです。STARS サーバーに接続し、
他のノードからの指示でプログラムを起動・停止します。起動時の自動実行と、終了してしまったプログラムの
自動再起動もできます。Perl 版 STARS の `manager` を .NET に移植したものです。

STARS サーバー(kernel)にも manager の機能が内蔵されています。このプログラムは、サーバーとは別の
プロセスや別のマシンでプログラムを管理するときに使います。

## 1. 必要なもの

* .NET 10(ビルドには SDK、実行だけならランタイム)
* 接続先の STARS サーバー
* manager のノードの鍵ファイル(サーバーに登録した鍵と同じもの)
* 起動するプログラムの実行環境(perl、python3 など)

## 2. クイックスタート

1. ビルドします。

   ```
   dotnet build manager -c Release
   ```

   出力フォルダは `manager/bin/Release/net10.0/` です。

2. 出力フォルダの `manager.json` を編集します。接続先と、起動したいプログラムを書きます。

   ```json
   {
     "NodeName": "manager",
     "StarsServer": "localhost",
     "StarsPort": 6057,
     "StarsKey": "manager.key",
     "UseKill": true,
     "MasterNode": [ "term1" ],
     "AutoRun": [ "sample" ],
     "Devices": {
       "sample": {
         "Command": "python3 sample.py",
         "Dir": "/home/stars/client/sample"
       }
     }
   }
   ```

3. 鍵ファイルを置いて実行します。

   ```
   cd manager/bin/Release/net10.0
   dotnet manager.dll
   ```

   Windows では `manager.exe` でも起動できます。

4. 動作を確かめます。`term1` で STARS サーバーに接続し、次のように送ります。

   ```
   > manager hello
   < manager>term1 @hello Nice to meet you.
   > manager getpid sample
   < manager>term1 @getpid 12345
   ```

   終了するには Ctrl+C を押します。起動したプログラムも停止します。

別のマシンに配置する場合は、発行してできたフォルダをコピーします(例: Linux x64 向け)。

```
dotnet publish manager -c Release -r linux-x64 -o publish/manager
```

付属の `manager.key` は動作確認用です。運用するときは、鍵を作り直してください。

## 3. 起動方法

```
manager [--config <設定ファイル>]
```

| 引数 | 内容 |
|---|---|
| `--config <ファイル>` | 設定ファイル。既定は `manager.json` |
| `--help` | ヘルプを表示する |
| `--version` | バージョンを表示する |

設定ファイルと鍵ファイルは、カレントディレクトリを探し、無ければ実行ファイルのフォルダを探します。
`Dir` と `Logdir` に相対パスを書いた場合は、カレントディレクトリが基準です。

### 接続と再接続

接続できると、`AutoRun` のプログラムを順に起動します。

| 状況 | `Retry` が `false` | `Retry` が `true` |
|---|---|---|
| 再接続の前に設定ファイルを読めない | (再接続しない) | 15 秒後に読み直す |
| 接続できない | 終了する | 15 秒後にやり直す |
| 接続が切れた | 起動したプログラムを停止して終了する | プログラムを停止し、5 秒後に再接続する |

起動時に設定ファイルを読めない場合は、`Retry` の指定がわからないので終了します。
再接続の前には設定ファイルを読み直します。接続できると、`AutoRun` を再び実行します。

### 終了

Ctrl+C、SIGTERM、SIGHUP、コンソールを閉じる操作で終了します。このとき、起動中のプログラムをすべて停止します。
manager を強制終了した場合(`kill -9` など)は、停止できません。

| 終了コード | 意味 |
|---|---|
| `0` | 終了の指示による正常終了 |
| `1` | 設定ファイルの読み込み失敗、接続の失敗、切断 |

常駐させる場合は、systemd、タスクスケジューラ、NSSM などを使います。Windows サービスの登録機能はありません。

## 4. 設定ファイル

JSON 形式です。`//` と `/* */` のコメントと、末尾のカンマが使えます。キー名の大文字と小文字は区別しません。
知らないキーがあるとエラーになるので、綴りの間違いに気づけます。

### 全体の設定

| キー | 既定値 | 内容 |
|---|---|---|
| `NodeName` | `manager` | STARS のノード名 |
| `StarsServer` | `localhost` | STARS サーバーのホスト名 |
| `StarsPort` | `6057` | STARS サーバーのポート |
| `StarsKey` | `<NodeName>.key` | 鍵ファイル |
| `StarsInterval` | `5000` | プログラムの状態を確認する間隔(ミリ秒) |
| `Retry` | `false` | `true` で、接続の失敗や切断で終了せず、再接続を繰り返す(「接続と再接続」を参照) |
| `Logging` | `false` | `true` でログを出力する(`Logdir` も必要) |
| `Logdir` | なし | ログの出力先フォルダ |
| `UseKill` | `false` | 停止の方法(「停止の方法」を参照) |
| `StopTimeout` | `3000` | `UseKill` が `false` のときに終了を待つ時間(ミリ秒) |
| `MasterNode` | `[]` | 操作を許可するノード名の一覧。空ならすべて拒否する |
| `AutoRun` | `[]` | 接続後に起動するプログラムの一覧 |
| `Env` | `{}` | すべてのプログラムに設定する環境変数 |
| `Devices` | `{}` | 管理するプログラムの定義 |

`AutoRun` には `Devices` の名前を書きます。数字だけの文字列(例: `"2"`)は、その秒数だけ待つ指定です
(最大 86400)。待っている間は、STARS からの指示を処理しません。

### プログラムの定義(`Devices`)

`Devices` のキーがプログラムの名前です。名前に空白は使えません。

```json
"Devices": {
  "pm16c1": {
    "Command": "python3 pypmc.py --nodename pm16c1",
    "Dir": "/home/stars/client/pm16c16",
    "AutoRestart": true,
    "CheckInterval": 10000
  }
}
```

| キー | 既定値 | 内容 |
|---|---|---|
| `Command` | (必須) | 実行するコマンド |
| `Dir` | カレントディレクトリ | 作業フォルダ |
| `AutoRestart` | `false` | 終了していたら再起動する |
| `CheckInterval` | `15000` | 起動してから、状態の確認を始めるまでの時間(ミリ秒) |
| `Env` | `{}` | このプログラムに設定する環境変数。全体の `Env` より優先する |

### コマンドの書き方

`Command` の最初の語が実行ファイル、残りが引数です。空白を含む実行ファイル名は `\"` で囲みます。

```json
"Command": "\"C:\\Program Files\\app\\app.exe\" -n 1"
```

シェルは経由しません。パイプ、リダイレクト、`&&`、環境変数の展開、`cd` や `dir` などの組み込みコマンドは
使えません。必要な場合は、シェルスクリプトを作って `"/bin/sh start.sh"` のように指定します。

起動したプログラムの標準出力と標準エラーは、manager の画面に出ます。標準入力はパイプです。

### 自動再起動

`Devices` の `AutoRestart` が `true` のプログラムは、終了していると再起動します。
プログラムごとの指定だけで決まり、`AutoRun` に名前が無くても(`execute` で起動した場合も)対象です。

プログラムが終了していると、manager は `_NotRunning` を通知してから再起動します。
`terminate` で停止したプログラムは再起動しません。
一度も起動していないプログラムを、自動で起動することはありません。

### 停止の方法

| `UseKill` | 動作 |
|---|---|
| `true` | すぐに強制終了する。そのプログラムが起動した子プロセスも終了する |
| `false` | 標準入力を閉じて終了を待つ。`StopTimeout` 以内に終了しなければ強制終了する |

`false` は、標準入力が閉じられたら終了するプログラム向けです。

## 5. STARS コマンド

`MasterNode` に登録したノードから受け付けます。ノード名は完全に一致する必要があります。
コマンド名の大文字と小文字は区別しません。

応答は `@<コマンド> <結果>` です。失敗した場合は `@<コマンド> Er: <理由>` を返します。

| コマンド | 内容 | 成功時の結果 |
|---|---|---|
| `hello` | 応答の確認 | `Nice to meet you.` |
| `help` | コマンドの一覧 | 一覧 |
| `getversion` | バージョン | バージョン文字列 |
| `listnodes` | 定義されているプログラムの一覧 | 名前を空白区切り |
| `execute <名前>` | 起動する | `Ok:` |
| `terminate <名前>` | 停止する | `Ok:` |
| `restart <名前>` | 停止して起動する。停止中なら起動だけする | `Ok:` |
| `getpid <名前>` | プロセス ID | 番号(起動していなければ `0`) |
| `isalive <名前>` | 動作中かどうか | `1` または `0` |
| `getrundate <名前>` | 起動または停止した時刻 | 時刻を含む文 |
| `reloadsetting` | 設定ファイルを読み直す | `Ok:` |
| `startlogging` | ログの出力を始める | `Ok:` |
| `stoplogging` | ログの出力を止める | `Ok:` |

`execute` に数字を指定すると、その秒数だけ待ちます。

### 設定の読み直し

`reloadsetting` は、読み込みに失敗すると元の設定のまま動き続けます。起動中のプログラムは、そのままです。
接続先とノード名の変更は、次に接続するときから有効です。

### 通知(イベント)

manager は `System` へ次のイベントを送ります。受け取るノードは、`System flgon <manager のノード名>` を送ります。

| イベント | 意味 |
|---|---|
| `_Executed <名前>` | 起動した |
| `_Terminated <名前>` | 動作中のプログラムを停止した |
| `_ChildExited <名前>` | プログラムのプロセスが終了した |
| `_NotRunning <名前>` | 定期確認で、終了しているのを見つけた |

## 6. ログ

`Logging` が `true` で `Logdir` を指定すると、画面と `Logdir` の `manager_yyyyMMdd.log` に記録します。
フォルダは先に作ってください。フォルダが無い場合や書き込めない場合は、ログの出力を止めます。

接続の失敗、起動の失敗、拒否した指示などのエラーは、ログが無効でも標準エラーに出ます。
古いログファイルは削除しません。

## 7. 困ったとき

| 表示 | 原因と対処 |
|---|---|
| `Could not open Def file` | 設定ファイルがありません。`--config` の指定を確認します |
| `Bad Def file` | JSON の誤り、知らないキー、`Command` が空、`AutoRun` に未定義の名前があります |
| `key file '...' not found` | 鍵ファイルがありません |
| `Could not connect to Stars Server` | サーバーが動いているか、ホスト名、ポート、鍵を確認します |
| `Could not open <コマンド> (...)` | 起動できません。かっこ内の理由を見て、実行ファイルのパスと `Dir` を確認します |
| `You do not have a permission.` | 送信元が `MasterNode` にありません |
| `Bad drivername` | 名前の指定が無いか、`Devices` にありません |
| `... is already running.` / `... is not running.` | すでに起動している、または起動していません |
| `Bad command` | 知らないコマンドです |

### 起動してもすぐに終了する

`Started <名前>.` が出ても、プログラムがエラーで終了していることがあります。画面に出るプログラム側の
エラーメッセージを確認してください。

### `Can't locate stars.pm in @INC`

perl 5.26 以降は、カレントディレクトリからモジュールを読みません。次のどれかで対処します。

* `Command` に `-I.` を付ける: `"Command": "perl -I. syslogger"`
* 環境変数を設定する: `"Env": { "PERL_USE_UNSAFE_INC": "1" }`
* `stars.pm` を共通のフォルダに置く: `"Env": { "PERL5LIB": "/home/stars/lib" }`

## 8. Perl 版からの移行

設定ファイルは `manager.cfg` から JSON に変わりました。`manager.cfg` はそのままでは読めません。

| `manager.cfg` | `manager.json` |
|---|---|
| `yes` / `no` | `true` / `false` |
| `MasterNode = a b` | `"MasterNode": [ "a", "b" ]` |
| `AutoRun = a 2 b` | `"AutoRun": [ "a", "2", "b" ]` |
| `Dev:x = ...` | `"Devices": { "x": { "Command": "..." } }` |
| `Dev:x:Dir` | `Devices` の `x` の `Dir` |
| `Dev:x:AutoRestart` | `Devices` の `x` の `AutoRestart` |
| `Dev:x:AutoRestart:CheckInterval` | `Devices` の `x` の `CheckInterval` |

そのほかの主な違いは次のとおりです。

* `restart` コマンド、`Env`、`StopTimeout` を追加しました。
* 全体の `AutoRestart` は廃止しました。残っているとエラーになるので、削除してください。
  自動再起動は、プログラムごとの `AutoRestart` だけで決まります。`AutoRun` に名前が無くても再起動します。
* コマンドはシェルを経由せずに起動します。
* 再接続は、設定の `Retry` を `true` にしたときに行います。
* Windows サービス(PerlSvc)の機能はありません。

## ライセンス

Apache License, Version 2.0 です。[LICENSE](LICENSE) を参照してください。
