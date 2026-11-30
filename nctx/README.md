# nctx マニュアル

nctx は、ツジ電子のカウンタ(NCT08 / CT08〜CT64、NCT・DCT の 01F 型を含む)を NPort(TCP)経由で制御し、STARS のノードとして
公開する常駐クライアントです。Perl 版 nctx の .NET への移植です。

カウンタの各チャンネルは `<ノード名>.<カウンタ名>`(例: `nct08.C00`、`nct08.TMR`)というノードになり、
値の読み出し、計数の開始と停止、プリセット、ゲート同期のデータ収集などができます。

## 1. 必要なもの

* .NET 10(ビルドには SDK、実行だけならランタイム)
* 接続先の STARS サーバー(kernel)
* カウンタと、TCP で接続できる NPort。装置が無いときは [仮想装置 ctxx01f_sim](../Emulator/ctxx01f_sim/README.md) で試せます(CT08〜CT64)
* 接続に使うノードのキーファイル(`<ノード名>.key`)

## 2. クイックスタート

1. キーファイル `<ノード名>.key` を用意します。`nct08.key` `ct08.key` `ct16.key` `ct32.key` `ct48.key` は、
   プロジェクトのフォルダ(`nctx/`)に置くとビルド時に出力フォルダへコピーされます。
   それ以外の名前は、出力フォルダに直接置いてください。
2. ビルドします。

   ```
   dotnet build nctx -c Release
   ```

3. 出力フォルダ(`nctx/bin/Release/net10.0/`)の `nctx.json` を確認します。少なくとも、使うノードの
   `DeviceIpAddr`、`DevicePort`、`StarsServer` を環境に合わせてください。
4. ノード名を指定して実行します。

   ```
   cd nctx/bin/Release/net10.0
   dotnet nctx.dll nct08
   ```

   Windows では `nctx.exe nct08` でも起動できます。終了するには Ctrl+C を押します。

別のマシンに配置する場合は、発行してできたフォルダをコピーします(例: Linux x64 向け)。

```
dotnet publish nctx -c Release -r linux-x64 -o publish/nctx
```

## 3. 起動オプション

```
nctx <ノード名> [--config <設定ファイル>] [--debug]
```

| 引数 | 内容 |
|---|---|
| `<ノード名>` | STARS のノード名。設定ファイルの同じ名前の項目を使います。省略するとヘルプを表示します |
| `--config <ファイル>` | 設定ファイル。既定は `nctx.json` |
| `--debug` | 通信内容を表示します(9 章) |
| `--help` | ヘルプを表示する |
| `--version` | バージョンを表示する |

* 設定ファイルはカレントディレクトリを探し、無ければ実行ファイルのフォルダを探します。
* `--config` で指定したファイルがどちらにも無いときは、エラーで終了します。
* `--config` を指定せずに起動して `nctx.json` が無いときは、実行ファイルのフォルダに雛形を作成して終了します。
  雛形はビルドした時点のプロジェクトの `nctx.json` と同じ内容なので、IP アドレスなどを必ず確認してください。
* `--version` が表示するのはビルドのバージョンです。STARS の `getversion` コマンドの応答とは異なります。

## 4. サーバー側の準備

* **接続元の許可**: nctx を動かすホストが、kernel の `kernel.json` の `AllowHosts` に含まれている必要があります。
* **キー**: kernel の鍵フォルダに `<ノード名>.key` が必要です。

nctx 側のキーファイルは、カレントディレクトリ、無ければ実行ファイルのフォルダから探します。
ファイル名は設定の `StarsKey` で変更できます。

同じノード名で接続できるのは 1 つだけです(サーバーが再接続を許可している場合を除く)。

## 5. 設定ファイル `nctx.json`

### 構成

トップレベルのキーがノード名です。1 つのファイルに複数のノードを書けます。

```json
{
  "Common": { "StarsServer": "localhost" },
  "nct08": {
    "DeviceIpAddr": "192.168.100.151",
    "DevicePort": 7777,
    "RawEnable": false
  }
}
```

`Common` というキーを置くと、全ノード共通の既定値になります。ノード側に同じ項目があれば、ノード側が使われます。

### 項目

| 項目 | 既定値 | 内容 |
|---|---|---|
| `DeviceIpAddr` | (必須) | NPort の IP アドレスまたはホスト名 |
| `DevicePort` | `7777` | NPort の TCP ポート |
| `StarsServer` | `localhost` | STARS サーバーのホスト名または IP アドレス |
| `StarsPort` | `6057` | STARS サーバーの TCP ポート |
| `StarsKey` | `<ノード名>.key` | キーファイル |
| `ChName` | `C00`, `C01`, …, `TMR` | カウンタ名の配列。最後がタイマです。タイマを除く数は 8 の倍数にします |
| `RawEnable` | `false` | `true` にすると `SendRawCommand` を使えます |
| `ReadValueFormat` | (自動) | `"D"`: 10 進で読む(`RDAL?`)、`"X"`: 16 進で読む(`RDALH?`)。省略すると機種と版数で決めます |
| `ChangedValue` | `false` | `true` にすると、計数が止まったときなどに値とオーバーフローのイベントを送ります(7 章) |
| `Flushdata` | `0` | 計数中に値のイベントを送る間隔(ミリ秒、100 の倍数)。`0` は送りません |
| `StopOverflow` | `false` | `true` にすると、オーバーフローを検出したら計数を止めます |
| `OverflowValue` | (なし) | オーバーフローしたカウンタの値の代わりに返す値(負の数)。指定しないか `0` なら置き換えません |
| `Register` | (なし) | 複数台を使う場合の接続先の配列(次の項) |

### 複数台を使う

`Register` に装置の数だけ要素を書くと、1 つの nctx で複数台を扱えます。

```json
{
  "nct08": {
    "Register": [
      { "DeviceIpAddr": "192.168.100.151" },
      { "DeviceIpAddr": "192.168.100.152", "NodeName": "nct08.b", "CounterTag": "nct08.b" }
    ]
  }
}
```

| 項目 | 省略したとき | 内容 |
|---|---|---|
| `DeviceIpAddr` | ノードの `DeviceIpAddr` | NPort の IP アドレス |
| `DevicePort` | ノードの `DevicePort` | NPort の TCP ポート |
| `NodeName` | `<ノード名>` | この装置(コントローラ)のノード名。`<ノード名>` か `<ノード名>.` で始まる名前 |
| `CounterTag` | `NodeName` | カウンタ名の前に付ける名前。同じ決まりです |
| `NodeNo` | 0 から順 | コントローラ番号 |
| `ChName` | ノードの `ChName` | この装置のカウンタ名 |

`NodeName` とカウンタ名は、全体で重複できません。複数台を同じ `CounterTag` にまとめる場合は、`ChName` を装置ごとに
変えてください。

### 書き方の注意

* コメント(`//`、`/* */`)と末尾のカンマを書けます。
* 項目名の大文字小文字は区別しません。ノード名とカウンタ名は区別します。
* 知らない項目や不正な値があると、起動時にエラーになります。説明は `"Comment"` という項目にも書けます。
* `ChName` は、空白で区切った 1 つの文字列でも指定できます。
* ビルドすると、プロジェクトの `nctx/nctx.json` が出力フォルダへコピーされます。

## 6. STARS コマンド

コマンド名は大文字小文字を区別しません。ノード名とカウンタ名は区別します。
応答は `@` に続けて受け取ったコマンドをそのまま返し、その後に結果が付きます。

```
term1>nct08.C00 GetValue
nct08.C00>term1 @GetValue 100
```

失敗した場合は `Er:` とエラー内容を返します。

あて先は次の 4 種類です。どれも `hello`、`help`、`help <コマンド名>`、`getversion` に対応します。

| あて先 | 例 | 内容 |
|---|---|---|
| ノード | `nct08` | 全体の情報 |
| カウンタタグ | `nct08` | タグ配下のカウンタをまとめて扱う |
| コントローラ | `nct08` | 装置 1 台の操作 |
| カウンタ | `nct08.C00` | カウンタ 1 つの操作 |

装置が 1 台で `Register` を書かない場合、ノード、カウンタタグ、コントローラはすべて `<ノード名>` です。
同じコマンド名があるときは、ノード、カウンタタグ、コントローラの順に解釈します。

### 6.1 ノード

| コマンド | 内容 |
|---|---|
| `GetAllNodeNameList` | すべてのノード名 |
| `GetAllControllerNodeNameList` | コントローラのノード名 |
| `GetAllCounterNodeNameList` | カウンタのノード名 |
| `GetAllCounterTopNodeNameList` | カウンタタグの名前 |
| `SetInternalMonitorEnable <0\|1>` | 周期監視(7 章)を止める / 動かす |
| `GetInternalMonitorEnable` / `IsInternalMonitorEnable` | 周期監視の状態 |
| `flushdata` / `flushdatatome` | 全装置の状態を読み直し、イベントを `System` / 自分あてに送る |

名前の一覧は `,` 区切りです。

### 6.2 カウンタタグ

番号は、タグの中の通し番号(0 から)です。

| コマンド | 内容 |
|---|---|
| `GetCounterList` | カウンタ名の一覧 |
| `GetCounterName <番号>` | その番号のカウンタ名 |
| `GetCounterNumber <カウンタ名>` | そのカウンタの番号 |
| `GetValue [番号]` | 全カウンタ(`,` 区切り)または指定した 1 つの値 |
| `IsOverflow [番号]` | 同様にオーバーフローの状態(`1` / `0`) |
| `CounterReset [番号]` | 全部または指定した 1 つを 0 にする |

### 6.3 コントローラ

以下の「番号」は装置内のカウンタ番号で、0 から始まり、最後がタイマです(8 チャンネルの装置ではタイマは 8)。
タイマの 1 つ前をプリセットカウンタとして扱います。

#### 情報

| コマンド | 内容 |
|---|---|
| `GetControllerNumber` | コントローラ番号 |
| `GetDeviceType` | 機種名 |
| `GetRomVersion` | ファームウェアの版 |
| `GetHardwareVersion` | ハードウェアの版(NCT08-01B の 1.04 以降と CT シリーズ)。01F 型へは `VERH`、ほかへは `VERH?` を送ります |
| `GetReadValueFormat` | 値の読み方。`1`: 16 進、`0`: 10 進 |
| `GetCounterNodeNameList` | カウンタのノード名の一覧 |
| `GetCounterNodeName <番号>` | その番号のカウンタのノード名 |
| `GetCounterNumberByNodeName <ノード名>` | そのカウンタの番号 |

#### 計数

| コマンド | 内容 |
|---|---|
| `CountStart` | 計数を開始する(計数中は `Er: Busy.`) |
| `Stop` | 計数を停止する |
| `IsBusy` | `1`: 計数中、`0`: 停止 |
| `GetValue [番号\|開始-終了]` | 値を読む。複数は `,` 区切り |
| `GetValuePresetCounter` / `GetValueTimer` | プリセットカウンタ / タイマの値 |
| `IsOverflow [番号\|開始-終了]` | オーバーフローの状態 |
| `IsOverflowPresetCounter` / `IsOverflowTimer` | プリセットカウンタ / タイマの状態 |
| `CounterReset [番号\|開始-終了]` | カウンタを 0 にする。指定しなければ全部 |
| `PresetCounterReset` / `TimerReset` | プリセットカウンタ / タイマを 0 にする |
| `flushdata` / `flushdatatome` | 状態を読み直してイベントを送る |

#### プリセット

| コマンド | 内容 |
|---|---|
| `SetStopMode <C\|T\|N>` | 自動停止の条件。`C`: プリセットカウンタ、`T`: タイマ、`N`: 手動 |
| `GetStopMode` | 現在の条件 |
| `SetCountPreset <値>` / `GetCountPreset` | カウンタのプリセット値(カウント) |
| `SetCountPresetK <値>` / `GetCountPresetK` | カウンタのプリセット値(キロカウント) |
| `SetTimerPreset <値>` / `GetTimerPreset` | タイマのプリセット値(マイクロ秒) |
| `SetTimerPresetK <値>` / `GetTimerPresetK` | タイマのプリセット値(ミリ秒) |

設定のコマンドは、計数中は `Er: Busy.` になります。指定できる上限は機種で異なります。

| 機種 | `SetCountPreset` | `SetCountPresetK` | `SetTimerPreset` | `SetTimerPresetK` |
|---|---|---|---|---|
| NCT08-01 | 4294967295 | 4294967 | 4294967295 | 4294967 |
| NCT08-01B | 4294967295 | 4294967 | 1099511627775 | 1099511627 |
| NCT08-01A、NCT08-02、CT シリーズ(NCT-01F、DCT-01F を含む) | 281474976710655 | 281474976710 | 1099511627775 | 1099511627 |

#### ゲートとゲート同期

| コマンド | 内容 |
|---|---|
| `SetGateEnable <0\|1>` / `GetGateEnable` | ゲート入力の無効 / 有効 |
| `GateSyncDataReset` | 収集データを消去する(下の「ロック」を参照) |
| `GateSyncStartAddressReset` | 開始アドレスを戻す |
| `SetGateSyncStartAddress <番地>` / `GetGateSyncStartAddress` | 開始アドレス(0〜9999) |
| `SetGateSyncEndAddress <番地>` / `GetGateSyncEndAddress` | 終了アドレス(0〜9999) |
| `SetGateSyncDataMode <DIF\|D\|FUL\|F>` / `GetGateSyncDataMode` | データの記録方式(CT シリーズは 1.08 以降) |
| `GateSyncGateModeStart` | ゲートモードで収集を開始する |
| `GateSyncEdgeModeStart` | エッジモードで収集を開始する |
| `GateSyncGateTimerModeStart` | ゲートタイマモードで収集を開始する |
| `SetGateSyncGateTimerOnTime <値>` / `GetGateSyncGateTimerOnTime` | ゲートタイマの ON 時間 |
| `SetGateSyncGateTimerOffTime <値>` / `GetGateSyncGateTimerOffTime` | ゲートタイマの OFF 時間 |
| `GetGateSyncStatus` | 装置が返す状態の文字列 |
| `GetGateSyncStatusFlg` | `N`: 停止、`E`: エッジ、`T`: タイマ、`G`: ゲート、`H`: 16 進 |
| `GetGateSyncData` / `GetGateSyncHexData` | 収集データを 10 進 / 16 進で読む |
| `GetGateSyncDataAddressFromTo <開始> <終了>` | 番地を指定して読む(`Hex` 版は `GetGateSyncHexDataAddressFromTo`) |
| `GetGateSyncDataChannelFromToAddressFromTo <ch開始> <ch終了> <0\|1> <開始> <終了>` | チャンネル(0〜7)と番地を指定して読む(`Hex` 版は `GetGateSyncHexDataChannelFromToAddressFromTo`) |

収集データは複数行になるため、行の区切りをタブにして返します。

9 チャネル以上の 01F 型では、`GetGateSyncData` / `GetGateSyncHexData` と番地指定の読み出しは、全チャネル用の装置コマンド
(`GSDALX?` など)を使い、全チャネルとタイマを返します。チャネル指定の読み出しはチャネル 0〜7 だけです。

**ロック**: `GateSyncDataReset` の後は、装置が応答を返すまで(最大 60 秒)、そのコントローラへのコマンドは
`Er: <機種名> is locked.` になります。

#### 装置コマンドの直接送信

| コマンド | 内容 |
|---|---|
| `SendRawCommand <装置コマンド>` | 装置コマンドをそのまま送る(`RawEnable` が `true` のときだけ) |
| `devact <装置コマンド?>` | 問い合わせを送って応答を返す |
| `devsend <装置コマンド>` | 送るだけ |

装置コマンドは入力されたとおりに送ります。空白は含められません。`?` を含むコマンドは応答の最初の 1 行を返し、
含まないコマンドは送るだけで `Ok:` を返します。

> **注意**: `devact` と `devsend` は `RawEnable` の設定に関係なく使えます。

### 6.4 カウンタ

| コマンド | 内容 |
|---|---|
| `GetValue` | 値 |
| `IsOverflow` | `1`: オーバーフロー、`0`: 正常 |
| `CounterReset` | 0 にする |
| `GetCounterNumber` | 装置内のカウンタ番号 |

## 7. イベント

nctx は約 100ms ごとに装置の状態を確認し、変化を `System` へ送ります。

| 送信元 | イベント | 送るとき |
|---|---|---|
| コントローラ | `_ChangedIsBusy <0\|1>` | 計数の開始と停止 |
| カウンタ | `_ChangedValue <値>` | 値が変わったとき(下記) |
| カウンタ | `_ChangedIsOverflow <0\|1>` | オーバーフローの状態が変わったとき(下記) |
| コントローラ | `_DataArrived <文字列>` | 装置が要求していないデータを送ってきたとき |
| ノード | `_IsError <内容>` | 装置の応答が想定外のとき |

値とオーバーフローのイベントは、次の場合に送ります。

* `ChangedValue` が `true` で、計数が止まったときや、カウンタを 0 にした後
* `Flushdata` が 0 より大きく、計数中(指定した間隔ごと)
* `StopOverflow` が `true` で、計数中にオーバーフローの状態が変わったとき
* `flushdata` / `flushdatatome` を実行したとき(変化に関係なく全部)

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
| `unknown item` / `must be ...` / `bad ...` / `DeviceIpAddr is not set` | 設定ファイルの項目名と値 |
| `Start nodename with ...` / `Duplicate ...` / `Invalid number of ChName` | `Register` と `ChName` の指定 |
| `Failed to connect` | NPort の電源とネットワーク、`DeviceIpAddr` / `DevicePort` |
| `No reply from device (VER?).` | 装置の電源と NPort のシリアル設定 |
| `Could not connect Stars server` | `StarsServer` / `StarsPort`、キーファイル、`AllowHosts`、同じノード名の接続の有無 |
| `[stars] key file '...' not found` | キーファイルの名前と置き場所 |
| `Device connection closed: ...` | NPort との接続が切れた |
| `STARS connection closed.` | STARS サーバーとの接続が切れた |
| `Data Error. ...` | 装置の応答が想定外 |

### コマンドへの主なエラー応答

| 応答 | 原因 |
|---|---|
| `Er: Bad command or parameter` | コマンド名や引数の誤り、その機種では使えないコマンドや値 |
| `Er: Bad name.` / `Er: Bad number.` | カウンタ名や番号の指定の誤り |
| `Er: Bad parameter.` | ゲート同期の値が範囲外 |
| `Er: Busy.` | 計数中 |
| `Er: ... is locked.` | `GateSyncDataReset` の後の待ち時間 |
| `Er: No data.` | 収集データが読めない |
| `@... Er: <名前> is down.` | 存在しないノードあてのコマンド |

## 9. デバッグ表示

`--debug` を付けると、次の内容を標準出力に表示します。時刻は付きません。

| 表示 | 内容 |
|---|---|
| `STARS RCV: ...` | STARS から受信したメッセージ |
| `STARS SND: ...` | STARS へ送信したメッセージ |
| `WT: ...` | 装置へ送ったコマンド |
| `RD: ...` | 装置からの応答。時間内に応答が無いときは `<Timeout>` |
| `### ...` など | 起動時の情報 |

複数台の場合は、`WT:` と `RD:` の後に `[コントローラ名]` が付きます。
周期監視の通信も表示するため、出力は多くなります。

## 10. Perl 版からの移行

起動オプションは 3 章のとおりです。設定は `config.pl` ではなく `nctx.json` に書きます。

| Perl 版の設定 / オプション | この版 |
|---|---|
| ノード名の引数 | `<ノード名>` 引数(省略できません) |
| `$::Server` | `StarsServer` |
| `$::NPORT_HOST` / `$::NPORT_PORT` | `DeviceIpAddr` / `DevicePort` |
| カウンタ名の指定 | `ChName` |
| `NCT08Register` の呼び出し | `Register` |
| `-d` / `-h` | `--debug` / `--help` |
| `-rawenable` | `RawEnable` |
| `-flushdata <ms>` | `Flushdata` |
| `-stopoverflow` などのコメントアウトされていたオプション | `StopOverflow` / `OverflowValue` / `ChangedValue` / `ReadValueFormat` |

そのほかの違いは次のとおりです。

* コマンド名の大文字小文字を区別しません。`SetStopMode` と `SetGateSyncDataMode` のパラメータも、大文字小文字
  どちらでも指定できます。ノード名は区別します。
* `SetGateSyncDataMode` の `FUL` の省略形は `F` です(以前は誤って `u` も受け付けていました)。
* 周期処理は、STARS や装置からの入力が続いていても 100ms ごとに実行します。
* `IsOverflow 開始-終了` の範囲を数値で判定します(Perl 版は 16 チャンネル以上で誤動作しました)。
* `flushdata` で装置の応答が壊れていた場合はエラーにします。
* 装置の応答の待ち時間は、Perl 版が秒として渡していた値(20 秒 / 100 秒)をそのまま使います。
* 装置または STARS サーバーが切断されたら終了します。

## ライセンス

Apache License 2.0([LICENSE](LICENSE))。移植元の Perl 版の著作権表示は [NOTICE](NOTICE) にあります。
