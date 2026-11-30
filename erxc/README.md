# erxc マニュアル

erxc は、ツジ電子のエンコーダカウンタ(ER4C-04 / ER2C-04 / ER4C-03A / ER2C-03A)を TCP経由で
制御し、STARS のノードとして公開する常駐クライアントです。Perl 版 erxc の .NET への移植です。

カウンタの各チャンネルは `<ノード名>.<チャンネル名>`(例: `er4c.G`)というノードになり、計算式で換算した値の読み出し、
プリセット、原点サーチなどができます。

## 1. 必要なもの

* .NET 10(ビルドには SDK、実行だけならランタイム)
* 接続先の STARS サーバー(kernel)
* エンコーダカウンタと、TCP で接続できる NPort。装置が無いときは [仮想装置 er4c_sim](../Emulator/er4c_sim/README.md) で試せます
* 接続に使うノードのキーファイル(`<ノード名>.key`)

## 2. クイックスタート

1. ビルドします。

   ```
   dotnet build erxc -c Release
   ```

2. 出力フォルダ(`erxc/bin/Release/net10.0/`)の `erxc.json` を確認します。少なくとも、使うノードの
   `DeviceIpAddr`、`DevicePort`、`StarsServer` を環境に合わせてください。
3. キーファイル `<ノード名>.key` が出力フォルダにあることを確認します(`er2c.key` と `er4c.key` はビルド時にコピーされます)。
4. ノード名を指定して実行します。

   ```
   cd erxc/bin/Release/net10.0
   dotnet erxc.dll er4c
   ```

   Windows では `erxc.exe er4c` でも起動できます。終了するには Ctrl+C を押します。

別のマシンに配置する場合は、発行してできたフォルダをコピーします(例: Linux x64 向け)。

```
dotnet publish erxc -c Release -r linux-x64 -o publish/erxc
```

## 3. 起動オプション

```
erxc <ノード名> [--config <設定ファイル>] [--debug]
```

| 引数 | 内容 |
|---|---|
| `<ノード名>` | STARS のノード名。設定ファイルの同じ名前の項目を使います。省略するとヘルプを表示します |
| `--config <ファイル>` | 設定ファイル。既定は `erxc.json` |
| `--debug` | 通信内容を表示します(9 章) |
| `--help` | ヘルプを表示する |
| `--version` | バージョンを表示する |

* 設定ファイルはカレントディレクトリを探し、無ければ実行ファイルのフォルダを探します。
* `--config` で指定したファイルがどちらにも無いときは、エラーで終了します。
* `--config` を指定せずに起動して `erxc.json` が無いときは、実行ファイルのフォルダに雛形を作成して終了します。
  雛形はビルドした時点のプロジェクトの `erxc.json` と同じ内容なので、IP アドレスなどを必ず確認してください。
* `--version` が表示するのはビルドのバージョンです。STARS の `getversion` コマンドの応答とは異なります。

## 4. サーバー側の準備

* **接続元の許可**: erxc を動かすホストが、kernel の `kernel.json` の `AllowHosts` に含まれている必要があります。
* **キー**: kernel の鍵フォルダに `<ノード名>.key` が必要です。

erxc 側のキーファイルは、カレントディレクトリ、無ければ実行ファイルのフォルダから探します。
ファイル名は設定の `StarsKey` で変更できます。

同じノード名で接続できるのは 1 つだけです(サーバーが再接続を許可している場合を除く)。

## 5. 設定ファイル `erxc.json`

### 構成

トップレベルのキーがノード名です。1 つのファイルに複数のノードを書けます。

```json
{
  "er4c": {
    "ChName": [ "G", "M2", "C", "D" ],
    "StarsServer": "localhost",
    "DeviceIpAddr": "192.168.100.153",
    "DevicePort": 7777,
    "Channels": {
      "G": {
        "Calc": "(INPUT - OFFSET) * FACTOR",
        "Offset": -87703.854,
        "Factor": "-0.002/3600.0",
        "Format": "%.8f"
      }
    }
  }
}
```

`Common` というキーを置くと、全ノード共通の既定値になります。ノード側に同じ項目があれば、ノード側が使われます。
`Channels` は項目単位ではなく**まとめて**置き換わるので、`Channels` は各ノード側に書いてください。

### ノードの項目

| 項目 | 既定値 | 内容 |
|---|---|---|
| `ChName` | (必須) | チャンネル名の配列(1〜4 個、重複不可)。順に装置の A, B, C, D に対応します |
| `DeviceIpAddr` | (必須) | NPort の IP アドレスまたはホスト名 |
| `DevicePort` | `7777` | NPort の TCP ポート |
| `DeviceTimeout` | `1` | 装置の応答を待つ時間(秒)。0 より大きく 60 以下 |
| `DataLengthOption` | (なし) | `"L"` を指定するとカウント値を 10 桁として読みます。指定しなければ 7 桁です |
| `StarsServer` | `localhost` | STARS サーバーのホスト名または IP アドレス |
| `StarsPort` | `6057` | STARS サーバーの TCP ポート |
| `StarsKey` | `<ノード名>.key` | キーファイル |
| `Channels` | (なし) | チャンネルごとの設定(次の表)。キーは `ChName` の名前 |

### チャンネルの項目

| 項目 | 既定値 | 内容 |
|---|---|---|
| `Calc` | `"INPUT*FACTOR+OFFSET"` | `GetValue` の換算式 |
| `Factor` | `1` | 係数。数値、または `"0.002/3600"` のような式の文字列 |
| `Offset` | `0` | オフセット。数値、または式の文字列 |
| `Format` | `"%.4f"` | `GetValue` の出力書式。`%f` `%e` `%g` `%d`(精度指定 `%.8f` などは `%d` 以外で有効)を 1 つだけ含めます |
| `Average` | `1` | 装置から読んで平均する回数(1 以上) |

`Calc` で使えるのは、`INPUT`(カウント値の平均)、`FACTOR`、`OFFSET`、数値(指数表記可)、`+ - * /`、`( )` です。

### 書き方の注意

* コメント(`//`、`/* */`)と末尾のカンマを書けます。ただし、**実行中に値を書き換えるとファイル全体が書き直され、コメントは消えます**。
  残したい説明は `"Comment"` という項目に書いてください。
* 項目名の大文字小文字は区別しません。ノード名とチャンネル名は区別します。
* 知らない項目や不正な値があると、起動時にエラーになります。
* 起動後にファイルを手で編集しても反映されません。再起動してください。
* ビルドすると、プロジェクトの `erxc/erxc.json` が出力フォルダへコピーされます。プロジェクト側を更新した後の
  ビルドでは、出力フォルダの内容(実行中に保存した値を含む)が上書きされます。

## 6. STARS コマンド

コマンド名は大文字小文字を区別しません。ノード名とチャンネル名は区別します。
応答は `@` に続けて受け取ったコマンドをそのまま返し、その後に結果が付きます。

```
term1>er4c.G GetValue
er4c.G>term1 @GetValue 0.01234567
```

失敗した場合は `Er:` とエラー内容を返します。

### ノード `<ノード名>`

| コマンド | 応答 |
|---|---|
| `hello` | `nice to meet you.` |
| `help` | コマンドの一覧 |
| `listnodes` | チャンネル名の一覧 |
| `getversion` | erxc のバージョン、装置のファームウェアとハードウェアのバージョン |

### チャンネル `<ノード名>.<チャンネル名>`

| コマンド | 内容 | 応答 |
|---|---|---|
| `GetValue` | 換算した値を読む | `Format` の書式の値 |
| `GetRawValue` | カウント値を読む(`Average` 回の平均。小数部は切り捨て) | 整数 |
| `Preset <整数>` | カウンタに値を設定する。範囲は ±8388607 | `Ok:` |
| `ScanHome` | 原点サーチを開始する | `Ok:` |
| `StopScan` | 原点サーチを中止する | `Ok:` |
| `IsBusy` | 原点サーチ中かどうか | `1`: サーチ中、`0`: 停止 |
| `SetHPMode <U\|D\|1\|0>` | 原点サーチのモードを設定する。`1` は `U`、`0` は `D` と同じ | `Ok:` |
| `GetHPMode` | 原点サーチのモードを読む | `1`: U、`0`: D |
| `GetOffset` | オフセットを読む | 数値 |
| `SetOffset <数値>` | オフセットを変更する(**ファイルには保存しない**) | `Ok:` |
| `hello` / `help` / `getversion` | 挨拶 / コマンドの一覧 / erxc のバージョン | |

`Preset`、`ScanHome`、`StopScan`、`SetHPMode` は装置からの応答を待ちません。`Ok:` はコマンドを送ったことを示します。

### 設定値のノード

換算に使う値は、チャンネルの下のノードで読み書きできます。どれも `hello`、`help`、`getversion`、`GetValue`、`SetValue` に対応します。

| ノード | `GetValue` の応答 | `SetValue` に指定できる値 |
|---|---|---|
| `<ノード名>.<チャンネル名>.Offset` | 現在のオフセット | 数値(指数表記可) |
| `<ノード名>.<チャンネル名>.Factor` | 設定した式の文字列 | 数値、または `0.002/3600` のような式 |
| `<ノード名>.<チャンネル名>.Average` | 平均回数 | 1〜10000 の整数 |
| `<ノード名>.<チャンネル名>.Calc` | 換算式の文字列 | `INPUT` `FACTOR` `OFFSET`、数値(指数表記可)、`+ - * /`、`( )`、空白からなる式 |

```
term1>er4c.G.Offset SetValue -50859.7
er4c.G.Offset>term1 @SetValue -50859.7 Ok:
```

* `SetValue` が成功すると、すぐに反映し、**設定ファイルにも保存します**。保存先は起動時に読んだファイルです。
* 保存できなかったときは値を変えず、`Er: Could not write config file.` を返します。
* 保存するとファイル内のコメントは消えます(5 章)。
* `Common` に `Channels` を書いている場合に `SetValue` を使うと、ノード側に `Channels` が作られ、再起動後は
  `Common` の `Channels` が使われなくなります。`SetValue` を使うときは `Channels` を各ノード側に書いてください。

### イベント

`ScanHome` を実行すると、`<ノード名>.<チャンネル名>` から `System` へ `_ChangedIsBusy 1` を送ります。
その後は約 500ms ごとに装置の状態を確認し、サーチが終わると `_ChangedIsBusy 0` を送ります。
状態の問い合わせが 3 回続けて失敗した場合も、停止したものとして `_ChangedIsBusy 0` を送ります。

## 7. 設定クライアント erxc_config

Windows では、`erxc_config` を使うと、各チャンネルの値の表示と、`Offset` / `Factor` / `Average` などの
書き換えを画面から行えます。

```
dotnet run --project erxc_config
```

## 8. 終了とエラー

装置または STARS サーバーとの接続が切れると終了します。自動では再接続しないので、常駐させる場合は
サービス管理の仕組みや manager で再起動してください。

| 終了コード | 状況 |
|---|---|
| `0` | Ctrl+C で終了した。雛形を作成した。ヘルプやバージョンを表示した |
| `1` | 起動オプションや設定の誤り、装置や STARS サーバーに接続できない、接続が切れた |

### 起動時と実行中の表示

| 表示 | 確認すること |
|---|---|
| `Could not open configuration file` | `--config` の指定 |
| `Bad node name.` | ノード名が設定ファイルにあるか(大文字小文字も一致させる) |
| `Could not connect Encoder` | NPort の電源とネットワーク、`DeviceIpAddr` / `DevicePort` |
| `Could not connect Stars server` | `StarsServer` / `StarsPort`、キーファイル、`AllowHosts`、同じノード名の接続の有無 |
| `[stars] key file '...' not found` | キーファイルの名前と置き場所 |
| `Device connection closed.` | NPort との接続が切れた |
| `STARS connection closed.` | STARS サーバーとの接続が切れた |
| `config write error: ...` | 設定ファイルの書き込み権限や空き容量 |

### コマンドへのエラー応答

| 応答 | 原因 |
|---|---|
| `Er: Bad command or parameter.` | コマンド名や引数の誤り |
| `Er: Bad expression.` | `Calc` の `SetValue` の式に誤りがある |
| `Er: Out of range.` | `Preset` や `Average` の値が範囲外 |
| `Er: Device error.` | 装置が `DeviceTimeout` 以内に応答しない |
| `Er: Device returned bad format.` | 装置の応答が想定外。`DataLengthOption` の指定も確認してください |
| `Er: Calculation error.` | 換算結果が数値にならない(0 での割り算など) |
| `Er: Could not write config file.` | 設定ファイルに保存できない |
| `Er: <名前> is down.` | 存在しないチャンネルやノードあてのコマンド |

erxc はコマンドを 1 つずつ処理します。`Average` が大きいチャンネルを読んでいる間は、他のコマンドの応答も待たされます。

## 9. デバッグ表示

`--debug` を付けると、次の内容を標準出力に表示します。時刻は付きません。

| 表示 | 内容 |
|---|---|
| `### Connecting to <サーバー> as <ノード名>.###` | STARS サーバーへの接続開始 |
| `STARS RCV: ...` | STARS から受信したメッセージ |
| `STARS SND: ...` | STARS へ送信したメッセージ |
| `WT: ...` | 装置へ送ったコマンド |
| `RD: ...` | 装置からの応答 |
| `Device error.` / `Device returned bad format.: ...` | 装置との通信の失敗 |

## 10. Perl 版からの移行

* 設定は `config.pl` ではなく `erxc.json` に書きます。
* 換算式は Perl の式ではなく、5 章の範囲の式だけが使えます。出力書式は `%f` `%e` `%g` `%d` のみです。
* 起動オプションは 3 章のとおりです。`-d` と `-h` は使えません(`--debug`、`--help` を使います)。
* `Preset` は整数、`SetOffset` は数値だけを受け付けます。
* 装置の応答を待つ時間の既定は 1 秒です(Perl 版は 3 秒)。
* 原点サーチ中の状態の問い合わせは、1 回失敗しても停止とは判定しません。
* 設定値のノード(`.Offset` `.Factor` `.Average` `.Calc`)を追加しました。

## ライセンス

Apache License 2.0([LICENSE](LICENSE))。移植元の Perl 版の著作権表示は [NOTICE](NOTICE) にあります。
