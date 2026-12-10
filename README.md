# SPICA.NET

STARS のサーバー、クライアント、ライブラリ、ツールを .NET でまとめたソリューションです。
下の表は、ソリューション(`SPICA_dotnet.slnx`)のフォルダごとにプロジェクトを並べたものです。
マニュアルがあるプロジェクトは、プロジェクト名からリンクしています。

### SPICAについて

SPICA (STARS Protocol Interface for Client Applications)は、従来Perlで書かれていたSTARS のサーバー、クライアント、ライブラリ、ツール等を異なる環境で再構成しつつ、不具合の修正や機能の追加をしたものです。
移植元のPerl版STARSの情報は [STARS](https://stars.kek.jp/) を参照してください。

<img src="Logo/SPICA/SPICA_LOGO.png" alt="SPICA ロゴ" width="600">

## プロジェクト一覧

### Core(サーバーと基本クライアント)

| プロジェクト | 説明 |
|---|---|
| [kernel](kernel/README.md) | STARS サーバー。ノード間のメッセージを中継します。manager と syslogger の機能も内蔵しています |
| [manager](manager/README.md) | 他のノードからの指示で、クライアントプログラムを起動・停止するクライアント |
| [syslogger](syslogger/README.md) | サーバーから受信したメッセージを、日付ごとのテキストファイルに記録するクライアント |

### Client(装置を組み合わせて制御するクライアント)

| プロジェクト | 説明 |
|---|---|
| [axis_converter](axis_converter/README.md) | 軸のパルス値を mm などの工学値に変換して、別の軸として公開するクライアント |
| [mono](mono/README.md) | 回折格子分光器(モノクロメータ)を制御するクライアント。使う前にマニュアルの安全に関する注意を読んでください |

### Driver(装置ごとの常駐クライアント)

| プロジェクト | 説明 |
|---|---|
| [erxc](erxc/README.md) | ツジ電子のエンコーダカウンタ ER4C / ER2C シリーズ |
| [nctx](nctx/README.md) | ツジ電子のカウンタ NCT08 / CT08〜CT64 |
| [nd261](nd261/README.md) | HEIDENHAIN ND261 エンコーダ表示器 |
| [pm16c04](pm16c04/README.md) | ツジ電子のパルスモータコントローラ PM16C-04 / 04S / 04X |
| [pm16c16](pm16c16/README.md) | ツジ電子の 16 軸パルスモータコントローラ PM16C-16 / PM16C-16A |

### Emulator(装置なしで試すための仮想装置)

| プロジェクト | 説明 |
|---|---|
| [ctxx01f_sim](ctxx01f_sim/README.md) | 仮想のカウンタ・タイマ CT08-01F 〜 CT64-01F(nctx 用) |
| [er4c_sim](er4c_sim/README.md) | 仮想のエンコーダカウンタ ER4C-04A / ER2C-04A(erxc 用) |
| [nd261_sim](nd261_sim/README.md) | 仮想の HEIDENHAIN ND261 / ND281 エンコーダ表示器(nd261 用) |
| [pm16c04_sim](pm16c04_sim/README.md) | 仮想の PM16C-04 シリーズ(pm16c04 用) |
| [pm16c16_sim](pm16c16_sim/README.md) | 仮想の PM16C-16 / PM16C-16A(pm16c16 用) |

### Lib(ライブラリ)

| プロジェクト | 説明 |
|---|---|
| Lib_STARS | STARS サーバーとの通信、軸・カウンタのノードの操作、1 軸スキャン、NPort などを介した TCP 通信を行う共通ライブラリ |
| Lib_STARS_GUI | Lib_STARS を使う Windows Forms の部品。1 軸分の表示と移動・停止の操作パネル `AxisControlParts` |

### Tool(コマンドラインツール)

| プロジェクト | 説明 |
|---|---|
| [managercfg2json](managercfg2json/README.md) | Perl 版 manager の `manager.cfg` を `manager.json` に変換します |

### ToolGUI(Windows 用の設定・操作画面)

| プロジェクト | 説明 |
|---|---|
| erxc_config | erxc の各チャンネルの値を表示し、Offset / Factor / Average を書き換えます |
| managercntrl | manager が管理するプログラムの状態を表示し、起動・停止・再起動を指示します |
| mono_config | mono の回折格子の設定(`mono.json` の `gratings`)を書き換えます |

### Application(アプリケーション)

| プロジェクト | 説明 |
|---|---|
| [AxisControlApp](AxisControlApp/README.md) | 設定ファイル(`config.json`)に書いた軸を並べ、絶対移動・相対移動・停止を行う Windows アプリ |
| [SimpleScanApp](SimpleScanApp/README.md) | 軸とカウンタを操作し、1 軸スキャンのグラフ表示と CSV 保存を行う Windows アプリ |

### WebApplication(Web アプリケーション)

| プロジェクト | 説明 |
|---|---|
| [SimpleScanWebApp](SimpleScanWebApp/README.md) | SimpleScanApp の Web 版(Blazor Server)。複数の端末から閲覧でき、操作できるのは操作権を持つ 1 人だけ |

利用者の認証はありません。信頼できるネットワークの中だけで使ってください。
起動方法と操作はマニュアルを参照してください。

## ビルド

.NET 10 SDK が必要です。

```
dotnet build SPICA_dotnet.slnx
```

ToolGUI と Application のプロジェクトは Windows Forms アプリ(`net10.0-windows`)で、Windows 用です。Lib_STARS_GUI も Windows 用です。

## ライセンス

Apache License 2.0([LICENSE](LICENSE))です。移植元の著作権表示は [NOTICE](NOTICE) にあります。

プロジェクトのフォルダに `LICENSE` や `NOTICE` がある場合は、そのプロジェクトについてはそれを参照してください。
フォルダに `LICENSE` がないプロジェクトには、ルートの `LICENSE` を適用します。

`Logo` フォルダの STARS / SPICA のロゴは、このライセンスの対象外です。
利用条件は [Logo/README.md](Logo/README.md) を参照してください。
