# v1.0.2 配布構成変更（検証候補）

- Windows 11 標準の .NET Framework 4.8 を使用。
- 独自の圧縮・メモリロード式単一EXEを廃止。通常の実行ファイルと依存DLLを同梱。
- GUI: Mahjong.Gui.exe、BasicAI: Mahjong.BasicAI.exe、StrongAI: Mahjong.StrongAI.exe、CLI: Mahjong.Host.exe。
- 対局ルール・JSON Lines・牌譜形式は従来どおり。
- 通常版と参加者向け開発キットを同じソースから生成する。ZIP 全体を展開し、同梱物を分離しない。
- v1.0.1 の Defender 検知については未解決。修正版も安全性確認前は配布しない。

Windows上での生成・検証結果、SHA-256 はビルド完了後に記録する。現時点では正式リリースではない。
