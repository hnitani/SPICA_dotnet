# managercfg2json

Perl 版 manager の設定ファイル `manager.cfg` を、.NET 版 [manager](../manager/README.md) の `manager.json` に変換します。

## 使い方

```
managercfg2json [input [output]]
```

| 引数 | 既定値 | 内容 |
|---|---|---|
| `input` | `manager.cfg` | 変換するファイル |
| `output` | `manager.json` | 書き出すファイル |
| `--help` | | ヘルプを表示する |

相対パスと既定値は、カレントフォルダが基準です。

```
managercfg2json
managercfg2json bl11.cfg bl11.json
```

書き出し先があるときは、上書きしてよいか確認します。`y` か `yes` 以外は、何も書かずに終了します。

終了コードは、成功が `0`、エラーと中止が `1` です。

## 変換の内容

* `yes` / `no` は `true` / `false`、`MasterNode` と `AutoRun` は配列、`Dev:x...` は `Devices` の `x` になります。
* 指定の無い項目は書き出さず、manager の既定値を使います。
* 全体の `AutoRestart` は書き出しません(.NET 版では廃止)。プログラムごとの指定はそのまま引き継ぎます。
  Perl 版では再起動されなかったプログラムが再起動されるようになる場合は、`Warning:` で名前を表示します。
* .NET 版で追加した `Retry`(`false`)と `StopTimeout`(`3000`)を書き出します。
* `manager.cfg` のコメントは引き継ぎません。
* 値は最初の `=` より後ろ全体です。

知らないキー、重複した定義、未定義の名前を指す `AutoRun`、シェルの記号を含むコマンドなどは、
`Warning:` として表示します。内容を確認してください。
