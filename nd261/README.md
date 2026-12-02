# nd261 マニュアル

nd261 は、HEIDENHAIN ND261 エンコーダ表示器の値を NPort(TCP)経由で読み、STARS のノードとして公開する
常駐クライアントです。Perl 版 nd261 の .NET への移植です。

## 1. 必要なもの

* .NET 10(ビルドには SDK、実行だけならランタイム)
* 接続先の STARS サーバー(kernel)
* ND261 に接続した NPort(TCP サーバーモード)
* 接続に使うノードのキーファイル(`<ノード名>.key`。`nd261.key` はビルド時にコピーされます)

## 2. クイックスタート

```
dotnet build nd261 -c Release
cd nd261/bin/Release/net10.0
dotnet nd261.dll nd261
```

出力フォルダの `nd261.json` で、少なくとも `DeviceIpAddr` と `DevicePort` を環境に合わせてください。
Windows では `nd261.exe nd261` でも起動できます。終了するには Ctrl+C を押します。

## 3. 起動オプション

```
nd261 <ノード名> [--config <設定ファイル>] [--debug]
```

| 引数 | 内容 |
|---|---|
| `<ノード名>` | STARS のノード名。設定ファイルの同じ名前の項目を使います。省略するとヘルプを表示します |
| `--config <ファイル>` | 設定ファイル。既定は `nd261.json` |
| `--debug` | 通信内容を表示します(7 章) |
| `--help` / `--version` | ヘルプ / バージョンを表示する |

設定ファイルの探し方と、無いときに雛形を作る動作は [erxc](../erxc/README.md) と同じです。
STARS サーバー側の準備(`AllowHosts`、キーファイル)も同様です。

## 4. 設定ファイル `nd261.json`

トップレベルのキーがノード名です。`Common` は全ノード共通の既定値で、ノード側に同じ項目があればノード側が使われます。
コメント(`//`、`/* */`)と末尾のカンマを書けます。項目名の大文字小文字は区別しません。
知らない項目や不正な値があると、起動時にエラーになります。

| 項目 | 既定値 | 内容 |
|---|---|---|
| `DeviceIpAddr` | (必須) | NPort の IP アドレスまたはホスト名 |
| `DevicePort` | `4001` | NPort の TCP ポート |
| `DeviceTimeout` | `2` | 装置の応答を待つ時間(秒)。0 より大きく 60 以下 |
| `AverageCount` | `1` | `GetValue` で装置から読んで平均する回数(1〜10000) |
| `DigitNum` | `4` | `GetValue` の小数点以下の桁数(1〜15) |
| `Invert` | `false` | `true` にすると値の符号を反転します |
| `StarsServer` | `localhost` | STARS サーバーのホスト名または IP アドレス |
| `StarsPort` | `6057` | STARS サーバーの TCP ポート |
| `StarsKey` | `<ノード名>.key` | キーファイル |

## 5. STARS コマンド

コマンド名は大文字小文字を区別しません。応答は `@` に続けて受け取ったコマンドをそのまま返し、その後に結果が付きます。
失敗した場合は `Er:` とエラー内容を返します。

| コマンド | 内容 | 応答 |
|---|---|---|
| `GetValue` | 装置に値を問い合わせ(`AverageCount` 回の平均)、`Invert` を反映して返す | `DigitNum` 桁の小数 |
| `hello` | 挨拶 | `nice to meet you.` |
| `help` | コマンドの一覧 | |
| `getversion` | nd261 のバージョン | |

```
term1>nd261 GetValue
nd261>term1 @GetValue 12.3456
```

## 6. 終了とエラー

装置または STARS サーバーとの接続が切れると終了します。自動では再接続しないので、常駐させる場合は
サービス管理の仕組みや manager で再起動してください。終了コードは、正常終了が `0`、設定の誤りや接続の失敗が `1` です。

| 応答 | 原因 |
|---|---|
| `Er: Bad command or parameter.` | コマンド名の誤り |
| `Er: Device error.` | 装置が `DeviceTimeout` 以内に応答しない |
| `Er: Device returned bad format.` | 装置の応答が `+ 12.3456 mm` のような形式でない |
| `Er: <名前> is down.` | 存在しないノードあてのコマンド |

## 7. デバッグ表示

`--debug` を付けると、STARS の送受信(`STARS RCV:` / `STARS SND:`)、装置とのやり取り(`WT:` / `RD:`)、
各回の読み取り値と平均を標準出力に表示します。

## 8. Perl 版からの移行

* 設定は、スクリプト冒頭の変数ではなく `nd261.json` に書きます。
* オプションの `-avgcount` `-digitnum` `-i` は、それぞれ `AverageCount` `DigitNum` `Invert` に移りました。
  `-d` と `-h` は使えません(`--debug`、`--help` を使います)。
* STARS サーバーはコマンドラインではなく `StarsServer` で指定します。
* 装置の応答を待つ時間の既定は Perl 版と同じ 2 秒です。
* エラーの文言を erxc に合わせました(`The hardware does not respond.` → `Device error.`、
  `Bad data received from the hardware.` → `Device returned bad format.`)。
* `help GetValue` への応答はなくなりました。

## ライセンス

Apache License 2.0([LICENSE](LICENSE))。移植元の Perl 版の著作権表示は [NOTICE](NOTICE) にあります。
