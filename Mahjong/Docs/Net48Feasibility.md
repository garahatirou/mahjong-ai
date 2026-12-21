# .NET Framework 4.8 移植検証

## 試用版の配布

[試用版ZIP](../Packages/Mahjong-Net48-Preview.zip) には `Mahjong.exe` だけを収録する。書き込み可能な新しいフォルダーに展開し、ダブルクリックする。初回に Config、Players、Results を作成する。以前の版の設定には別のEXE名が記録されているので、初めて単一EXE版を使うときは別フォルダーで設定する。初期設定は付属AI 4席で、「担当」から StrongAI も選べる。対局設定画面で F1 を押すと説明書とライセンスを表示する。

## 第4段階　単一EXE化と容量削減

| 測定対象 | 第3段階 | 第4段階 | 削減率 |
| --- | ---: | ---: | ---: |
| ZIP内のファイル数 | 23 | 1 | 95.7% |
| 初回起動前の合計バイト数 | 2,418,797 | 1,132,032 | 53.2% |
| 配布ZIPのバイト数 | 1,198,875 | 1,125,127 | 6.2% |

Windows 11向けの[起動プログラム](../Packaging/Net48/SingleFile/Program.cs)に GUI、ホスト、両AI、依存ライブラリ、説明書、ライセンスを内蔵する。[Windows Compression API](https://learn.microsoft.com/ja-jp/windows/win32/cmpapi/using-the-compression-api-in-buffer-mode) の LZMS で可逆圧縮し、起動時にメモリ内で展開する。牌の画像と音源は変更していない。対局中もAIは1席ごとの独立プロセスで、同じEXEの起動引数で役割を分ける。標準入出力を直接UTF-8のストリームに接続して、GUI用EXEでもJSON通信できるようにした。

PowerShell 7.2以降で `Mahjong` から `.\Packaging\Net48\Probe.ps1 -Package -External` を実行する。開発に必要な環境は下記を参照。作成したZIPを日本語と空白を含むパスに展開し、以下を確認してから `Packages/Mahjong-Net48-Preview.zip` を更新する。Gitで管理する配布物はこのZIPのみ。

- EXE 1個から初期設定、画面の読み込み、効果音、使用許諾の読み出しが成功する。
- 付属AI 4席で半荘と牌譜再生が成功する。GUIで1席を StrongAI に変更して再読込し、4席の接続、StrongAI 混成対局と再生が成功する。
- `-External` 指定時は Python と JavaScript を各1席、付属AIを2席で実行し、シード100の設定行以外の1,698行が付属AI 4席の結果と一致する。
- 実行後、展開先に追加のEXEやDLLがない。

単独の牌譜再生は展開先のPowerShellで次のように実行する。GUI用EXEの出力をパイプで受け取る。

```powershell
.\Mahjong.exe --host --replay "Results\対象の牌譜.jsonl" --summary | Out-Host
```

## 第3段階　全プロジェクトの移植と回帰テスト

ソリューション内の8プロジェクトが同じソースから .NET Framework 4.8 と .NET 10 の両方を対象にビルドできる。テスト用のホスト、付属AI、障害を模擬するプレイヤーも4.8で実行した。試用版には任意で選択できる StrongAI を同梱し、既定の4席は BasicAI のままとした。

| 4.8版の試験 | 確認結果 |
| --- | --- |
| 採点・ルール | 採点217件、ローカルルール複合96件に加え、副露、槓、フリテン、リーチ、途中流局、流し満貫、割れ目などのシナリオに合格 |
| 設定を切り替えた対局 | 49項目で同時に選択できる値のペア9,042組を95通りの設定で網羅。シード1000〜1099の100半荘、790局、45,457判断が完走。先頭シードの再実行で牌譜のSHA-256が一致 |
| 両版の照合 | 同じ100シードを .NET 10 版と4.8版の再試験でも実行。各シードの局数、判断回数、4席の最終点、イベント別件数を games.jsonl で比較し、差異は0件 |
| 人間1席とAI 3席 | GUIの操作位置を検査しながら、記録済みの選択を169回入力。11局が完了し、設定行を除いて牌譜が一致。中断を取り消す場合と設定画面に戻る場合も確認 |
| 接続・障害・牌譜 | 障害時47ケース、接続テストの中止、牌譜の単独再生、破損データの検出に合格 |
| 効果音・音声 | WAVの音量、消音、高速時の抑制、再生順を確認。Windowsの日本語音声でチー、ポン、カン、リーチ、ロン、ツモを合成し、効果音の混入がないことを各サンプル値で確認。スピーカーの聴感は対象外 |
| 手動進行 | 5半荘、49局、3,009判断。結果画面のボタン操作を自動化して通算成績と停止を確認 |
| 主催者の自動進行 | 隔離した本番モードで局結果と最終結果を各1秒に設定。4半荘、43局、2,409判断。指定回数で停止し、成績CSVを4件出力。両進行で順位、得点、和了・副露・放銃数を牌譜と照合 |
| ZIP展開後 | 付属AI 4体の対局、StrongAI 1体と付属AI 3体の対局・再生、PythonとJavaScriptを交えた対局を確認 |

ペアの網羅はすべての項目の直積を試すものではない。連続対局の2半荘目以降はシードが自動生成されるので局数は変わる。

### 再実行

Windows上の PowerShell 7.2以上で `Mahjong` フォルダーから実行する。開発用に .NET 10 SDK と下記のNuGet依存パッケージが必要。

```powershell
dotnet build Mahjong.sln -c Release -m:1 -p:MahjongNet48=true
.\Packaging\Net48\Regression.ps1
.\Packaging\Net48\Regression.ps1 -Suite Voice,Scripts
```

[Regression.ps1](../Packaging/Net48/Regression.ps1) は毎回ソリューションをビルドし、`Packaging/Net48/obj/test-*` に専用設定、ログ、牌譜、成績を保存する。既定は Core（対局・通信・牌譜）、Gui（画面・音）、Rules（100半荘）、Series（手動と自動の連続対局）。個別指定もできる。Rules の並列数は `-Workers` で変更できる。Voice は Windows の日本語音声、Scripts は Python 3 と Node.js が必要。GUIの確認画像と音声ファイルは `Mahjong.Gui.Tests/bin/Release/net48` に出力される。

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

.NET 10 未導入の Windows 11 での起動確認、長時間連続運転と実機の音声出力確認は第5段階で実施する。
