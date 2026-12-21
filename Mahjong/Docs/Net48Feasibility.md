# .NET Framework 4.8 移植検証

## 試用版の配布

[試用版ZIP](../Packages/Mahjong-Net48-Preview.zip) は初回検証後に作成した。書き込み可能な新しいフォルダーに全ファイルを展開し、`Mahjong.Gui.exe` を起動する。初回に Config、Players、Results を作成する。付属AIには同梱の `Mahjong.BasicAI.exe` を使用する。GUIのEXEをAIとして起動する方式では標準入出力の通信に失敗した。

下記の開発環境で `Mahjong` から `.\Packaging\Net48\Probe.ps1 -Package` を実行すると、画面出力用の検証コードを除いてビルドし、説明書とライセンスを同梱する。作成したZIPを日本語と空白を含むパスへ展開し、GUIの初期設定処理、生成された設定によるホストと付属AI 4体の半荘、牌譜再生が成功した場合に `Packages/Mahjong-Net48-Preview.zip` を更新する。Gitで管理する配布物はこのZIPのみ。試用版の操作範囲は同梱の Readme.txt を参照。

## 第2段階　共通ソースと外部AI通信

通常のビルドは .NET 10 を使用する。`MahjongNet48=true` を指定すると [共通ビルド設定](../Directory.Build.props) が4.8用の参照と互換処理を有効にする。Core、Protocol、BasicAI、Host、Gui のソースは両版で共有する。ビルド時の文字列置換は廃止した。

### 外部AIの使い方

1. [スクリプトAIの説明](ScriptAI.md)に従って実行環境とAIを用意する。サンプルを使う場合は各言語のフォルダーごとコピーする。
2. 対象席を「外部モジュール」にし、EXE または .py、.js、.mjs、.cjs を選ぶ。スクリプトの実行環境は自動検出できる。席ごとの指定があればそちらを優先する。
3. 引数は1行に1個ずつ入力する。空白を含むパスにも外側の引用符は付けない。サンプルは引数を省略すると展開先の Config/basic.json を使う。
4. 「本番」をオフにし、「全席テスト」で応答を確認する。テストモードでは障害時に対局を中断する。本番モードでは代打と罰点の処理に移る。

標準入出力は UTF-8 の JSON Lines、接続テストの診断には標準エラー末尾の500文字を使用する。4.8版は各席のプロセスを起動直後、最初のメッセージを送る前に Windows ジョブオブジェクトへ登録する。通信の時間切れや接続テスト中止時はジョブを閉じ、登録後に生成された子孫も終了させる。登録前に生成されたプロセスは対象外。外部AIは利用者の権限で実行されるため、信頼できるものだけを選ぶ。

### 第2段階の確認結果

| 項目 | 結果 |
| --- | --- |
| 4.8版ホストの異常時テスト | 起動失敗、不正応答、入出力停止、代打と罰点など47ケース合格 |
| Pythonでの引数と診断 | 日本語、空白、空文字、タブ、引用符、末尾のバックスラッシュを照合 |
| タイムアウトと中止 | どちらもPythonが起動した子プロセスの終了を確認 |
| Pythonのみ、JavaScriptのみ、EXEとの混成 | シード100と101の各3構成で付属AIと設定行以外の全行が一致。順に1,698行、1,442行 |
| 展開後のZIP | Python 1席、JavaScript 1席、付属AI 2席でシード100の1,698行が一致 |
| 両版の比較 | 下記3シードの4,856行一致と相互再生を再確認。4.8版のGUI描画も11局、503打牌で完走 |

### 通信テストと配布用ビルド

PowerShell 7.2以降で `Mahjong` から順に実行する。Python 3 と Node.js を検出できる環境で行う。47ケースは .NET 10 版のテストプログラムが4.8版のホストを別プロセスで起動する。

```powershell
dotnet build Mahjong.sln -c Release -m:1
dotnet build Mahjong.Gui -c Release -m:1 -p:MahjongNet48=true
dotnet build Packaging/Net48/CommunicationTests.csproj -c Release -m:1 -p:MahjongNet48=true
.\Packaging\Net48\bin\Release\net48\CommunicationTests.exe
.\Mahjong.Tests\bin\Release\net10.0\Mahjong.Tests.exe --module-host Mahjong.Host/bin/Release/net48/Mahjong.Host.exe
.\Packaging\Net48\Probe.ps1 -Package -External
```

`-External` を付けると、ZIP展開後の混成対局が付属AIの対局と一致することも更新条件になる。スクリプトとその実行環境はZIPに含めない。

## 第1段階の判定と測定記録

条件付きで移植可能。付属AI 4体の対局、牌譜の相互再生、WPFの画面描画まで確認した。追加インストール不要、単一EXE、5 MB以下という配布目標のうち、容量には見通しが立った。現行の .NET 10 版と配布手順は維持する。

## 実測結果

Windows 上で .NET SDK 10.0.404 と C# 14 を使い、Core、Protocol、BasicAI、Host、Gui のコピーを net48 向けにビルドした。実行時に確認した対象は `.NETFramework,Version=v4.8`、CLR は 4.0.30319.42000。検証PCの Framework Release 値は 534296。4.8のみの環境や開発環境のないPCでの動作は未確認。

| 検証 | 結果 |
| --- | --- |
| 付属AIの接続 | 4席とも接続テストに成功。標準入出力でJSONを交換 |
| GUIの対局処理 | シード100で11局、打牌503回を完走 |
| WPF描画 | 初期設定、卓、局結果、最終結果を画面外で描画してPNGに保存 |
| 牌譜の比較 | シード100、101、2026の順に1,698行、1,787行、1,371行が一致 |
| 相互再生 | 両版のホストで相手の牌譜を `--replay --summary` で再生。計6件成功 |

両版で同じシードを指定してそれぞれ半荘を実施した。モジュールのパスが異なるため先頭の設定行を除外し、残りの全4,856行を順番と大文字小文字を含めて文字列比較した。全ルールや任意のシードでの一致は未検証。

GUIのRelease出力は17ファイル、合計2,304,522バイト（2.20 MiB）。このフォルダーを圧縮すると1,166,556バイト（1.11 MiB）。GUI、Host、BasicAI の各EXE、構成ファイル、依存DLLを含む。外部設定、配布用資料、ライセンスなどは集計外。容量測定用ZIPの単独起動は検証していない。GUIのEXEだけを抜き出しても依存ファイルが不足する。

## 再現手順

Windows x64、PowerShell 7.2以上、.NET 10 SDK、付属AIの標準設定を使用する。検証用の参照アセンブリ Microsoft.NETFramework.ReferenceAssemblies.net48 1.0.3 と System.Text.Json 10.0.0 および依存パッケージの取得またはローカルキャッシュが必要。検証ビルドではNuGet監査を無効化している。配布前に依存バージョンを見直し、監査すること。

`Mahjong` フォルダーで実行する。

```powershell
dotnet build Mahjong.sln -c Release -m:1 -p:UseSharedCompilation=false
.\Packaging\Net48\Probe.ps1 -Seeds 100,101,2026
```

[検証スクリプト](../Packaging/Net48/Probe.ps1) は実行ごとに `Packaging/Net48/obj/run-*` にビルド結果と検証記録をまとめる。シード指定はCLI比較用で、GUI検証は100固定。

- `build.log` にビルド結果、`baseline` と `framework` に比較用牌譜を保存する。
- `WpfProbe.txt` に実行環境と対局件数を記録する。描画結果は `setup.png`、`table.png`、`result.png`、`final.png`。
- `size-only.zip` は容量の測定専用。検証用EXEとともに配布対象外とする。

## 残る作業

4.8版で全ルール、人間席、音声・効果音、長時間の連続対局を検証する。単一EXE化と .NET 10 未導入の Windows 11 での起動確認は後続段階で実施する。
