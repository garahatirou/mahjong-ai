# v1.0.3 検証用パッケージ

- [通常版](Mahjong-v1.0.3-Windows11.zip) ／ [SHA-256](Mahjong-v1.0.3-Windows11.zip.sha256)
- [開発キット](Mahjong-AI-Kit-v1.0.3-Windows11.zip) ／ [SHA-256](Mahjong-AI-Kit-v1.0.3-Windows11.zip.sha256)

[Windows CI](https://github.com/garahatirou/mahjong-ai/actions/runs/51323431235) 成功。ソース commit `d14992d289ab2466487d860085397c09def61d18`。両ZIPのハッシュと展開整合性を照合し、GUI直下のファイルが Mahjong.Gui.exe、Mahjong.Gui.exe.config、Readme.txt の3本のみ、付属AI・ホスト・依存DLLが Lib 配下であることを確認した。

GUI 初期化・BasicAI/StrongAI対局・牌譜再生・Python/JS/C#各8応答・混成対局の検証はいずれも成功。企業管理下の Defender での安全性確認前の候補。旧版に上書きせず、新しいフォルダーへ全部展開する。
