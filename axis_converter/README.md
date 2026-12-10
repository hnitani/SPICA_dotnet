# axis_converter

軸ノード(pm16c16 などのパルス値)を、mm などの工学値の軸に変換して公開するクライアントです。

```
工学値 = (パルス値 - ZeroPositionPulse) × PulseParameter_mm
```

工学値からパルス値への変換は、四捨五入します。

## 起動

```
axis_converter [<設定名>] [--config <設定ファイル>] [--debug]
```

| 引数 | 内容 |
|---|---|
| `<設定名>` | `<設定名>.json` を使います |
| `--config <ファイル>` | 設定ファイル。省略時は `config.json` |
| `--debug` | 送受信したメッセージを表示します |

設定ファイルは、カレントフォルダ、実行ファイルのフォルダの順に探します。
引数なしで起動して `config.json` が無いときは、雛形を作成して終了するので、書き換えてから起動し直してください。

STARS サーバーとの接続が切れたときは、5 秒ごとに再接続を試みます。起動時に接続できないときは終了します。

## 設定

```json
{
  "StarsConfig": {
    "ServerAddress": "127.0.0.1",
    "ServerPort": 6057,
    "NodeName": "aconv",
    "KeyFilename": "",
    "KeyWordString": "stars",
    "UseKeyWord": true
  },
  "AxisConvertList": [
    {
      "NodeName": "pm16c16.ch0",
      "PulseParameter_mm": 0.002,
      "ZeroPositionPulse": 0,
      "AxisName": "x",
      "UseSoftLimit": false,
      "LimitMinimum": -10000,
      "LimitMaximum": 10000,
      "DecimalPlaces": 3
    }
  ],
  "TerminationCommand": "Terminate",
  "DecimalPlaces": 3
}
```

| キー | 内容 |
|---|---|
| `NodeName`(軸) | 変換元の軸ノード |
| `PulseParameter_mm` | 1 パルスあたりの工学値(0 は不可) |
| `ZeroPositionPulse` | 工学値が 0 になるパルス位置。`Preset` で書き換わります |
| `AxisName` | 公開する軸名。上の例では `aconv.x`。重複や、空白と `.` を含む名前は不可 |
| `UseSoftLimit` | `true` で、移動先を `LimitMinimum`〜`LimitMaximum` に制限する(工学値) |
| `DecimalPlaces`(軸) | この軸の小数点以下の桁数(0〜10)。省略すると全体の指定 |
| `DecimalPlaces`(全体) | 小数点以下の桁数の既定値 |

設定に誤りがあるときは、内容を表示して起動を中止します。

## コマンド

`aconv.x` のような軸宛て:

| コマンド | 内容 |
|---|---|
| `GetValue` | 現在値(工学値) |
| `SetValue <値>` / `SetValueREL <値>` | 絶対移動 / 相対移動 |
| `IsBusy` | 移動中なら `1` |
| `Stop` | 停止 |
| `Preset <値>` | 現在位置を指定の値(工学値)にする |
| `GetHighSpeed` / `GetMiddleSpeed` / `GetLowSpeed` | 速度の値 |
| `SetHighSpeed <値>` / `SetMiddleSpeed <値>` / `SetLowSpeed <値>` | 速度の値を設定する |
| `SpeedHigh` / `SpeedMiddle` / `SpeedLow` | 移動に使う速度を選ぶ |
| `GetSpeedSelected` | 選んでいる速度(`H` / `M` / `L`) |
| `hello` / `help` / `getversion` | 応答の確認 / コマンドの一覧 / 版数 |

速度は変換せず、変換元の値(pps など)のまま扱います。
移動や設定のコマンドは、変換元が受け付ければ `Ok:`、拒否や無応答なら `Er:` を返します。

### Preset

`Preset` は、現在位置が指定の値になるように `ZeroPositionPulse` を変えて、設定ファイルに保存します。
変換元のパルス値は書き換えないので、同じ軸を使うほかのクライアントには影響しません。
ソフトリミットは、同じ機械位置を指すように `LimitMinimum` と `LimitMaximum` を同じ量だけずらします。
移動中は実行できません。

### 変換元の値がないとき

変換元が接続していないなど、値を取得できていない間は、`GetValue`、`IsBusy`、`SetValueREL`、`Preset` が
`Er: Value is not available` を返します。変換元が接続すると読み直します(取得できるまで 5 秒ごとに問い合わせます)。

### aconv 宛て

| コマンド | 内容 |
|---|---|
| `GetAxisList` / `GetMotorList` | 軸名の一覧 |
| `flushdata` / `flushdatatome` | 全軸の現在値を、イベントの登録先 / 送信元へ送る |
| `IsBusy` | どれかの軸が移動中なら `1` |
| `hello` / `help` / `getversion` | 応答の確認 / コマンドの一覧 / 版数 |
| `Terminate` | 終了(`TerminationCommand` で変更可) |

値と Busy 状態が変わると、`_ChangedValue` と `_ChangedIsBusy` を送ります。

## AxisNode から使う

Lib_STARS の `AxisNode` で、`aconv.x` を通常の軸と同じように操作できます。
`AxisControlApp` では、`config.json` の `NodeName` に `aconv.x` を指定します。
