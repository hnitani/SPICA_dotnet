# pm16c16 マニュアル

pm16c16 は、ツジ電子の 16 軸パルスモータコントローラ PM16C-16 / PM16C-16A を TCP 経由で制御し、STARS のノードとして公開する
常駐クライアントです。Python 版 pm16c16 (`pypmc.py`) の .NET への移植です。

コントローラの各チャンネル(モータ軸)は `<ノード名>.<チャンネル名>`(例: `pm16c16.att`)というノードになり、
位置の読み出し、移動、各種設定ができます。状態が変わるとイベントを送ります。

## 1. 必要なもの

* .NET 10(ビルドには SDK、実行だけならランタイム)
* 接続先の STARS サーバー(kernel)
* TCP で接続できる PM16C-16 または PM16C-16A。装置が無いときは [仮想装置 pm16c16_sim](../Emulator/pm16c16_sim/README.md) で試せます
* 接続に使うノードのキーファイル(`<ノード名>.key`)

## 2. クイックスタート

1. ビルドします。

   ```
   dotnet build pm16c16 -c Release
   ```

2. 出力フォルダ(`pm16c16/bin/Release/net10.0/`)の `pm16c16.json` を確認します。少なくとも `DeviceIpAddr`、
   `DevicePort`、`StarsServer` を環境に合わせてください。
3. キーファイル `<ノード名>.key` が出力フォルダにあることを確認します(`pm16c16.key` はビルド時にコピーされます)。
4. ノード名を指定して実行します。

   ```
   cd pm16c16/bin/Release/net10.0
   dotnet pm16c16.dll pm16c16
   ```

   Windows では `pm16c16.exe pm16c16` でも起動できます。終了するには Ctrl+C を押します。

別のマシンに配置する場合は、発行してできたフォルダをコピーします(例: Linux x64 向け)。

```
dotnet publish pm16c16 -c Release -r linux-x64 -o publish/pm16c16
```

## 3. 起動オプション

```
pm16c16 <ノード名> [--config <設定ファイル>] [--debug]
```

| 引数 | 内容 |
|---|---|
| `<ノード名>` | STARS のノード名。設定ファイルの同じ名前の項目を使います。省略するとヘルプを表示します |
| `--config <ファイル>` | 設定ファイル。既定は `pm16c16.json` |
| `--debug` | 通信内容を表示します(9 章) |
| `--help` | ヘルプを表示する |
| `--version` | バージョンを表示する |

* 設定ファイルはカレントディレクトリを探し、無ければ実行ファイルのフォルダを探します。
* `--config` で指定したファイルがどちらにも無いときは、エラーで終了します。
* `--config` を指定せずに起動して `pm16c16.json` が無いときは、実行ファイルのフォルダに雛形を作成して終了します。
  雛形はビルドした時点のプロジェクトの `pm16c16.json` と同じ内容なので、IP アドレスなどを必ず確認してください。
* `--version` が表示するのはビルドのバージョンです。STARS の `getversion` コマンドの応答とは異なります。

## 4. サーバー側の準備

* **接続元の許可**: pm16c16 を動かすホストが、kernel の `kernel.json` の `AllowHosts` に含まれている必要があります。
* **キー**: kernel の鍵フォルダに `<ノード名>.key` が必要です。

pm16c16 側のキーファイルは、カレントディレクトリ、無ければ実行ファイルのフォルダから探します。
ファイル名は設定の `StarsKey` で変更できます。

同じノード名で接続できるのは 1 つだけです(サーバーが再接続を許可している場合を除く)。

## 5. 設定ファイル `pm16c16.json`

### 構成

トップレベルのキーがノード名です。1 つのファイルに複数のノードを書けます。

```json
{
  "pm16c16": {
    "StarsServer": "localhost",
    "DeviceIpAddr": "192.168.1.55",
    "DevicePort": 7777,
    "ChName": [ "att", "s1l", "s1r", "s1t" ],
    "LimitStatusChannelList": [ "att", "s1l" ]
  }
}
```

`Common` というキーを置くと、全ノード共通の既定値になります。ノード側に同じ項目があれば、ノード側が使われます。

### 項目

| 項目 | 既定値 | 内容 |
|---|---|---|
| `DeviceIpAddr` | (必須) | コントローラの IP アドレスまたはホスト名 |
| `DevicePort` | `7777` | コントローラの TCP ポート |
| `StarsServer` | `localhost` | STARS サーバーのホスト名または IP アドレス |
| `StarsPort` | `6057` | STARS サーバーの TCP ポート |
| `StarsKey` | `<ノード名>.key` | キーファイル |
| `ChName` | `ch0`〜`ch15` | チャンネル名の配列。チャンネル番号 0 から順に対応します。足りない分は `ch<番号>`、17 個目以降は無視します |
| `LimitStatusChannelList` | (なし) | `_ChangedLimitStatus` イベントを送るチャンネル。名前か番号の配列、全部なら `"*"` |
| `PM16C04Compatible` | `false` | `true` で PM16C-04 互換の動作(下記) |
| `RawEnable` | `false` | `true` で `SendRawCommand` を使えるようにする |
| `AllReplyEnable` | `false` | `true` で、`SendRawCommand` の問い合わせ以外のコマンドの応答にも装置の返事を付ける |

`PM16C04Compatible` を `true` にすると、次のようになります。

* 起動時と `flushdata` で `_ChangedCtlIsBusy 0` を送ります。
* 原点位置が無いとき、`GetHomePosition` は `-` ではなく `Er: NO H.P` を返します。

### 書き方の注意

* コメント(`//`、`/* */`)と末尾のカンマを書けます。
* 項目名の大文字小文字は区別しません。ノード名とチャンネル名は区別します。
* チャンネル名は重複できません。`_Alert` は使えません。数字だけの名前はチャンネル番号と紛らわしいので避けてください。
* 知らない項目や不正な値があると、起動時にエラーになります。`"Comment"` という項目は無視します。
* `LimitStatusChannelList` に存在しないチャンネルがあると、警告を表示して無視します。
* 起動後にファイルを編集しても反映されません。再起動してください。
* ビルドすると、プロジェクトの `pm16c16/pm16c16.json` が出力フォルダへコピーされます。プロジェクト側を更新した後の
  ビルドでは、出力フォルダで編集した内容が上書きされます。

## 6. STARS コマンド

コマンド名は大文字小文字を区別しません(`help` の引数に指定するコマンド名も同じです)。
ノード名、チャンネル名、パラメータに指定するチャンネル名は区別します。次のパラメータは大文字小文字どちらでも指定できます。

* `ON` / `OFF` / `EN` / `DS`(`SetHold` など)
* `Select` の `A`〜`D` と、チャンネルを指定する 16進の文字
* `SetFunction` の `REM` / `LOC`
* `SetAutoChangeSpeed` の `END`、`ADD` などのキーワード

`SendRawCommand` の装置コマンドは、入力されたとおりに装置へ送ります(前後の空白は除きます)。
応答は `@` に続けて受け取ったコマンドをそのまま返し、その後に結果が付きます。

```
term1>pm16c16.att GetValue
pm16c16.att>term1 @GetValue 1000
term1>pm16c16.att SetValue 2000
pm16c16.att>term1 @SetValue 2000 Ok:
```

失敗した場合は `Er:` とエラー内容を返します。移動や設定のコマンドの `Ok:` は、コマンドを受け付けたことを示します。
移動の完了は `_ChangedIsBusy 0` イベントか `IsBusy` で確認してください。

### 6.1 ノード `<ノード名>`

| コマンド | 内容 / 応答 |
|---|---|
| `hello` | `Nice to meet you.` |
| `help` | コマンドの一覧 |
| `help <名前>` | そのコマンドの説明。完全一致が無ければ、その文字列で始まるコマンドの一覧 |
| `getversion` / `getversionno` | プログラムのバージョン |
| `GetMotorList` / `listnodes` | チャンネル名の一覧(空白区切り) |
| `GetChannelList` | チャンネル名の一覧(カンマ区切り) |
| `GetMotorName <番号>` / `GetMotorNumber <名前>` | チャンネル番号と名前の変換 |
| `GetFirmwareVersion` / `GetRomVersion` / `GetHardwareVersion` | 装置のバージョン |
| `GetFunction` | `1`: リモート、`0`: ローカル |
| `Remote` / `Local` / `SetFunction <1\|0>` | リモート / ローカルを切り替える |
| `GetValue` / `IsBusy` / `GetLimitStatus` / `GetHoldStatus` | 全チャンネルの値(カンマ区切り) |
| `GetCtlIsBusy` | 常に `0`(PM16C-04 系との互換用) |
| `Stop` / `StopEmergency` | 全チャンネルを減速停止 / 即停止 |
| `Standby` / `SyncRun` / `IsStandby` | 複数軸の同時スタート。`Standby` → 移動コマンド → `SyncRun` |
| `GetDispChannel` / `SetDispChannel <4文字>` | 操作パネルの A〜D に表示するチャンネル |
| `GetTimingOutChannel` / `SetTimingOutChannel <4文字>` | タイミング出力 TP0〜TP3 に割り当てるチャンネル |
| `GetTimingOutChannelFixEnable` / `SetTimingOutChannelFixEnable <1\|0>` | タイミング出力の割り当てを表示と独立させる(PM16C-16 はファームウェア 1.01 以上。PM16C-16A はすべての版) |
| `Select <A\|B\|C\|D> <番号>` / `Select <4文字>` | タイミング出力のチャンネル割り当て |
| `GetAccRateList` | 設定できる加速レートの一覧(コード順) |
| `GetLANSRQFlag` / `ResetLANSRQFlag` | LAN SRQ フラグの読み出し / リセット |
| `GetChannelStatus` | 装置の `STS?` の応答をそのまま返す |
| `GetAllReplyEnable` / `SetAllReplyEnable <1\|0>` | `GetAllReplyEnable` は常に `1`。`Set` は `SendRawCommand` の応答の形だけを変えます |
| `flushdata` / `flushdatatome` | 現在の状態をイベントとして `System` / 送信元へ送る |
| `SendRawCommand <装置コマンド>` | 装置へコマンドを入力されたとおりに送る(`RawEnable` が必要)。ただし `ALL_REP DS` は装置へ送りません |
| `terminate` | プログラムを終了する |

4 文字の指定は、1 文字ずつがチャンネル番号(16進 `0`〜`F`)で、`-` は自動で割り当てます(例: `01--`)。

### 6.2 チャンネル `<ノード名>.<チャンネル名>`

`hello`、`help`、`getversion`、`GetMotorNumber`、`GetAccRateList` のほか、次のコマンドが使えます。

**状態の読み出し**

| コマンド | 応答 |
|---|---|
| `GetValue` | 現在位置(パルス) |
| `IsBusy` | `1`: 動作中、`0`: 停止 |
| `GetLimitStatus` | リミットスイッチの状態。ビットの和(1: CW、2: CCW、4: HP) |
| `GetHoldStatus` / `GetHold` | `1`: ホールド ON、`0`: OFF(状態 / 設定値) |
| `GetSelected` | 割り当て先 `A`〜`D`、割り当てが無ければ `N` |

**移動と停止**

| コマンド | 内容 |
|---|---|
| `SetValue <位置>` / `SetValueREL <移動量>` | 絶対位置 / 相対量で移動する |
| `Stop` / `StopEmergency` | 減速停止 / 即停止 |
| `JogCw` / `JogCcw` | ジョグ移動 |
| `ScanCw` / `ScanCcw` | 加速して CW / CCW へ連続移動 |
| `ScanCwConst` / `ScanCcwConst` | 一定速度で連続移動 |
| `ScanCwHome` / `ScanCcwHome` | 原点スイッチで停止するまで移動 |
| `ScanHome` | 原点を自動で探す |
| `ReScanHome` | 見つかっている原点へ移動する。原点が無ければ `Er: NO H.P` |
| `Preset <位置>` | 現在位置の値を書き換える(移動しません) |
| `Select <A\|B\|C\|D>` | このチャンネルをタイミング出力に割り当てる |

`SetCancelBacklash` を設定していると、`SetValue` / `SetValueREL` はバックラッシュ補正を自動で付けます。

**設定の読み書き**

| 読み出し | 書き込み | 指定できる値 |
|---|---|---|
| `GetSpeedSelected` | `SpeedLow` / `SpeedMiddle` / `SpeedHigh` | 使う速度(`L` / `M` / `H`)を選ぶ |
| `GetLowSpeed` / `GetMiddleSpeed` / `GetHighSpeed` | `SetLowSpeed` / `SetMiddleSpeed` / `SetHighSpeed` | 1〜5000000 |
| (なし) | `SetSpeedCurrent <速度>` | 移動中の速度を変える。停止中は何もせず `Ok:` |
| `GetAccRate` | `SetAccRate <値>` | 加速レート(ms/1000pps)。`GetAccRateList` の中の近い値になります |
| `GetAccRateCode` | `SetAccRateCode <コード>` | 0〜115 |
| `GetCancelBacklash` | `SetCancelBacklash <値>` | -9999〜9999 |
| `GetJogPulse` | `SetJogPulse <値>` | 1〜9999 |
| `GetHold` | `SetHold <1\|0>` | `ON` / `OFF` でも指定できます |
| `GetDigitalCwLs` / `GetDigitalCcwLs` | `SetDigitalCwLs` / `SetDigitalCcwLs` | ±2147483647 |
| `GetHomePosition` | `SetHomePosition <位置>` | ±2147483647。原点位置が無いときの読み出しは `-`。`-` を書き込むと何もしません |
| `GetHPOffset` | `SetHPOffset <値>` | 再原点サーチのオフセット |
| `GetMotorSetup` | `SetMotorSetup <ABCD>` | A: ドライブ有効(0/1)、B: ホールド(0/1)、C: 0 定速 / 1 台形 / 2 S 字、D: 0 Pulse-Pulse / 1 Pulse-Direction |
| `GetLimits` | `SetLimits <8文字>` | `DYYY0yyy`。D: デジタルリミット有効、YYY: HP/CCW/CW のスイッチ有効、yyy: 同じ順で 1 = N.C.、0 = N.O. |
| `GetHPMode` | `SetHPMode <0XYZ>` | X: 原点検出済み、Y: 検出方向(0 CW / 1 CCW)、Z: 自動開始方向 |
| `GetStopMode` | `SetStopMode <AB>` | A: リミットでの停止、B: 停止ボタンでの停止(0 減速 / 1 即停止) |

**タイミング出力**

| 読み出し | 書き込み | 指定できる値 |
|---|---|---|
| `GetTimingOutMode` | `SetTimingOutMode <値>` | 0 無効、1 ゲート、2〜5 パルス出力(200ns / 10us / 100us / 1ms) |
| `GetTimingOutStart` / `GetTimingOutEnd` | `SetTimingOutStart` / `SetTimingOutEnd` | 開始 / 終了位置 |
| `GetTimingOutInterval` | `SetTimingOutInterval <値>` | 1 以上 |
| `GetTimingOutReady` | `SetTimingOutReady <1\|0>` | 準備 / 解除 |

**自動速度変更**

| コマンド | 内容 |
|---|---|
| `SetAutoChangeSpeed <番号> END` | データの終わりを設定する |
| `SetAutoChangeSpeed <番号> <条件> <条件値> <動作>` | 動作は `NOP`(何もしない)/ `FST`(即停止)/ `SLW`(減速停止) |
| `SetAutoChangeSpeed <番号> <条件> <条件値> <動作> <動作値>` | 動作は `SPD`(速度)/ `RTE`(加速レートコード) |
| `GetAutoChangeSpeed <番号>` | 設定内容 |
| `SetAutoChangeSpeedReady <1\|0>` / `GetAutoChangeSpeedReady` | 準備 / 解除と、その状態 |

番号は 0〜127 です。条件は `ADD`(開始点からの相対位置)、`TIM`(前の点からの時間 ms、0〜65535)、
`ACC` / `DEC`(加速中 / 減速中の速度)です。

### 6.3 ノード宛に複数のチャンネルを指定する

読み出し(`GetValue`、`IsBusy`、`GetLimitStatus`)は、チャンネル名か番号をカンマで並べて指定できます。

```
term1>pm16c16 GetValue att,s1l
pm16c16>term1 @GetValue att,s1l 1000,200
```

チャンネル向けのコマンドは、ノード宛にチャンネルを指定して送ることもできます。

| 送るコマンド | 内容 |
|---|---|
| `SetValue att 1000` | 1 チャンネル |
| `SetValue att,s1l 1000,200` | 複数チャンネルと、それぞれの値 |
| `Stop att` | 1 チャンネルを停止 |

値を取るコマンドは、16 個の値をカンマで並べるとチャンネル番号順の指定になります。`-` のチャンネルは対象外です。

値の指定に 1 つでも誤りがあると、どのチャンネルも実行せずにエラーを返します。

移動コマンド(`JogCw`、`ScanCw`、`ScanHome`、`ReScanHome` など)は、チャンネルを指定せずにノード宛に送ると
エラーになります。

> **注意**: 移動しない引数の無いコマンド(`SpeedLow` / `SpeedMiddle` / `SpeedHigh` など)を、チャンネルを指定せずに
> ノード宛に送ると、16 チャンネルすべてに実行します。

### 6.4 リモートとローカル

装置がローカル(操作パネルで操作中)のときは、移動と設定のコマンドは `Er: Local.` になります。
読み出し、`Stop`、`StopEmergency`、`Remote` / `Local` / `SetFunction` は使えます。

動作中のチャンネルに対する移動や設定は `Er: Busy.` になります。

## 7. イベント

イベントは `System` へ送ります(`flushdatatome` の場合は送信元へ送ります)。

| 送信元 | イベント | 内容 |
|---|---|---|
| `<ノード名>` | `_ChangedFunction <1\|0>` | リモート / ローカル。起動時と変化したとき |
| `<ノード名>.<チャンネル名>` | `_ChangedIsBusy <1\|0>` | 動作開始 / 停止 |
| `<ノード名>.<チャンネル名>` | `_ChangedValue <位置>` | 位置の変化 |
| `<ノード名>.<チャンネル名>` | `_ChangedLimitStatus <値>` | リミットの状態。`LimitStatusChannelList` のチャンネルのみ |
| `<ノード名>` | `_ChangedCtlIsBusy 0` | `PM16C04Compatible` のとき |
| `<ノード名>._Alert` | `_Msg <内容>` | 読み出しの失敗などの通知(`--debug` のときだけ) |
| `<ノード名>._Alert` | `_alive` | 30 分間コマンドの応答を送っていないとき |

起動時には全チャンネルの状態を送ります。状態の確認間隔は、リモートでは動作の有無が約 0.1 秒、位置が約 0.5 秒、
ローカルではその 2 倍です。

`--debug` のときは、装置から停止通知などを受けるたびに、`<ノード名>` から `System` へ
`_Msg Device_detected ...` というメッセージも送ります。

## 8. 終了とエラー

装置または STARS サーバーとの接続が切れたとき、装置が応答しなくなったときは終了します。自動では再接続しないので、常駐させる場合は
サービス管理の仕組みや manager で再起動してください。

| 終了コード | 状況 |
|---|---|
| `0` | Ctrl+C や `terminate` で終了した。雛形を作成した。ヘルプやバージョンを表示した |
| `1` | 起動オプションや設定の誤り、装置や STARS サーバーに接続できない、装置や STARS サーバーとの接続が切れた、装置が応答しない |

### 起動時と実行中の表示

| 表示 | 確認すること |
|---|---|
| `Could not open configuration file` | `--config` の指定 |
| `Bad node name.` | ノード名が設定ファイルにあるか(大文字小文字も一致させる) |
| `unknown item` / `must be ...` / `bad ...` | 設定ファイルの項目名と値 |
| `Connect error ... [Timeout]` / `Connect error2 ... [SocketException]` | 装置の電源とネットワーク、`DeviceIpAddr` / `DevicePort` |
| `Connect error to ... (Could not connect Stars server)` | `StarsServer` / `StarsPort`、キーファイル、`AllowHosts`、同じノード名の接続の有無 |
| `[stars] key file '...' not found` | キーファイルの名前と置き場所 |
| `Er: Unexpected version reply.` | 接続先が PM16C-16 / PM16C-16A か |
| `Device connection closed.` / `Device disconnected.` | 装置との接続が切れた |
| `Device not responding.` | 接続はあるが装置が応答しない。装置の電源とネットワーク |
| `STARS connection closed.` | STARS サーバーとの接続が切れた |

### コマンドへの主なエラー応答

| 応答 | 原因 |
|---|---|
| `Er: Bad command or parameters.` | コマンド名や引数の誤り |
| `Er: Bad parameters. ...` | 引数の形式や範囲の誤り |
| `Er: Out of range.` | 移動先が範囲(±2147483647)を超える |
| `Er: Bad node. '...'` | 存在しないチャンネルやノード宛 |
| `Er: Busy.` | 対象が動作中 |
| `Er: Local.` | 装置がローカル |
| `Er: NO H.P` | 原点位置が無い |
| `Er: Command execution error.` | 装置がコマンドを拒否した |
| `Er: Invalid command.` / `Er: Invalid parameter.` | 装置がコマンドや値を解釈できない |
| `Er: Unexpected reply ...` | 装置の応答が想定外 |
| `Er: No reply.` | 装置がそのコマンドに応答しなかった |
| `Er: Device not responding.` / `Er: Disconnected` | 装置との接続が失われた |
| `Er: Set RawEnable to true in the config file.` | `RawEnable` を指定せずに `SendRawCommand` を使った |

pm16c16 はコマンドを 1 つずつ処理します。装置の応答が無いと(読み出しは 2 秒、移動や設定は 1 秒)、装置が
生きているかを問い合わせて確かめます。その問い合わせにも 2 秒応答が無ければ、装置との接続を閉じて終了します。

移動や設定のコマンドの成否は、装置の全応答モードが有効なときに分かります。全応答モードが無効のとき(ローカルでは
有効にできないことがあります)は、装置が生きていれば `Ok:` を返します。

## 9. デバッグ表示

`--debug` を付けると、起動時の設定内容と次の内容を標準出力に表示します。時刻は付きません。
状態を定期的に読むため、出力は多くなります。

| 表示 | 内容 |
|---|---|
| `STARS RCV: ...` | STARS から受信したメッセージ |
| `STARS SND: ...` | STARS へ送信したメッセージ |
| `WT: ...` | 装置へ送ったコマンド |
| `RD: ...` | 装置からの応答 |

ログファイルを出力する機能はありません。残したい場合は、標準出力と標準エラー出力をファイルへ保存してください。

## 10. Python 版からの移行

起動オプションは 3 章のとおりです。設定は `config.cfg` ではなく `pm16c16.json` に書きます。

| Python 版の設定 / オプション | この版 |
|---|---|
| `StarsNodeName` / `--nodename` | `<ノード名>` 引数 |
| `StarsServerHost` / `--serverhost` | `StarsServer` |
| `StarsServerPort` / `--serverport` | `StarsPort` |
| `DeviceHost` / `--devicehost` | `DeviceIpAddr` |
| `DevicePort` / `--deviceport` | `DevicePort` |
| `ChannelNameList` / `--channelnamelist` | `ChName`(配列) |
| `LimitStatusChannelList` / `--limitstatuschannellist` | `LimitStatusChannelList` |
| `PM16C04Compatible` / `--pm16c04compatible` | `PM16C04Compatible` |
| `RawEnable` / `--rawenable` | `RawEnable` |
| `AllReplyEnable` / `--allreplyenable` | `AllReplyEnable` |
| `Debug` / `-d` | `--debug` |
| ログ関連の設定とオプション | 廃止 |

そのほかの違いは次のとおりです。

* コマンド名の大文字小文字を区別しません。
* `SendRawCommand` は装置コマンドを大文字に変換せず、入力されたとおりに送ります。
* ログ操作のコマンド(`SetLogEnable`、`IsLogEnabled`、`SetLogDir`、`GetLogDir`、`SetLogLevel`、`GetLogLevel`、
  `SetDebugEnable`、`IsDebugEnabled`、`SetDebugLevel`、`GetDebugLevel`、`GetCurrentLogFileName`)はありません。
* 状態の変化で送るリミット状態のイベント名を、`_ChangeLimitStatus` から `_ChangedLimitStatus` に直しました。
* `GetMotorNumber <名前>` が、2 文字以上の名前でも使えます。
* `GetMotorName` や `Select` に数値でない引数を指定すると、エラー応答を返します。
* 移動コマンドを、チャンネルを指定せずにノード宛に送るとエラーになります(Python 版は全チャンネルを動かします)。
* 16 個の値を並べる指定で 1 つでも値が誤っていると、どのチャンネルも実行しません。
* 装置が応答しなくなると終了します。装置との接続が失われて終了するときの終了コードは `1` です。
* `_Msg` は `--debug` のときだけ送ります。

## ライセンス

Apache License 2.0([LICENSE](LICENSE))。移植元の Python 版の著作権表示は [NOTICE](NOTICE) にあります。
