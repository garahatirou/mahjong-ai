# v1.0.3 Windows 11 配布フォルダー整理（検証候補）

- v1.0.2 と同じ .NET Framework 4.8 の通常 EXE/DLL 方式。
- GUI (Mahjong.Gui.exe) と .exe.config をルート、付属AI・対局ホスト・依存DLLを Lib に分離。
- GUI は .NET Framework 標準の probing privatePath を利用する。独自ローダーは使用しない。
- 通常版の起動は Mahjong.Gui.exe、開発キットの起動は App/Mahjong.Gui.exe。CLIはそれぞれ Lib/Mahjong.Host.exe、App/Lib/Mahjong.Host.exe。
- 対局・AI通信・牌譜仕様は変更なし。フォルダー構成を維持し、新しいフォルダーへ全て展開する。

Windows CI の結果と ZIP は Packages に記録する。企業管理下のセキュリティ確認までは正式配布を保留する。
