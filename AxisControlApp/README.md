# AxisControlApp

設定ファイルに書いた STARS の軸を縦に並べて操作する Windows アプリです。
操作パネルは Lib_STARS_GUI の `AxisControlParts` です。

## 起動

```
AxisControlApp [<設定名>]
```

実行ファイルのフォルダの `<設定名>.json`(省略時は `config.json`)を読みます。
ファイルが無いときは雛形を作成して終了するので、書き換えてから起動し直してください。
同じ設定名では、同時に 1 つだけ起動できます。

## 設定

```json
{
  "FormTitle": "Common Axis Controller",
  "StarsConfig": {
    "ServerAddress": "127.0.0.1",
    "ServerPort": 6057,
    "NodeName": "term1",
    "KeyFilename": "",
    "KeyWordString": "stars",
    "UseKeyWord": true
  },
  "AxisConfig": [
    { "AxisName": "Stage Z", "NodeName": "pm16c16.ch0", "DecimalPlaces": 0, "UnitLabel": "pulse" },
    { "AxisName": "Slit X", "NodeName": "aconv.x", "DecimalPlaces": 3, "UnitLabel": "mm" }
  ],
  "ImagePath": ""
}
```

| キー | 内容 |
|---|---|
| `FormTitle` | ウィンドウの見出し |
| `StarsConfig` | STARS サーバーへの接続。`UseKeyWord` が `true` なら `KeyWordString`、`false` なら `KeyFilename` を使います |
| `AxisName` | パネルに表示する名前 |
| `NodeName` | 軸のノード名。mm などの工学値で扱うときは、[axis_converter](../axis_converter/README.md) の軸を指定します |
| `DecimalPlaces` | 小数点以下の桁数(0〜10)。pm16 の軸をそのまま使うときは `0` |
| `UnitLabel` | 単位の表示 |
| `ImagePath` | 左側に表示する画像。省略すると `<設定名>.bmp` / `.jpg` / `.png` があれば表示します。相対パスは実行ファイルのフォルダが基準です |

## 操作

| 操作 | 内容 |
|---|---|
| **ABS** | 左の入力欄の位置へ移動する |
| **CCW** / **CW** | 右の入力欄の量だけ、負 / 正の方向へ相対移動する |
| **STOP** | 停止する |
| **Hi** / **Mid** / **Lo** をクリック | 移動に使う速度を選ぶ |
| **Hi** / **Mid** / **Lo** をダブルクリック | その速度の値を設定する |
| 現在値の欄をダブルクリック | プリセット(軸を動かさず、現在位置の値を書き換える) |
| **Copy** | 全軸の現在値をクリップボードにコピーする |

移動中は、STOP 以外の操作ができません。
速度の選択に対応していない軸(PM16C-04 / 04S など)では、速度のボタンが無効になります。

## 状態とエラーの表示

エラーや接続の状態は、各パネルの上側に赤い文字で表示します。エラーの表示はクリックすると消えます。

| 表示 | 内容 |
|---|---|
| `Not connected to STARS` | STARS サーバーとの接続が切れています。3 秒ごとに再接続します |
| `<ノード> is disconnected` | 軸のクライアントが切断しました。再び接続すると使えるようになります |
| `No response from <ノード>` | 軸が応答しません。3 秒ごとに問い合わせ直します |

起動時に STARS サーバーへ接続できないときは終了します。
