# pm16c04 マニュアル

pm16c04 は、ツジ電子のパルスモータコントローラ PM16C-04 / 04S / 04X を NPort(TCP) 経由で制御し、STARS のノードとして
公開する常駐クライアントです。Perl 版 pm16c04 の .NET への移植です。

16 個のモータはそれぞれ `<ノード名>.<モータ名>`(例: `pm16c04.th`)というノードになり、位置の読み出し、移動、
各種設定ができます。同時に動かせるのは、コントローラの 4 チャネル(A〜D)までです。状態が変わるとイベントを送ります。

起動時に装置の `VER?` の応答に `PM16C-04X` が含まれていれば、自動で 04X 用の動作になります。
この版では 04X だけで使えるコマンドがあります。

## 1. 必要なもの

* .NET 10(ビルドには SDK、実行だけならランタイム)
* 接続先の STARS サーバー(kernel)
* PM16C-04 / 04S / 04X と、TCP で接続できる NPort。装置が無いときは [仮想装置 pm16c04_sim](../Emulator/pm16c04_sim/README.md) で試せます
* 接続に使うノードのキーファイル(`<ノード名>.key`)

## 2. クイックスタート

1. ビルドします。

   ```
   dotnet build pm16c04 -c Release
   ```

2. 出力フォルダ(`pm16c04/bin/Release/net10.0/`)の `pm16c04.json` を確認します。少なくとも、使うノードの
   `DeviceIpAddr`、`DevicePort`、`StarsServer`、`ChName` を環境に合わせてください。
3. キーファイル `<ノード名>.key` が出力フォルダにあることを確認します(`pm16c04.key` はビルド時にコピーされます)。
4. ノード名を指定して実行します。

   ```
   cd pm16c04/bin/Release/net10.0
   dotnet pm16c04.dll pm16c04
   ```

   Windows では `pm16c04.exe pm16c04` でも起動できます。終了するには Ctrl+C を押します。
   起動には数秒かかります。

別のマシンに配置する場合は、発行してできたフォルダをコピーします(例: Linux x64 向け)。

```
dotnet publish pm16c04 -c Release -r linux-x64 -o publish/pm16c04
```

## 3. 起動オプション

```
pm16c04 <ノード名> [--config <設定ファイル>] [--debug]
```

| 引数 | 内容 |
|---|---|
| `<ノード名>` | STARS のノード名。設定ファイルの同じ名前の項目を使います。省略するとヘルプを表示します |
| `--config <ファイル>` | 設定ファイル。既定は `pm16c04.json` |
| `--debug` | 通信内容を表示します(9 章) |
| `--help` | ヘルプを表示する |
| `--version` | バージョンを表示する |

* 設定ファイルはカレントディレクトリを探し、無ければ実行ファイルのフォルダを探します。
* `--config` で指定したファイルがどちらにも無いときは、エラーで終了します。
* `--config` を指定せずに起動して `pm16c04.json` が無いときは、実行ファイルのフォルダに雛形を作成して終了します。
  雛形はビルドした時点のプロジェクトの `pm16c04.json` と同じ内容なので、IP アドレスなどを必ず確認してください。
* `--version` が表示するのはビルドのバージョンです。STARS の `getversion` コマンドの応答とは異なります。

## 4. サーバー側の準備

* **接続元の許可**: pm16c04 を動かすホストが、kernel の `kernel.json` の `AllowHosts` に含まれている必要があります。
* **キー**: kernel の鍵フォルダに `<ノード名>.key` が必要です。

pm16c04 側のキーファイルは、カレントディレクトリ、無ければ実行ファイルのフォルダから探します。
ファイル名は設定の `StarsKey` で変更できます。

同じノード名で接続できるのは 1 つだけです(サーバーが再接続を許可している場合を除く)。

## 5. 設定ファイル `pm16c04.json`

### 構成

トップレベルのキーがノード名です。1 つのファイルに複数のノードを書けます。

```json
{
  "pm16c04": {
    "StarsServer": "localhost",
    "DeviceIpAddr": "192.168.11.123",
    "DevicePort": 7777,
    "ChName": [ "th", "d1", "dth1", "al1", "l2", "d2", "dth2", "al2",
                "m1u", "m1d", "m1db", "m2u", "m2d", "m2ub", "m2db", "MotorF" ]
  }
}
```

`Common` というキーを置くと、全ノード共通の既定値になります。ノード側に同じ項目があれば、ノード側が使われます。

### 項目

| 項目 | 既定値 | 内容 |
|---|---|---|
| `DeviceIpAddr` | (必須) | NPort の IP アドレスまたはホスト名 |
| `DevicePort` | `7777` | NPort の TCP ポート |
| `ChName` | (必須) | モータ名の配列。16 個、重複不可。モータ番号 0 から順に対応します |
| `StarsServer` | `localhost` | STARS サーバーのホスト名または IP アドレス |
| `StarsPort` | `6057` | STARS サーバーの TCP ポート |
| `StarsKey` | `<ノード名>.key` | キーファイル |
| `RawEnable` | `false` | `true` で `SendRawCommand` を使えるようにする |
| `TestEnable` | `false` | `true` で開発用の `devact` / `devsend` を使えるようにする |

### 書き方の注意

* コメント(`//`、`/* */`)と末尾のカンマを書けます。
* 項目名の大文字小文字は区別しません。ノード名とモータ名は区別します。
* 知らない項目や不正な値があると、起動時にエラーになります。`"Comment"` という項目は無視します。
* 起動後にファイルを編集しても反映されません。再起動してください。
* ビルドすると、プロジェクトの `pm16c04/pm16c04.json` が出力フォルダへコピーされます。プロジェクト側を更新した後の
  ビルドでは、出力フォルダで編集した内容が上書きされます。

## 6. STARS コマンド

コマンド名は大文字小文字を区別しません(`help` の引数に指定するコマンド名も同じです)。ノード名とモータ名は区別します。
次のパラメータは大文字小文字どちらでも指定できます。

* チャネル `A`〜`D`
* 補間のチャネルセット `AB` / `CD`
* `SetAutoChangeSpeed` の `END`、`ADD` などのキーワード

`SendRawCommand` の装置コマンドは、入力されたとおりに装置へ送ります(前後の空白は除きます)。

応答は `@` に続けて受け取ったコマンドをそのまま返し、その後に結果が付きます。

```
term1>pm16c04.th GetValue
pm16c04.th>term1 @GetValue 1000
term1>pm16c04.th SetValue 2000
pm16c04.th>term1 @SetValue 2000 Ok:
```

失敗した場合は `Er:` とエラー内容を返します。移動のコマンドの `Ok:` は、コマンドを装置へ送ったことを示します。
移動の完了は `_ChangedIsBusy 0` イベントか `IsBusy` で確認してください。`Jog...` と `Scan...` の成功の応答は
`Ok:` ではなく `1` です。

`help` でコマンドの一覧を、`help <コマンド名>` で説明を表示できます。装置の機種(04 / 04X)に合った内容になります。

### 6.1 ノード `<ノード名>`

コントローラ全体と、チャネルに対するコマンドです。

| コマンド | 内容 / 応答 |
|---|---|
| `hello` / `help` | 挨拶 / コマンドの一覧 |
| `getversion` | pm16c04 のバージョン |
| `GetRomVersion` | 装置のファームウェアのバージョン |
| `GetMotorList` | モータ名の一覧 |
| `GetMotorName <番号>` / `GetMotorNumber <名前>` | モータ番号(0〜15)と名前の変換 |
| `GetFunction` | `1`: リモート、`0`: ローカル |
| `GetFunctionStatus` | リミットスイッチとリモート / ローカルの状態(ビットの和) |
| `Remote` / `Local` / `SetFunction <1\|0>` | リモート / ローカルを切り替える |
| `Select <チャネル> <番号>` | チャネルにモータを割り当てる |
| `GetSelected <チャネル>` | チャネルに割り当てられているモータ番号 |
| `GetValue <チャネル>` | 位置 |
| `SetValue <チャネル> <位置>` / `SetValueREL <チャネル> <移動量>` | 絶対位置 / 相対量で移動する |
| `IsBusy <チャネル>` / `GetCtlIsBusy` | チャネルが動作中か / 4 チャネルすべてが動作中か |
| `GetStatus <チャネル>` | チャネルのステータス |
| `SetHold <チャネル> <1\|0>` | ホールド ON / OFF |
| `JogCw` / `JogCcw` `<チャネル>` | ジョグ移動 |
| `ScanCw` / `ScanCcw` `<チャネル>` | 加速して CW / CCW へ連続移動 |
| `ScanCwConst` / `ScanCcwConst` `<チャネル>` | 一定速度で連続移動 |
| `ScanCwHome` / `ScanCcwHome` `<チャネル>` | 原点を探して移動 |
| `Stop [<チャネル>]` / `StopEmergency [<チャネル>]` | 減速停止 / 即停止。**チャネルを省略すると全部停止** |
| `Standby` / `SyncRun` | 複数軸の同時スタート。`Standby` → 移動コマンド → `SyncRun` |
| `SpeedLow` / `SpeedMiddle` / `SpeedHigh` | 速度の選択(04X では 16 モータすべて) |
| `GetSpeedList` / `GetAccRateList` | 設定できる速度 / 加速レートの一覧。04X の速度は 1〜5000000 の任意の値 |
| `flushdata` / `flushdatatome` | 現在の状態をイベントとして `System` / 送信元へ送る |
| `SendRawCommand <装置コマンド>` | 装置へコマンドを直接送る(`RawEnable` が必要) |

モータ向けのコマンド(次の節)は、`<コマンド> <モータ番号> [<値>]` の形でノード宛にも送れます。

```
pm16c04 SetValue 3 1000        (モータ 3 を 1000 へ)
pm16c04 Preset 3 0
pm16c04 Stop 3
```

**04X のみ**

| コマンド | 内容 |
|---|---|
| `GetChannelStatus` | 4 チャネルの状態をまとめて返す(`STS?` の応答) |
| `DrawLine` / `DrawLineREL` `[AB\|CD] <X> <Y> <終点X> <終点Y>` | 直線補間(絶対 / 相対)。`<X>` `<Y>` はモータ番号 |
| `DrawCircularCw` / `DrawCircularCcw` `[AB\|CD] <X> <Y> <終点X> <終点Y> <中心X> <中心Y>` | 中心を指定した円弧(`...REL` は相対) |
| `DrawArc` `[AB\|CD] <X> <Y> <終点X> <終点Y> <通過点X> <通過点Y>` | 通過点を指定した円弧(`DrawArcREL` は相対) |
| `DrawCircle` `[AB\|CD] <X> <Y> <点1X> <点1Y> <点2X> <点2Y>` | 通過する 2 点を指定した円(`DrawCircleREL` は相対) |

### 6.2 モータ `<ノード名>.<モータ名>`

モータにチャネルが割り当てられていないときは、移動の前に空いているチャネルを自動で割り当てます。

| コマンド | 内容 |
|---|---|
| `hello` / `help` / `getversion` / `GetMotorNumber` | 挨拶 / コマンドの一覧 / バージョン / モータ番号 |
| `GetValue` | 現在位置 |
| `IsBusy` | `1`: 動作中、`0`: 停止 |
| `GetSelected` | 割り当てられているチャネル `A`〜`D`、無ければ `N` |
| `SetValue <位置>` / `SetValueREL <移動量>` | 絶対位置 / 相対量で移動する |
| `Stop` / `StopEmergency` | 減速停止 / 即停止 |
| `JogCw` / `JogCcw`、`ScanCw` / `ScanCcw`、`ScanCwConst` / `ScanCcwConst`、`ScanCwHome` / `ScanCcwHome` | ジョグ、連続移動、原点を探して移動 |
| `Preset <位置>` | 現在位置の値を書き換える(移動しません) |

位置の範囲は、04 / 04S では -8388608〜8388607、04X では ±2147483647 です。
`SetCancelBacklash` を設定していると、`SetValue` / `SetValueREL` はバックラッシュ補正を自動で付けます。

**設定の読み書き**

| 読み出し | 書き込み | 指定できる値 |
|---|---|---|
| `GetHighSpeed` / `GetMiddleSpeed` / `GetLowSpeed` | `SetHighSpeed` / `SetMiddleSpeed` / `SetLowSpeed` | 04 は `GetSpeedList` の中の近い値になる。04X は 1〜5000000 |
| `GetAccRate` / `GetAccRateCode` | `SetAccRate` | `GetAccRateList` の中の近い値になる |
| `GetCancelBacklash` | `SetCancelBacklash` | -9999〜9999 |
| `GetJogPulse` | `SetJogPulse` | 1〜9999 |
| `GetDigitalCwLs` / `GetDigitalCcwLs` | `SetDigitalCwLs` / `SetDigitalCcwLs` | ソフトリミットの位置 |
| `GetLimits` | `SetLimits` | 04 はレジスタの値(数値)。04X は 0 と 1 の 8 文字 |
| `GetAccRateList` / `GetSpeedList` | (なし) | 一覧 |

**04X のみ**

| コマンド | 内容 |
|---|---|
| `SpeedLow` / `SpeedMiddle` / `SpeedHigh` / `GetSpeedSelected` | このモータの速度の選択と、その状態(`L` / `M` / `H`) |
| `SetSpeedCurrent <速度>` | 移動中の速度を変える |
| `GetMotorSetup` / `SetMotorSetup <ABCD>` | A: ドライブ有効、B: ホールド、C: 0 定速 / 1 台形 / 2 S 字、D: 0 Pulse-Pulse / 1 Pulse-Direction |
| `GetStopMode` / `SetStopMode <AB>` | A: リミットでの停止、B: 停止ボタンでの停止(0 減速 / 1 即停止) |
| `ScanHome` / `ReScanHome` | 原点を自動で探す / 前回の原点の近くへ移動してから探す |
| `GetHPMode` / `SetHPMode <0XYZ>` | X: 原点検出済み、Y: 検出方向、Z: 自動開始方向 |
| `GetHomePosition` / `SetHomePosition <位置>` | 原点位置 |
| `GetHPOffset` / `SetHPOffset <値>` | 再原点サーチのオフセット(0〜9999) |
| `GetTimingOutMode` / `SetTimingOutMode <0〜5>` | 0 無効、1 ゲート、2〜5 パルス出力(200ns / 10us / 100us / 1ms) |
| `GetTimingOutStart` / `GetTimingOutEnd` / `GetTimingOutInterval`(`Set...`) | タイミング出力の開始位置、終了位置、間隔 |
| `GetTimingOutReady` / `SetTimingOutReady <1\|0>` | タイミング出力の準備 / 解除(モータがチャネルに割り当てられていること) |
| `SetAutoChangeSpeed <番号> ...` / `GetAutoChangeSpeed <番号>` | 自動速度変更のデータ(`help SetAutoChangeSpeed` を参照) |
| `SetAutoChangeSpeedReady <1\|0>` / `GetAutoChangeSpeedReady` | 自動速度変更の準備 / 解除と、その状態 |

### 6.3 リモートとローカル

装置がローカル(操作パネルで操作中)のときは、移動と設定のコマンドは `Er: Offline.` になります。
動作中のモータやチャネルに対する移動や設定は `Er: Busy.` になります。

## 7. イベント

| 送信元 | イベント | 内容 |
|---|---|---|
| `<ノード名>` | `_ChangedFunction <1\|0>` | リモート / ローカル。起動時と変化したとき |
| `<ノード名>` | `_ChangedCtlIsBusy <1\|0>` | 4 チャネルすべてが動作中になった / 空きができた |
| `<ノード名>.<モータ名>` | `_ChangedIsBusy <1\|0>` | 動作開始 / 停止 |
| `<ノード名>.<モータ名>` | `_ChangedValue <位置>` | 位置の変化 |

イベントは `System` へ送ります(`flushdatatome` では、`_ChangedCtlIsBusy` 以外を送信元へ送ります)。

起動時、`flushdata`、リモートに切り替わったときは、16 モータすべての位置と動作状態を送ります。
動作中は約 100ms ごとに状態を確認して約 500ms ごとに位置を送り、停止中は約 2 秒ごとにリモート / ローカルを確認します。

## 8. 終了とエラー

装置または STARS サーバーとの接続が切れたとき、装置が応答しなくなったときは終了します。自動では再接続しないので、常駐させる場合は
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
| `ChName needs 16 names` / `unknown item` / `must be ...` / `bad ...` | 設定ファイルの項目名と値 |
| `Socket: failed to connect` | NPort の電源とネットワーク、`DeviceIpAddr` / `DevicePort` |
| `Could not connect Stars server` | `StarsServer` / `StarsPort`、キーファイル、`AllowHosts`、同じノード名の接続の有無 |
| `[stars] key file '...' not found` | キーファイルの名前と置き場所 |
| `Device connection closed.` | NPort との接続が切れた |
| `STARS connection closed.` | STARS サーバーとの接続が切れた |
| `Bad Internal ...` | 装置の状態の応答が想定外 |

### コマンドへの主なエラー応答

| 応答 | 原因 |
|---|---|
| `Er: Bad command or parameter` | コマンド名や引数の誤り。`RawEnable` / `TestEnable` が無いときの `SendRawCommand` / `devact` も同じ |
| `Er: Bad motor number.` / `Er: Bad channel.` | モータ番号やチャネルの指定の誤り |
| `Er: Data out of range.` / `Er: Data invalid.` | 値が範囲外 / 形式の誤り |
| `Er: Busy.` | 対象が動作中、または空きチャネルが無い |
| `Er: Offline.` | 装置がローカル |
| `Er: No reply.` | 装置がその問い合わせに応答しなかった |
| `Er: Device not responding.` / `Er: Device connection closed.` | 装置との接続が失われた |
| `Er: Already selected on other channle.` | そのモータは別のチャネルに割り当て済み |
| `Er: Could not select.` / `Er: Could not changed function.` | 装置が割り当て / 切り替えに応じない |
| `Ng: ...` | その機種や状態では使えない(04X の `GetSpeedList`、原点位置が無いときの `GetHomePosition` など) |
| `@... Er: <名前> is down.` | 存在しないモータやノードあてのコマンド |

pm16c04 はコマンドを 1 つずつ処理します。装置の応答は 2 秒まで待ちます。応答が無いときは、装置が生きているかを
問い合わせて確かめ、それにも 2 秒応答が無ければ終了コード `1` で終了します。

装置は設定や移動のコマンドに応答しないので、pm16c04 は送った後に装置が生きていることを確かめてから応答します。
確かめるのは装置の生死で、装置がそのコマンドを受け付けたかどうかは分かりません。

## 9. デバッグ表示

`--debug` を付けると、次の内容を標準出力に表示します。時刻は付きません。

| 表示 | 内容 |
|---|---|
| `STARS RCV: ...` | STARS から受信したメッセージ |
| `STARS SND: ...` | STARS へ送信したメッセージ |
| `WT: ...` | 装置へ送ったコマンド |
| `RD: ...` | 装置からの応答。時間内に応答が無いときは `<Timeout>` |

## 10. Perl 版からの移行

起動オプションは 3 章のとおりです。設定は `config.pl` ではなく `pm16c04.json` に書きます。

| Perl 版の設定 / オプション | この版 |
|---|---|
| ノード名の引数 | `<ノード名>` 引数(省略できません) |
| `$::Server` | `StarsServer` |
| `$::NPORT_HOST` / `$::NPORT_PORT` | `DeviceIpAddr` / `DevicePort` |
| `@::MotorName` | `ChName`(配列) |
| `-d` / `-h` | `--debug` / `--help` |
| `-rawenable` | `RawEnable` |
| `-test` | `TestEnable` |

そのほかの違いは次のとおりです。

* コマンド名の大文字小文字を区別しません。チャネルや `END` などのキーワードも、大文字小文字どちらでも指定できます。
* `SendRawCommand` は装置コマンドを大文字に変換せず、入力されたとおりに送ります。
* 位置の読み出しに失敗したときは最大 5 回やり直して諦めます(Perl 版は読めるまで繰り返していました)。
* 装置または STARS サーバーが切断されたら終了します。装置が応答しなくなったときも終了します。
* 数値の前の `-` は 1 つだけです。大きすぎるモータ番号はエラーにします。
* 2 軸補間に同じモータを 2 回指定するとエラーにします。
* 状態を読めないときは、停止やローカルへの切り替えとは扱いません。

次の点は Perl 版の動作をそのまま残しています。

* `Jog...` / `Scan...` の成功の応答は `1` です。
* `GetStatus <チャネル>` は、ステータスの値に動作中のモータ番号を OR した値を返します。
* 04 の速度一覧に `12550` があり、並びが単調ではありません(`21550` の誤記と思われます)。

## ライセンス

Apache License 2.0([LICENSE](LICENSE))。移植元の Perl 版の著作権表示は [NOTICE](NOTICE) にあります。
