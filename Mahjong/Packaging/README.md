# 配布パッケージの作成

## Windows 11 参加者向けキット

PowerShell 7.2 以降で Mahjong フォルダーから実行する。通常版の配布ZIPを入力に使い、同じバージョンの参加者用ZIPと SHA-256 を Packages に出力する。既存の同名キットは上書きする。テストには Python、Node.js と .NET 10 SDK が必要。

```powershell
.\Packaging\Build-Kit.ps1 -Net48
.\Packaging\Test-Kit.ps1 -Archive Packages/Mahjong-AI-Kit-v1.0.1-Windows11.zip -Python (Get-Command python.exe).Source -Node (Get-Command node.exe).Source
```

バージョン更新時はテスト対象のファイル名を変更する。参加者用ZIPと照合用の .sha256 はGitに保存する。GitHub Releases には通常版と参加者用のZIPを添付し、両方のSHA-256を本文に記載する。App と Config の位置関係を維持する。CLI は内蔵アセンブリとの名前の衝突を避けるため `Mahjong.Cli.exe` とする。

## .NET 10 版

ビルドには Windows x64、PowerShell 7.2以降、.NET 10 SDK と Windows の .NET Framework 4.x コンパイラを使用する。初回の発行には NuGet から win-x64 用ランタイムパックなどを取得するための接続が必要。作業場所は Mahjong.sln のあるフォルダー。作成前に Config/basic.json が配布用の値か確認する。

通常版では .NET 10 を圧縮して Mahjong.Gui.exe に内蔵する。付属AIは同じEXEを `--basic-ai` 付きで席ごとに独立起動し、JSON Linesで通信する。CLI用の Mahjong.Host.exe は Windows の .NET Framework を使う小さな起動プログラムで、`--host` モードへ引数と標準入出力・終了コードを渡す。Runtime はライセンス資料のみ。対局だけなら Mahjong.Gui.exe を単独で書き込み可能な空フォルダーへ置く。初回は設定と結果保存先を自動生成し、Windowsの一時フォルダーにネイティブDLLが展開される。

配布先の全PCに .NET 10 Desktop Runtime（x64）がある場合は `-UseInstalledRuntime` を付けると軽量版になる。例は `.\Packaging\Build-Kit.ps1 -Organizer -UseInstalledRuntime`。検証には下記の検索パターンを `Mahjong-Organizer-Desktop10-win-x64-*.zip` または `Mahjong-AI-Kit-Desktop10-win-x64-*.zip` に変更する。

## 主催者向け対局運営パッケージ

```powershell
.\Packaging\Build-Kit.ps1 -Organizer
$zip = Get-ChildItem Distribution/Mahjong-Organizer-win-x64-*.zip | Sort-Object LastWriteTime -Descending | Select-Object -First 1
.\Packaging\Test-Organizer.ps1 -Archive $zip.FullName
```

ZIPと同名の .sha256 を保管する。テストは専用の展開先でハッシュ、個人設定・過去記録の混入、リハーサル1半荘、本番2半荘、牌譜再生とCSVの一致を確認する。配布するZIPにはテスト用プログラムを含めない。新しいフォルダーに展開し Start.html を参照する。使用済みフォルダーには提出物と非公開記録が残るので再配布しない。

## 参加者向け AI 開発キットの ZIP の作成

```powershell
.\Packaging\Build-Kit.ps1
```

Distribution に日時付き ZIP と SHA-256 ファイルを出力する。前回の ZIP は上書きしない。ビルド・検証用の作業フォルダーは Packaging/obj 以下に置く。配布時は対象の ZIP を選び、必要に応じてハッシュを別途伝える。

- GUI・ホスト・付属AIをまとめて発行する。ランタイム更新時は開発機の SDK を更新してキットを再作成する。配布用のZIPには単体EXEに加えてガイド、既定設定、CLIの入口、ライセンス資料も含める。
- 3言語の原本と編集用の MyBotPy、MyBotJS、MyBotCs を収録。C#用に Mahjong.Core と Mahjong.Protocol のソースも含む。Python、Node.js、.NET SDK は参加者が使う言語に合わせて用意する。
- Start.html、Participant.md、Mixed.md は配布用テンプレート。開発ガイドは Docs のHTML・Markdownから、ビルド済みのフォルダー構成向けに起動手順を差し替える。
- 個人用の Config/gui.json、過去の牌譜、StrongAI、テスト本体、デバッグシンボルは含めない。初期設定は付属AI4席、テストモード、応答期限5秒。順位や牌譜を含まない空の Replays を作成する。

## 展開テスト

作成したファイル名を確認し、次の例では最新のキットを使用する。自分で作成し、信頼できる ZIP だけを検査する。この試験は展開したプログラムを実際に起動する。

```powershell
$zip = (Get-ChildItem Distribution -Filter 'Mahjong-AI-Kit-win-x64-*.zip' | Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
.\Packaging\Test-Kit.ps1 -Archive $zip
```

日本語と空白を含む場所に展開し、ハッシュ、初期状態、文書リンク、付属AIの8応答、4席対局、牌譜の再計算を確認する。Python と Node.js のパスを両方指定すると、さらに MyBotCs のビルド、3言語の8応答、混成対局の牌譜と付属AI4席の牌譜の全行比較（設定ヘッダーを除く）を行う。

```powershell
.\Packaging\Test-Kit.ps1 -Archive $zip -Python 'C:\Tools\Python\python.exe' -Node 'C:\Program Files\nodejs\node.exe'
```

実行環境のパスは実機に合わせる。展開先にはビルド出力や試験用設定も作られるため、配布には元の ZIP を使う。最後に別の新しい展開先で Start.html を開き、App/Mahjong.Gui.exe の「全席テスト」と対局開始を確認する。
